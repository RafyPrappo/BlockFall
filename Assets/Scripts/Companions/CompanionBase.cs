using UnityEngine;
using BlockFall.Boxes;
using BlockFall.Effects;
using BlockFall.Gameplay;

namespace BlockFall.Companions
{
    /// <summary>
    /// Shared companion brain: health, offline cooldown + reboot, delivery
    /// reactions, and damage from headbutt-launched boxes. Concrete bots
    /// (RustyCompanion / BoltsCompanion) only declare side, name and health;
    /// looks come from their visual builder, posing from CompanionAnimator.
    ///
    /// Wiring is event-only: PlayerInteractor raises
    /// CompanionEvents.OnDelivered, the matching companion reacts here.
    /// Online state is reported back through the CompanionEvents registry
    /// so rewards can be halved while a companion is offline.
    ///
    /// Launched-box damage: Block.Launch disables the block's collider, so
    /// physics triggers can never see it. Instead this polls for blocks
    /// near the companion — falling/sliding blocks never leave the drop
    /// grid (|x| &lt;= 4.2) while companions stand at x = +/-6.55, so any
    /// non-landed block this close must have been launched here. The block
    /// is Destroyed directly, NOT via Block.BreakBlock: Launch already
    /// removed it from the grid, and BreakBlock would remove it a second
    /// time and corrupt the column heights.
    ///
    /// Two expansion additions, both additive (existing events and the
    /// single-player flow are untouched):
    ///  - Friendly throws: a launched block carrying a ThrownBox marker
    ///    was thrown on purpose (P1 carry-throw / P2), so reaching this
    ///    companion DELIVERS it (PlayerInteractor.AwardDelivery) instead
    ///    of damaging. Unmarked headbutt launches still damage.
    ///  - Player-controlled mode for local co-op: CoopManager drives
    ///    movement/catch/throw and calls SetPlayerControlled; this class
    ///    only records the state, the home pad pose to return to, and
    ///    the last move input (for a future animator move cycle).
    /// </summary>
    [RequireComponent(typeof(CompanionAnimator))]
    public abstract class CompanionBase : MonoBehaviour, ICompanion
    {
        [Header("Offline / reboot")]
        public float offlineCooldown = 8f;   // seconds down before reboot
        public int healOnCorrectDelivery = 1;

        [Header("Launched-box hits")]
        public float hitRadius = 1.05f;      // launched block this close = hit
        public float hitScanInterval = 0.08f;

        public abstract CompanionSide Side { get; }
        public abstract string DisplayName { get; }
        protected abstract int MaxHealthValue { get; }

        public int Health { get; private set; }
        public int MaxHealth { get { return MaxHealthValue; } }
        public float Health01 { get { return MaxHealth > 0 ? (float)Health / MaxHealth : 0f; } }
        public bool IsOnline { get; private set; }
        public float OfflineTimeRemaining { get { return IsOnline ? 0f : Mathf.Max(0f, offlineTimer); } }

        // ---- local co-op (driven by CoopManager) ----
        public bool IsPlayerControlled { get; private set; }
        /// <summary>Pad pose captured at spawn; AI "resumes" by walking
        /// back here after P2 drops out or swaps companion.</summary>
        public Vector3 HomePosition { get; private set; }
        public Quaternion HomeRotation { get; private set; }
        /// <summary>Last P2 move input -1..1 (0 when AI-driven).</summary>
        public float ControlledMoveX { get; private set; }

        /// <summary>Hand this companion to / take it back from P2.
        /// Movement itself is CoopManager's job; this records state and
        /// plays the wake-up reaction so the handover reads on screen.</summary>
        public void SetPlayerControlled(bool controlled)
        {
            if (IsPlayerControlled == controlled) return;
            IsPlayerControlled = controlled;
            ControlledMoveX = 0f;
            if (controlled && IsOnline && animator != null)
                animator.PlayExcited();
        }

        /// <summary>CoopManager reports P2's move input each frame.</summary>
        public void NotifyControlledMove(float moveX)
        {
            ControlledMoveX = IsPlayerControlled
                ? Mathf.Clamp(moveX, -1f, 1f) : 0f;
        }

        CompanionAnimator animator;
        float offlineTimer;
        float hitScanTimer;

        protected virtual void Awake()
        {
            animator = GetComponent<CompanionAnimator>();
            HomePosition = transform.position;
            HomeRotation = transform.rotation;
            Health = MaxHealth;
            IsOnline = true;
            CompanionEvents.SetCompanionOnline(Side, true);
            CompanionEvents.OnDelivered += HandleDelivered;
        }

        protected virtual void OnDestroy()
        {
            CompanionEvents.OnDelivered -= HandleDelivered;
            // Absent companion = online default, so a scene reload can never
            // leave a side stuck "offline" in the static registry.
            CompanionEvents.SetCompanionOnline(Side, true);
        }

        void Update()
        {
            if (!IsOnline)
            {
                offlineTimer -= Time.deltaTime;
                if (offlineTimer <= 0f) Reboot();
            }
            ScanForLaunchedBoxes();
        }

