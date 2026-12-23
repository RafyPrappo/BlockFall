using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Effects;
using BlockFall.Input;
using UnityEngine;

namespace BlockFall.Gameplay
{

    /// <summary>
    /// Timed status effects from hazard boxes: burn (damage over time),
    /// slow (Ice/Radiation), stun (Heavy Iron), disrupt (Magnetic: controls
    /// briefly inverted-ish via speed jitter). Attach to Player.
    /// PlayerController reads SpeedMultiplier / IsStunned each physics step.
    ///
    /// Landed elemental boxes are also proximity hazards: standing
    /// adjacent to / touching / on top of a landed Fire, Ice, Radiation
    /// or Magnetic box telegraphs ("HEAT!" etc. + warning tick), then
    /// applies its effect on a per-type cooldown for as long as the
    /// Sorter stays in range. One central scan here (not per-Block) so
    /// several neighbouring boxes of a type can never stack ticks, and
    /// equipment immunities + dash i-frames are honoured in one place.
    /// Stepping out of range resets the telegraph, so a brief brush
    /// past a stack is always safe. Climbing a stack face runs this
    /// same scan the whole way up, so gripping past an elemental
    /// block midway telegraphs then bites on the same cooldown;
    /// Heavy Iron joins the scan only while it is the climbed
    /// column being gripped (damage + grip-breaking stun), never
    /// for merely standing next to it.
    /// </summary>
    public class PlayerStatus : MonoBehaviour
    {
        float burnTimer;    // seconds of burn remaining
        float burnTick;     // countdown to next burn damage tick
        float slowTimer;
        float stunTimer;
        float disruptTimer;

        PlayerHealth health;
        SorterAnimator animator;
        PlayerController controller; // dash i-frames gate proximity ticks

        [Header("Landed elemental proximity")]
        [Tooltip("Horizontal reach from box centre: adjacent column centre is 0.95.")]
        public float proximityRangeX = 1.1f;
        [Tooltip("Vertical reach from box centre: covers standing on top of it (~1.57) and one row overhead.")]
        public float proximityRangeY = 1.75f;
        [Tooltip("Exposure needed after the warning before the first tick lands.")]
        public float proximityTelegraphTime = 0.65f;

        // Per-type proximity state, indexed by ProximityIndex (Fire, Ice,
        // Radiation, Magnetic, Heavy Iron grip-only). Cooldown persists
        // after leaving range so stepping in/out cannot farm or dodge
        // ticks faster than staying.
        readonly float[] proximityExposure = new float[5];
        readonly float[] proximityCooldown = new float[5];
        readonly bool[] proximityWarned = new bool[5];
        bool slowFromIce;   // slow source, so Ice Cleats clear only ice slow

        // Equipment immunities, set by EquipmentEffects from the equipped
        // gear (Thermal/Radiation Suit, Ice Cleats, Insulated Gloves).
        // Checked in ApplyCatchEffect; equipping mid-effect is handled by
        // EquipmentEffects polling the granular Clear* methods below.
        public bool burnImmune;
        public bool radiationImmune;
        public bool iceSlowImmune;
        public bool disruptImmune;

        public bool IsStunned { get { return stunTimer > 0f; } }
        public bool IsSlowed { get { return slowTimer > 0f; } }
        public bool SlowFromIce { get { return slowTimer > 0f && slowFromIce; } }
        public bool IsBurning { get { return burnTimer > 0f; } }
        public bool IsDisrupted { get { return disruptTimer > 0f; } }

        public float SpeedMultiplier
        {
            get
            {
                if (IsStunned) return 0f;
                float m = 1f;
                if (IsSlowed) m *= 0.45f;
                if (IsDisrupted) m *= 0.75f + Mathf.Sin(Time.time * 18f) * 0.25f;
                return m;
            }
        }

        void Awake()
        {
            health = GetComponent<PlayerHealth>();
            animator = GetComponent<SorterAnimator>();
            controller = GetComponent<PlayerController>();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            slowTimer = Mathf.Max(0f, slowTimer - dt);
            if (slowTimer <= 0f) slowFromIce = false;
            stunTimer = Mathf.Max(0f, stunTimer - dt);
            disruptTimer = Mathf.Max(0f, disruptTimer - dt);

            if (burnTimer > 0f)
            {
                burnTimer -= dt;
                burnTick -= dt;
                if (burnTick <= 0f)
                {
                    burnTick = 1f;
                    if (health != null) health.TakeDamage(1, false); // burn tick: soft
                    BlockFallEffects.HurtBurst(transform.position + Vector3.up * 0.8f);
                    BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.4f,
                        "BURN -1", new Color(1f, 0.5f, 0.2f), 0.8f);
                }
            }

