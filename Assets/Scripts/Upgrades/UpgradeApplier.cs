using System.Collections.Generic;
using System.Reflection;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using UnityEngine;

namespace BlockFall.Upgrades
{
    /// <summary>
    /// Applies owned permanent upgrades (UpgradeCatalog) and temporary
    /// per-run upgrades (RunUpgradeSystem) to the live scene, and owns
    /// the behaviours that have no field to set:
    ///
    ///   Hard Hat Shield  ShieldGuard trigger above the hat breaks a
    ///                    damaging box before contact; charges refill
    ///                    each stage (1/2/3 by level).
    ///   Magnet Gloves    scan pulls a catchable falling box into
    ///                    TryCatch from +0.30/+0.60/+0.95 extra reach.
    ///   Oiled Boots      no dash exists yet: writes PlayerPrefs
    ///                    bf_dash_cooldown_mult (0.85/0.70/0.55) for the
    ///                    movement work to read, and sets a public
    ///                    dashCooldown field on PlayerController by
    ///                    reflection if one appears.
    ///   Auto-Dodge       companions sidestep launched boxes with
    ///                    25/45/65% chance (their hit scan then misses).
    ///   Gear Magnet      +15/30/50% bonus run Gears, fractional
    ///                    remainder carried between deliveries.
    ///   Spring Soles     PlayerPrefs bf_unlock_doublejump=1 and
    ///                    bf_doublejump_power_mult (1/1.15/1.30); also
    ///                    sets hasDoubleJump-style fields by reflection
    ///                    if the movement work exposes them.
    ///   Extra Heart      +2/+4/+6 max HP (heals the gained amount).
    ///   Combo Keeper     ComboTracker.windowSeconds +1/+2/+3.
    ///
    /// It also banks the run into MetaGears on game over (or partial
    /// progress if the scene is left mid-run), once per run.
    ///
    /// Everything degrades gracefully: no player / no companions / no
    /// GameManager (main menu) simply means that effect waits. Base
    /// values are captured once per component instance so re-applying
    /// (e.g. after a shop purchase) never compounds. Created per scene
    /// by UpgradeBootstrap; not DontDestroyOnLoad, so run bonuses reset
    /// with the scene.
    /// </summary>
    public class UpgradeApplier : MonoBehaviour
    {
        public static UpgradeApplier Instance { get; private set; }

        public static UpgradeApplier Ensure()
        {
            if (Instance != null) return Instance;
            UpgradeApplier found = FindFirstObjectByType<UpgradeApplier>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_UpgradeApplier");
            return go.AddComponent<UpgradeApplier>();
        }

        // ---- scene references (re-found until present) ----
        Transform player;
        PlayerController controller;
        PlayerInteractor interactor;
        PlayerHealth health;
        Rigidbody playerRb;
        CapsuleCollider playerCapsule;
        ShieldGuard guard;
        float refindTimer;

        // ---- captured bases (once per component instance) ----
        PlayerController baseController;
        float baseWalk, baseRun, baseCrouch;
        float? baseDashCooldown;
        float? baseDoubleJumpPower;
        PlayerHealth baseHealth;
        int baseMaxHp;
        int appliedHeartBonus;
        ComboTracker baseCombo;
        float baseComboWindow = 4f;

        // ---- shield ----
        int shieldCharges;        // meta charges, refill per stage
        int runShieldCharges;     // from run choices, until consumed
        int lastChargesPerStage;
        int lastStage = -1;
        public int ShieldCharges { get { return shieldCharges + runShieldCharges; } }

        // ---- run bonuses (reset with the scene) ----
        float runSpeedBonus;      // +fraction, e.g. 0.08
        float runCatchReach;      // +units
        float runScoreBonus;      // +fraction
        float runComboWindow;     // +seconds

        // ---- economy polling ----
        GameManager trackedGm;
        int lastGears, lastScore;
        float gearBonusAcc, scoreBonusAcc;
        int snapScore, snapGears, snapStage;
        bool banked;

        float scanTimer;