        // ---------- delivery ----------

        void HandleDelivered(CompanionSide side, BoxTypeData data,
                             bool correctZone, bool companionOnline)
        {
            if (side != Side) return;
            Deliver(data, correctZone);
        }

        public bool Deliver(BoxTypeData data, bool correctZone)
        {
            if (!IsOnline) return false; // slumped; caller already halved reward

            if (correctZone)
            {
                Health = Mathf.Min(MaxHealth, Health + healOnCorrectDelivery);
                if (animator != null) animator.PlayExcited();
            }
            else
            {
                if (animator != null) animator.PlayWrong();
                // A hazard handed to Rusty actually hurts him; a useful box
                // handed to Bolts just earns the head shake.
                if (Side == CompanionSide.Left && data.isHazard)
                    TakeDamage(1, transform.position + Vector3.right);
            }
            return true;
        }

        // ---------- damage / offline / reboot ----------

        public void TakeDamage(int amount, Vector3 fromPosition)
        {
            if (amount <= 0) return;
            Vector3 headPos = transform.position + Vector3.up * 1.45f;
            BlockFallEffects.HurtBurst(headPos);
            if (!IsOnline) return; // already down: sparks, no further loss

            Health = Mathf.Max(0, Health - amount);
            if (animator != null)
                animator.PlayHurt(Mathf.Sign(fromPosition.x - transform.position.x));
            BlockFallEffects.FloatingText(headPos + Vector3.up * 0.45f,
                "-" + amount, new Color(1f, 0.45f, 0.35f), 0.9f);
            CompanionEvents.RaiseCompanionHurt(Side, amount, Health01);

            if (Health <= 0) GoOffline();
        }

        void GoOffline()
        {
            IsOnline = false;
            offlineTimer = offlineCooldown;
            CompanionEvents.SetCompanionOnline(Side, false);
            if (animator != null) animator.SetOffline(true);
            BlockFallEffects.FloatingText(transform.position + Vector3.up * 2.25f,
                DisplayName + " OFFLINE!", new Color(1f, 0.4f, 0.3f), 1.15f);
            CompanionEvents.RaiseCompanionOffline(Side);
        }

        public void Reboot()
        {
            if (IsOnline) return;
            IsOnline = true;
            Health = Mathf.Max(1, Mathf.CeilToInt(MaxHealth * 0.5f));
            CompanionEvents.SetCompanionOnline(Side, true);
            if (animator != null)
            {
                animator.SetOffline(false);
                animator.PlayReboot();
            }
            BlockFallEffects.FloatingText(transform.position + Vector3.up * 2.25f,
                DisplayName + " BACK ONLINE!", new Color(0.45f, 1f, 0.55f), 1.05f);
            BlockFallEffects.PickupSparkle(transform.position + Vector3.up * 1.2f);
            CompanionEvents.RaiseCompanionRebooted(Side);
        }

        // ---------- launched-box hits ----------

        void ScanForLaunchedBoxes()
        {
            hitScanTimer -= Time.deltaTime;
            if (hitScanTimer > 0f) return;
            hitScanTimer = hitScanInterval;

            Vector3 centre = transform.position + Vector3.up * 0.95f;
            Block[] blocks = FindObjectsByType<Block>(FindObjectsSortMode.None);
            for (int i = 0; i < blocks.Length; i++)
            {
                Block block = blocks[i];
                if (block == null || block.isLanded) continue;
                Vector3 pos = block.transform.position;
                if (pos.y < transform.position.y - 0.2f
                    || pos.y > transform.position.y + 2.1f) continue;
                if (Vector3.Distance(pos, centre) > hitRadius) continue;

                // Friendly throw: deliver instead of damage. The marker
                // enforces a grace period / origin-side exclusion so a
                // companion cannot instantly receive its own throw.
                ThrownBox thrown = block.GetComponent<ThrownBox>();
                if (thrown != null)
                {
                    if (!thrown.CanDeliverTo(Side)) continue;
                    PlayerInteractor.AwardDelivery(
                        Side, block.boxType,
                        transform.position + Vector3.up * 1.2f);
                    Destroy(block.gameObject); // already out of grid
                    break;
                }

                // Unmarked blocks only damage at the home pads (the
                // original assumption: companions outside the drop grid,
                // so anything non-landed nearby was launched here). A
                // P2-driven companion standing IN the grid must not be
                // auto-hit by ordinary falling boxes — those are its
                // catch/dodge gameplay, handled by CoopManager.
                if (Mathf.Abs(transform.position.x) <= 4.9f) continue;

                int damage = Mathf.Max(1, BoxTypes.Get(block.boxType).fallingDamage);
                BlockFallEffects.HeadbuttBurst(pos);
                BlockFallEffects.LandingDust(pos + Vector3.down * 0.3f);
                Destroy(block.gameObject); // not BreakBlock: already out of grid
                TakeDamage(damage, pos);
                break; // one hit per scan; next scan catches any other box
            }
        }
    }
}