            UpdateLandedProximity(dt);
        }

        // ---------- landed elemental proximity ----------

        static int ProximityIndex(BoxType type)
        {
            switch (type)
            {
                case BoxType.Fire: return 0;
                case BoxType.Ice: return 1;
                case BoxType.Radiation: return 2;
                case BoxType.Magnetic: return 3;
                case BoxType.HeavyIron: return 4; // climb-grip only, see scan
                default: return -1;
            }
        }

        bool ProximityImmune(int index)
        {
            switch (index)
            {
                case 0: return burnImmune;
                case 1: return iceSlowImmune;
                case 2: return radiationImmune;
                case 3: return disruptImmune;
                default: return false; // Heavy Iron grip: no gear immunity
            }
        }

        void UpdateLandedProximity(float dt)
        {
            for (int i = 0; i < 5; i++)
                proximityCooldown[i] = Mathf.Max(0f, proximityCooldown[i] - dt);

            GridManager grid = GridManager.Instance;
            GameManager gm = GameManager.Instance;
            bool active = grid != null && dt > 0f
                && (gm == null || (!gm.IsPaused && !gm.IsGameOver))
                && (health == null || health.currentHP > 0)
                && (controller == null || !controller.IsInvulnerable);
            if (!active)
            {
                // Paused/dead/dashing: no accumulation, fresh telegraph after.
                for (int i = 0; i < 5; i++)
                {
                    proximityExposure[i] = 0f;
                    proximityWarned[i] = false;
                }
                return;
            }

            // Nearest landed source of each elemental type in range.
            // Any landed row counts (a Fire box at ankle height in a tall
            // stack still burns), not only stack-tops.
            Vector3[] source = new Vector3[5];
            float[] sourceDist = { float.MaxValue, float.MaxValue,
                                   float.MaxValue, float.MaxValue,
                                   float.MaxValue };
            bool gripping = controller != null && controller.IsClimbing
                && !controller.IsMantling;
            for (int col = 0; col < grid.columns; col++)
            {
                int height = grid.GetColumnHeight(col);
                for (int row = 0; row < height && row < grid.maxRows; row++)
                {
                    Block block = grid.GetBlock(col, row);
                    if (block == null || !block.isLanded) continue;
                    int index = ProximityIndex(block.boxType);
                    if (index < 0 || ProximityImmune(index)) continue;
                    // Heavy Iron only bites hands gripping its own
                    // column midway up a climb, not bystanders.
                    if (index == 4 && (!gripping
                        || col != controller.ClimbColumn)) continue;
                    Vector3 delta = block.transform.position - transform.position;
                    if (Mathf.Abs(delta.x) > proximityRangeX
                        || Mathf.Abs(delta.y) > proximityRangeY) continue;
                    float dist = delta.x * delta.x + delta.y * delta.y;
                    if (dist < sourceDist[index])
                    {
                        sourceDist[index] = dist;
                        source[index] = block.transform.position;
                    }
                }
            }

            for (int i = 0; i < 5; i++)
            {
                if (sourceDist[i] == float.MaxValue)
                {
                    proximityExposure[i] = 0f;   // stepped away: safe again
                    proximityWarned[i] = false;
                    continue;
                }
                if (!proximityWarned[i])
                {
                    proximityWarned[i] = true;
                    WarnProximity(i, source[i]);
                }
                proximityExposure[i] += dt;
                if (proximityExposure[i] >= proximityTelegraphTime
                    && proximityCooldown[i] <= 0f)
                {
                    ApplyProximityEffect(i);
                    proximityCooldown[i] = ProximityCooldownTime(i);
                }
            }
        }

        static float ProximityCooldownTime(int index)
        {
            // Fire/Ice refresh their status; Radiation/Magnetic tick slower
            // because each application bites (damage / control loss).
            return index < 2 ? 1.3f : 1.7f;
        }