        // ---- companion dodge ----
        class DodgeState
        {
            public Vector3 home;
            public float offset;          // current sideways offset
            public float offsetTarget;
            public float holdUntil;       // scaled time to start returning
            public float cooldownUntil;
            public readonly HashSet<int> attempted = new HashSet<int>();
        }
        readonly Dictionary<CompanionBase, DodgeState> dodge =
            new Dictionary<CompanionBase, DodgeState>();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void Start()
        {
            ApplyAll();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // Left the scene mid-run (menu / restart from pause): bank
            // partial progress rather than losing it. Game over already
            // banked and set the flag; the menu snapshot is zero.
            if (!banked && snapScore > 0)
                MetaGears.BankRun(snapGears, snapScore, snapStage);
        }

        // ================= public run-upgrade API =================

        public void AddRunSpeedBonus(float fraction)
        {
            runSpeedBonus += fraction;
            ApplySpeeds();
        }

        public void AddRunCatchReach(float units)
        {
            runCatchReach += units;
        }

        public void AddRunScoreBonus(float fraction)
        {
            runScoreBonus += fraction;
        }

        public void AddRunComboWindow(float seconds)
        {
            runComboWindow += seconds;
            ApplyComboWindow();
        }

        public void AddRunShieldCharge()
        {
            runShieldCharges++;
            EnsureGuard();
        }

        public void HealRun(int amount)
        {
            FindPlayer();
            if (health != null && amount > 0) health.Heal(amount);
        }

        public bool IsPlayerFullHp
        {
            get
            {
                FindPlayer();
                return health == null || health.currentHP >= health.maxHP;
            }
        }

        // ================= apply =================

        public void ApplyAll()
        {
            FindPlayer();
            ApplyShieldCharges();
            ApplyHeart();
            ApplyComboWindow();
            ApplySpeeds();
            ApplyDashAndDoubleJump();
            EnsureGuard();
        }

        void FindPlayer()
        {
            if (player != null) return;
            GameObject go = GameObject.FindGameObjectWithTag("Player");
            if (go == null)
            {
                PlayerController pc = FindFirstObjectByType<PlayerController>();
                if (pc != null) go = pc.gameObject;
            }
            if (go == null) return;
            player = go.transform;
            controller = go.GetComponent<PlayerController>();
            interactor = go.GetComponent<PlayerInteractor>();
            health = go.GetComponent<PlayerHealth>();
            playerRb = go.GetComponent<Rigidbody>();
            playerCapsule = go.GetComponent<CapsuleCollider>();
        }

        void ApplyShieldCharges()
        {
            int perStage = UpgradeCatalog.LevelOf(UpgradeCatalog.HardHatShield);
            if (perStage > lastChargesPerStage)
                shieldCharges += perStage - lastChargesPerStage;
            lastChargesPerStage = perStage;
        }

        void ApplyHeart()
        {
            if (health == null) return;
            if (baseHealth != health)
            {
                baseHealth = health;
                baseMaxHp = health.maxHP;
                appliedHeartBonus = 0;
            }
            int bonus = UpgradeCatalog.LevelOf(UpgradeCatalog.ExtraHeart) * 2;
            health.maxHP = baseMaxHp + bonus;
            int delta = bonus - appliedHeartBonus;
            if (delta > 0)
                health.currentHP = Mathf.Min(health.maxHP, health.currentHP + delta);
            appliedHeartBonus = bonus;
        }

        void ApplyComboWindow()
        {
            ComboTracker combo = ComboTracker.Instance;
            if (combo == null) return; // created by GameManager in a run
            if (baseCombo != combo)
            {
                baseCombo = combo;
                baseComboWindow = combo.windowSeconds;
            }
            combo.windowSeconds = baseComboWindow
                + UpgradeCatalog.LevelOf(UpgradeCatalog.ComboKeeper)
                + runComboWindow;
        }

        void ApplySpeeds()
        {
            if (controller == null) return;
            if (baseController != controller)
            {
                baseController = controller;
                baseWalk = controller.walkSpeed;
                baseRun = controller.runSpeed;
                baseCrouch = controller.crouchSpeed;
                baseDashCooldown = null;
                baseDoubleJumpPower = null;
            }
            float factor = 1f + runSpeedBonus;
            controller.walkSpeed = baseWalk * factor;
            controller.runSpeed = baseRun * factor;
            controller.crouchSpeed = baseCrouch * factor;
        }

        void ApplyDashAndDoubleJump()
        {
            int dashLevel = UpgradeCatalog.LevelOf(UpgradeCatalog.DashCooldown);
            float dashMult = 1f - 0.15f * dashLevel;
            PlayerPrefs.SetFloat("bf_dash_cooldown_mult", dashMult);

            int jumpLevel = UpgradeCatalog.LevelOf(UpgradeCatalog.DoubleJump);
            PlayerPrefs.SetInt("bf_unlock_doublejump", jumpLevel > 0 ? 1 : 0);
            float jumpMult = jumpLevel <= 0 ? 1f : 1f + 0.15f * (jumpLevel - 1);
            PlayerPrefs.SetFloat("bf_doublejump_power_mult", jumpMult);
            PlayerPrefs.Save();

            if (controller == null) return;
            // Forward-compatible field writes: no-ops until the
            // movement work adds these public fields.
            float dashBase;
            if (TryGetFloatField(controller,
                    new[] { "dashCooldown", "dashCooldownSeconds" }, out dashBase))
            {
                if (baseDashCooldown == null) baseDashCooldown = dashBase;
                SetFloatField(controller,
                    new[] { "dashCooldown", "dashCooldownSeconds" },
                    baseDashCooldown.Value * dashMult);
            }
            SetBoolField(controller,
                new[] { "hasDoubleJump", "doubleJumpUnlocked", "canDoubleJump" },
                jumpLevel > 0);
            float jumpBase;
            if (TryGetFloatField(controller,
                    new[] { "doubleJumpForce", "doubleJumpPower" }, out jumpBase))
            {
                if (baseDoubleJumpPower == null) baseDoubleJumpPower = jumpBase;
                SetFloatField(controller,
                    new[] { "doubleJumpForce", "doubleJumpPower" },
                    baseDoubleJumpPower.Value * jumpMult);
            }
        }

        void EnsureGuard()
        {
            if (player == null) return;
            if (UpgradeCatalog.LevelOf(UpgradeCatalog.HardHatShield) <= 0
                && runShieldCharges <= 0)
                return;
            if (guard != null) return;

            GameObject go = new GameObject("BF_ShieldGuard");
            go.transform.SetParent(player, false);
            float top = playerCapsule != null
                ? playerCapsule.bounds.max.y - player.position.y
                : 1.7f;
            go.transform.localPosition = new Vector3(0f, top + 0.45f, 0f);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            // Narrow on purpose: an adjacent column's box (1.2 away,
            // half-width ~0.57) must never overlap this volume.
            box.size = new Vector3(0.9f, 0.6f, 1.0f);
            guard = go.AddComponent<ShieldGuard>();
            guard.Init(this);
        }

        // ================= shield / catch prediction =================

        public float PlayerVelocityY
        {
            get { return playerRb != null ? playerRb.linearVelocity.y : 0f; }
        }

        /// <summary>Mirrors Block's catch decision so the shield and
        /// magnet never steal a box the player would have caught.</summary>
        public bool WouldBeCaught(Block block)
        {
            if (block == null || block.boxType == BoxType.HeavyIron) return false;
            if (interactor == null || interactor.IsCarrying) return false;
            float velY = PlayerVelocityY;
            bool grounded = controller != null && controller.IsGrounded;
            PlayerInputReader reader = PlayerInputReader.Instance;
            bool activeCatch = reader != null && reader.CatchHeld && velY < 2.5f;
            return grounded ? velY < 1f : activeCatch;
        }

        public bool ConsumeShieldCharge()
        {
            // Meta charges refill per stage, run charges do not:
            // spend the refillable one first.
            if (shieldCharges > 0) { shieldCharges--; return true; }
            if (runShieldCharges > 0) { runShieldCharges--; return true; }
            return false;
        }

        // ================= per-frame =================

        void Update()
        {
            if (player == null)
            {
                refindTimer -= Time.unscaledDeltaTime;
                if (refindTimer <= 0f)
                {
                    refindTimer = 0.5f;
                    ApplyAll(); // player may spawn after us
                }
            }

            PollGameManager();
            // ComboTracker may be created after us (GameManager.Awake);
            // pick it up when it appears so Combo Keeper still lands.
            if (ComboTracker.Instance != null
                && baseCombo != ComboTracker.Instance)
                ApplyComboWindow();
            UpdateCompanionDodgeMotion();

            scanTimer -= Time.deltaTime;
            if (scanTimer > 0f) return;
            scanTimer = 0.05f;
            MagnetCatchScan();
            CompanionDodgeScan();
        }

        void PollGameManager()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;