        void WarnProximity(int index, Vector3 sourcePos)
        {
            string label; Color color; float pitch;
            switch (index)
            {
                case 0: label = "HEAT!"; color = new Color(1f, 0.5f, 0.2f); pitch = 0.9f; break;
                case 1: label = "CHILL!"; color = new Color(0.55f, 0.9f, 1f); pitch = 1.25f; break;
                case 2: label = "RADIATION!"; color = new Color(0.65f, 1f, 0.35f); pitch = 0.75f; break;
                case 3: label = "MAGNETIC!"; color = new Color(0.8f, 0.55f, 1f); pitch = 1.05f; break;
                default: label = "HEAVY IRON!"; color = new Color(1f, 0.65f, 0.3f); pitch = 0.65f; break;
            }
            BlockFallEffects.FloatingText(sourcePos + Vector3.up * 0.95f,
                label, color, 0.85f);
            AudioManager.SfxAt(SfxId.WarningTick, sourcePos, 0.8f, pitch);
            PlayerInputReader.RumbleNow(0.12f, 0.08f, 0.08f);
        }

        /// <summary>One proximity tick. Shorter than the catch effect:
        /// it refreshes on cooldown while in range and wears off soon
        /// after leaving. Immunities were checked during the scan.</summary>
        void ApplyProximityEffect(int index)
        {
            switch (index)
            {
                case 0: // Fire: burn tick (damage via the burn timer above)
                    burnTimer = Mathf.Max(burnTimer, 1.4f); // one tick per application; cooldown refresh keeps it lit
                    if (burnTick <= 0f) burnTick = 0.55f;
                    break;
                case 1: // Ice: slow
                    slowTimer = Mathf.Max(slowTimer, 1.6f);
                    slowFromIce = true;
                    BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.4f,
                        "CHILLED!", new Color(0.55f, 0.9f, 1f), 0.8f);
                    break;
                case 2: // Radiation: damage + slow tick
                    slowTimer = Mathf.Max(slowTimer, 1.6f);
                    slowFromIce = false;
                    if (health != null) health.TakeDamage(1, false); // soft tick
                    BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.4f,
                        "IRRADIATED!", new Color(0.65f, 1f, 0.35f), 0.8f);
                    break;
                case 3: // Magnetic: disrupt
                    disruptTimer = Mathf.Max(disruptTimer, 1.4f);
                    BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.4f,
                        "DISRUPTED!", new Color(0.8f, 0.55f, 1f), 0.8f);
                    break;
                default: // Heavy Iron grip: damage + stun breaks the climb
                    stunTimer = Mathf.Max(stunTimer, 0.55f);
                    if (animator != null) animator.PlayHurt();
                    if (health != null) health.TakeDamage(1, false); // soft tick
                    BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.4f,
                        "GRIP CRUSHED!", new Color(1f, 0.65f, 0.3f), 0.8f);
                    break;
            }
        }

        /// <summary>Apply the catch/hit effect of a box type.</summary>
        public void ApplyCatchEffect(BoxType type)
        {
            switch (BoxTypes.Get(type).catchEffect)
            {
                case CatchEffect.BurnOverTime:
                    if (burnImmune) break; // Thermal Suit
                    burnTimer = Mathf.Max(burnTimer, 3f);
                    if (burnTick <= 0f) burnTick = 1f;
                    break;
                case CatchEffect.Slow:
                    if (iceSlowImmune) break; // Ice Cleats
                    slowTimer = Mathf.Max(slowTimer, 3f);
                    slowFromIce = true;
                    break;
                case CatchEffect.DamageAndSlow:
                    if (radiationImmune) break; // Radiation Suit: no bite, no slow
                    slowTimer = Mathf.Max(slowTimer, 3f);
                    slowFromIce = false;
                    if (health != null) health.TakeDamage(1, false); // status bite: soft
                    break;
                case CatchEffect.Stun:
                    stunTimer = Mathf.Max(stunTimer, 1.2f);
                    if (animator != null) animator.PlayHurt();
                    break;
                case CatchEffect.Disrupt:
                    if (disruptImmune) break; // Insulated Gloves
                    disruptTimer = Mathf.Max(disruptTimer, 2.5f);
                    break;
            }
        }

        // Granular clears (equipment equipping mid-effect, sector cleanses).
        public void ClearBurn() { burnTimer = 0f; burnTick = 0f; }
        public void ClearSlow() { slowTimer = 0f; slowFromIce = false; }
        public void ClearStun() { stunTimer = 0f; }
        public void ClearDisrupt() { disruptTimer = 0f; }

        public void ClearAll()
        {
            ClearBurn();
            ClearSlow();
            ClearStun();
            ClearDisrupt();
        }
    }
}