            if (trackedGm != gm)
            {
                trackedGm = gm;
                lastGears = gm.Gears;
                lastScore = gm.Score;
                lastStage = gm.Stage;
                gearBonusAcc = 0f;
                scoreBonusAcc = 0f;
                banked = false;
            }

            if (!banked)
            {
                snapScore = gm.Score;
                snapGears = gm.Gears;
                snapStage = gm.Stage;
            }

            // Stage up: shield refills.
            if (gm.Stage > lastStage)
            {
                lastStage = gm.Stage;
                shieldCharges = UpgradeCatalog.LevelOf(
                    UpgradeCatalog.HardHatShield);
            }

            if (gm.IsGameOver && !banked)
            {
                banked = true;
                MetaGears.BankRun(gm.Gears, gm.Score, gm.Stage);
                return;
            }
            if (gm.IsPaused || gm.IsGameOver) return;

            // Gear Magnet: bonus on run-Gear gains, fraction carried.
            if (gm.Gears > lastGears)
            {
                int gain = gm.Gears - lastGears;
                float rate = 0.15f * UpgradeCatalog.LevelOf(
                    UpgradeCatalog.GearMagnet);
                if (rate > 0f)
                {
                    gearBonusAcc += gain * rate;
                    int bonus = Mathf.FloorToInt(gearBonusAcc);
                    if (bonus > 0)
                    {
                        gearBonusAcc -= bonus;
                        gm.AddGears(bonus);
                        if (player != null)
                        {
                            BlockFallEffects.FloatingText(
                                player.position + Vector3.up * 2.1f,
                                "+" + bonus + " GEAR MAGNET",
                                new Color(0.45f, 0.85f, 1f), 0.9f);
                            BlockFallEffects.PickupSparkle(
                                player.position + Vector3.up * 1.2f);
                        }
                    }
                }
            }
            lastGears = gm.Gears;

            // Run score bonus, same fractional carry. AddScore may
            // cross a stage; RunUpgradeSystem queues the choice.
            if (gm.Score > lastScore && runScoreBonus > 0f)
            {
                scoreBonusAcc += (gm.Score - lastScore) * runScoreBonus;
                int bonus = Mathf.FloorToInt(scoreBonusAcc);
                if (bonus > 0)
                {
                    scoreBonusAcc -= bonus;
                    gm.AddScore(bonus,
                        player != null ? player.position : Vector3.zero);
                }
            }
            lastScore = gm.Score;
        }

        void MagnetCatchScan()
        {
            float reach = 0.30f * UpgradeCatalog.LevelOf(
                              UpgradeCatalog.MagnetGloves)
                        + runCatchReach;
            // Level 3 gloves reach 0.90, a touch more than the linear
            // 0.30/level (shop copy promises +0.95 total reach bonus
            // over the ~0.85 base below; keep scan honest to copy).
            if (UpgradeCatalog.LevelOf(UpgradeCatalog.MagnetGloves) >= 3)
                reach += 0.05f;
            if (reach <= 0f || player == null || interactor == null) return;
            if (interactor.IsCarrying) return;

            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver)) return;

            float headY = playerCapsule != null
                ? playerCapsule.bounds.max.y
                : player.position.y + 1.7f;
            float maxDx = 0.85f + reach;

            Block[] blocks = FindObjectsByType<Block>(FindObjectsSortMode.None);
            for (int i = 0; i < blocks.Length; i++)
            {
                Block block = blocks[i];
                if (block == null || block.isLanded) continue;
                Vector3 pos = block.transform.position;
                if (Mathf.Abs(pos.x - player.position.x) > maxDx) continue;
                float bottom = pos.y - 0.57f;
                if (bottom < headY - 0.1f || bottom > headY + 1.2f) continue;
                if (!WouldBeCaught(block)) continue;

                if (interactor.TryCatch(block.boxType))
                {
                    // Same removal as Block's own catch path.
                    if (GridManager.Instance != null)
                        GridManager.Instance.RemoveBlockAndCollapse(block);
                    Destroy(block.gameObject);
                    BlockFallEffects.PickupSparkle(
                        player.position + Vector3.up * 1.6f);
                }
                return; // one catch per scan
            }
        }

        // ================= companion auto-dodge =================

        void CompanionDodgeScan()
        {
            int level = UpgradeCatalog.LevelOf(UpgradeCatalog.CompanionDodge);
            if (level <= 0) return;
            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver)) return;

            float chance = level == 1 ? 0.25f : level == 2 ? 0.45f : 0.65f;
            CompanionBase[] companions =
                FindObjectsByType<CompanionBase>(FindObjectsSortMode.None);
            if (companions.Length == 0) return;
            Block[] blocks = FindObjectsByType<Block>(FindObjectsSortMode.None);

            for (int c = 0; c < companions.Length; c++)
            {
                CompanionBase companion = companions[c];
                if (companion == null || !companion.IsOnline) continue;
                DodgeState state = StateFor(companion);
                if (Time.time < state.cooldownUntil) continue;

                Vector3 centre = companion.transform.position + Vector3.up * 0.95f;
                for (int i = 0; i < blocks.Length; i++)
                {
                    Block block = blocks[i];
                    if (block == null || block.isLanded) continue;
                    // Falling boxes stay in the drop grid (|x| <= 4.2);
                    // anything this close to a companion was launched.
                    if (Vector3.Distance(block.transform.position, centre) > 2.3f)
                        continue;
                    int id = block.GetInstanceID();
                    if (state.attempted.Contains(id)) continue;
                    state.attempted.Add(id);
                    if (state.attempted.Count > 64) state.attempted.Clear();

                    if (Random.value > chance) break; // rolled and missed
                    // Sidestep toward the playfield centre: stays on
                    // screen, and the companion's own hit scan (which
                    // reads transform.position) now misses the box.
                    float dir = state.home.x > 0f ? -1f : 1f;
                    state.offsetTarget = dir * 0.95f;
                    state.holdUntil = Time.time + 0.55f;
                    state.cooldownUntil = Time.time + 2f;
                    BlockFallEffects.FloatingText(
                        companion.transform.position + Vector3.up * 2.1f,
                        "DODGED!", new Color(0.45f, 1f, 0.55f), 0.95f);
                    break;
                }
            }
        }

        void UpdateCompanionDodgeMotion()
        {
            if (dodge.Count == 0) return;
            foreach (KeyValuePair<CompanionBase, DodgeState> pair in dodge)
            {
                CompanionBase companion = pair.Key;
                if (companion == null) continue;
                DodgeState state = pair.Value;
                float target = Time.time < state.holdUntil
                    ? state.offsetTarget : 0f;
                if (Mathf.Approximately(state.offset, target)) continue;
                state.offset = Mathf.MoveTowards(
                    state.offset, target, 6f * Time.deltaTime);
                Vector3 pos = companion.transform.position;
                pos.x = state.home.x + state.offset;
                companion.transform.position = pos;
            }
        }

        DodgeState StateFor(CompanionBase companion)
        {
            DodgeState state;
            if (!dodge.TryGetValue(companion, out state))
            {
                state = new DodgeState { home = companion.transform.position };
                dodge[companion] = state;
            }
            return state;
        }

        // ================= reflection helpers =================
        // Forward-compatible writes to fields other streams may add.
        // Every failure is a silent no-op: upgrades must never crash
        // the game because a field is absent or renamed.

        static bool TryGetFloatField(object target, string[] names, out float value)
        {
            value = 0f;
            try
            {
                foreach (string name in names)
                {
                    FieldInfo field = target.GetType().GetField(name,
                        BindingFlags.Public | BindingFlags.Instance);
                    if (field != null && field.FieldType == typeof(float))
                    {
                        value = (float)field.GetValue(target);
                        return true;
                    }
                }
            }
            catch (System.Exception) { }
            return false;
        }

        static void SetFloatField(object target, string[] names, float value)
        {
            try
            {
                foreach (string name in names)
                {
                    FieldInfo field = target.GetType().GetField(name,
                        BindingFlags.Public | BindingFlags.Instance);
                    if (field != null && field.FieldType == typeof(float))
                    {
                        field.SetValue(target, value);
                        return;
                    }
                }
            }
            catch (System.Exception) { }
        }

        static void SetBoolField(object target, string[] names, bool value)
        {
            try
            {
                foreach (string name in names)
                {
                    FieldInfo field = target.GetType().GetField(name,
                        BindingFlags.Public | BindingFlags.Instance);
                    if (field != null && field.FieldType == typeof(bool))
                    {
                        field.SetValue(target, value);
                        return;
                    }
                }
            }
            catch (System.Exception) { }
        }
    }
}
