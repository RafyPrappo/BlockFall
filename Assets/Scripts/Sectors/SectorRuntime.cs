using System.Collections.Generic;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Enemies;
using BlockFall.Equipment;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.UI;
using BlockFall.Upgrades;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BlockFall.Sectors
{
    /// <summary>
    /// Runs the current SectorSession mode inside GameScene: applies
    /// sector/daily tuning over GameManager, builds props, drives the
    /// environmental hazard, tracks the goal, and records the run
    /// (history, bests, achievements, banked gears) exactly once.
    ///
    /// Wiring: none needed. A RuntimeInitializeOnLoadMethod hook
    /// spawns this in GameScene on every load, so the campaign works
    /// without editor setup:
    ///  - Sector 1's goal starts the Construct Conductor boss instead
    ///    of completing instantly; the sector completes when the boss
    ///    falls (OnBossDefeated), or immediately if it cannot start,
    ///  - equipped counters are honoured directly: Ice Cleats skip
    ///    ice drift, Magnet-Proof Boots skip conveyor push and soften
    ///    magnet pull, the Headlamp thins the blackout overlay,
    ///  - tuning goes through GameManager's public fields,
    ///  - deliveries/spawns come from CompanionEvents,
    ///  - combo from ComboTracker, game over from FeelDirector,
    ///  - ice/conveyor push the player rigidbody AFTER
    ///    PlayerController's FixedUpdate (execution order 100),
    ///    because the controller overwrites velocity.x every step,
    ///  - featured-type weight-up converts a share of released boxes
    ///    (type + rebuilt visual) since the spawner's table is fixed,
    ///  - magnets bend falling boxes by transform (blocks are
    ///    kinematic; a rigidbody, if one ever appears, gets force).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class SectorRuntime : MonoBehaviour
    {
        public static SectorRuntime Instance { get; private set; }

        /// <summary>Complete screen is up (GameManager suppresses
        /// Esc-pause while this is true; the screen owns the freeze).</summary>
        public bool IsCompleteShowing { get { return finished; } }

        // ---- bootstrap ----

        static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void HookSceneLoads()
        {
            if (hooked) return;
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TrySpawn(SceneManager.GetActiveScene());
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TrySpawn(scene);
        }

        static void TrySpawn(Scene scene)
        {
            if (scene.name != SectorSession.GameSceneName) return;
            if (Instance != null) return;
            var go = new GameObject("BF_SectorRuntime");
            go.AddComponent<SectorRuntime>();
        }

        // ---- run state ----

        GameManager gm;
        ComboTracker combo;
        SectorDefinition def;      // sector mode only
        DailyChallenge daily;      // daily mode only
        SectorProps props;

        GameObject player;
        Rigidbody playerRb;
        PlayerController playerController;
        PlayerHealth playerHealth;

        int deliveries;
        bool finished;             // goal met, complete screen up
        bool recorded;             // run written to save already
        bool bossStarted;          // Sector 1: Conductor summoned
        bool bossDefeated;         // Sector 1: Conductor down
        float slideVelocity;       // ice floor state
        float ventClock;
        readonly bool[] ventBlasted = new bool[8];
        Color savedAmbient;
        bool ambientChanged;

        // Cached block scan for magnet/conveyor (refreshed 4x/second;
        // per-frame FindObjectsByType would allocate for nothing).
        Block[] blockCache = new Block[0];
        float blockCacheTimer;
        readonly Dictionary<Block, float> lateralVelocity =
            new Dictionary<Block, float>();
        readonly Dictionary<Block, float> beltOffset =
            new Dictionary<Block, float>();

        // Goal pill + intro banner.
        Text goalText;
        Image goalPill;
        string lastGoalText;
        Text bannerTitle;
        Text bannerSub;
        float bannerUntil;         // unscaled time

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        void Start()
        {
            gm = GameManager.Ensure();
            combo = ComboTracker.Ensure();
            FeelDirector feel = FeelDirector.Ensure();
            AchievementToast.Ensure();

            if (SectorSession.Mode == RunMode.Sector)
                def = SectorSession.CurrentSector;
            else if (SectorSession.Mode == RunMode.Daily)
                daily = DailyChallenge.Today;

            player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                playerRb = player.GetComponent<Rigidbody>();
                playerController = player.GetComponent<PlayerController>();
                playerHealth = player.GetComponent<PlayerHealth>();
            }

            ApplyTuningAndEffects();

            props = SectorProps.Build(def != null ? def : SectorCatalog.Get(1));
            if (player != null) props.SetPlayer(player.transform);

            EnemyDirector.SuppressSpawns = false;
            if (def != null && def.hazard == SectorHazardKind.Blackout)
            {
                // Headlamp: thinner darkness overlay + brighter ambient.
                bool headlamp = EquipmentState.HeadlampEquipped;
                props.SetHeadlampEquipped(headlamp);
                savedAmbient = RenderSettings.ambientLight;
                RenderSettings.ambientLight =
                    savedAmbient * (headlamp ? 0.65f : 0.35f);
                ambientChanged = true;
            }

            CompanionEvents.OnDelivered += OnDelivered;
            CompanionEvents.OnBoxSpawnWarning += OnSpawnWarning;
            CompanionEvents.OnBoxReleased += OnBoxReleased;
            combo.ComboChanged += OnComboChanged;
            feel.GameOverStatsReady += OnGameOverStats;
            BossEncounter.OnBossDefeated += OnBossDefeated;

            BuildGoalUi();
            ShowBanner();
        }

        void OnDestroy()
        {
            CompanionEvents.OnDelivered -= OnDelivered;
            CompanionEvents.OnBoxSpawnWarning -= OnSpawnWarning;
            CompanionEvents.OnBoxReleased -= OnBoxReleased;
            if (combo != null) combo.ComboChanged -= OnComboChanged;
            FeelDirector feel = FeelDirector.Instance;
            if (feel != null) feel.GameOverStatsReady -= OnGameOverStats;
            BossEncounter.OnBossDefeated -= OnBossDefeated;
            EnemyDirector.SuppressSpawns = false;
            SectorEffects.Clear();
            if (ambientChanged) RenderSettings.ambientLight = savedAmbient;
            if (Instance == this) Instance = null;
        }

        void ApplyTuningAndEffects()
        {
            float spawnScale = 1f;
            float hazardDelta = 0f;
            SectorEffects.Clear();

            if (def != null)
            {
                spawnScale = def.spawnIntervalScale;
                hazardDelta = def.hazardWeightDelta;
                SectorEffects.ActiveHazard = def.hazard;
                SectorEffects.FeaturedType = def.featuredType;
                SectorEffects.FeaturedConversion = def.featuredConversion;
                SectorEffects.ConvertFromHazardsOnly = true;
            }
            else if (daily != null)
            {
                spawnScale = daily.SpawnIntervalScale;
                hazardDelta = daily.HazardWeightDelta;
                SectorEffects.FeaturedType = daily.FeaturedType;
                SectorEffects.FeaturedConversion = daily.FeaturedConversion;
                SectorEffects.ConvertFromHazardsOnly =
                    daily.ConvertFromHazardsOnly;
            }

            if (gm != null)
            {
                // GameConfig (if any) already applied in GameManager
                // Awake; sector/daily tuning layers on top for this run.
                gm.startSpawnInterval *= spawnScale;
                gm.minSpawnInterval *= spawnScale;
                gm.hazardWeightStart = Mathf.Clamp(
                    gm.hazardWeightStart + hazardDelta, 0f, 0.8f);
                gm.hazardWeightEnd = Mathf.Clamp(
                    gm.hazardWeightEnd + hazardDelta, 0f, 0.8f);
            }
        }

        // ---- events ----

        void OnDelivered(CompanionSide side, BoxTypeData data,
                         bool correctZone, bool companionOnline)
        {
            if (!correctZone || finished) return;
            deliveries++;
            SaveSystem.Data.totalDeliveries++;
            SaveSystem.Save();
            Achievements.ReportDelivery();
        }

        void OnSpawnWarning(int column, float worldX, BoxType type,
                            float leadSeconds)
        {
            if (SectorEffects.Blackout && props != null)
                props.ShowTelegraph(worldX);
        }

        void OnBoxReleased(int column, float worldX, BoxType type)
        {
            if (props != null) props.HideTelegraph();
            MaybeConvert(column, type);
        }

        void OnComboChanged(int streak, int multiplier)
        {
            Achievements.ReportCombo(streak, multiplier);
        }

        void OnGameOverStats(RunStats stats)
        {
            RecordGameOver();
        }

        /// <summary>
        /// Featured-type weight-up: swap a share of just-released
        /// boxes to the sector/daily featured type, visual included.
        /// BoxFallAnimator caches the old visual child but null-guards
        /// every use, so a converted box simply loses its wobble.
        /// </summary>
        void MaybeConvert(int column, BoxType type)
        {
            float chance = SectorEffects.FeaturedConversion;
            if (chance <= 0f || finished) return;
            BoxType featured = SectorEffects.FeaturedType;
            if (type == featured) return;
            if (SectorEffects.ConvertFromHazardsOnly)
            {
                if (!BoxTypes.Get(type).isHazard) return;
            }
            else if (type != BoxType.Light && type != BoxType.Medium)
            {
                return; // Useful Surge only upgrades plain boxes
            }
            if (Random.value > chance) return;

            Block[] blocks = FindObjectsByType<Block>();
            foreach (Block block in blocks)
            {
                if (block == null || block.column != column
                    || block.isLanded || block.boxType != type
                    || block.transform.position.y < 6.5f)
                    continue;
                var visuals = new List<GameObject>();
                foreach (Transform child in block.transform)
                    if (child.name.StartsWith("BoxVisual"))
                        visuals.Add(child.gameObject);
                foreach (GameObject visual in visuals) Destroy(visual);
                BoxVisualBuilder.Build(featured, block.transform);
                block.boxType = featured;
                block.damageToPlayer = BoxTypes.Get(featured).fallingDamage;
                block.name = "Block_" + featured;
                return;
            }
        }

        // ---- per-frame ----

        void Update()
        {
            UpdateBanner();
            // No fresh enemy machines behind the complete screen or a
            // shop modal. SectorRuntime owns this flag in GameScene;
            // the boss pauses spawns separately via BossModeActive.
            EnemyDirector.SuppressSpawns = finished
                || EquipmentShopUI.IsOpen
                || UpgradeShopUI.IsOpen;
            if (gm == null) return;

            if (finished)
            {
                // Complete screen owns the freeze. If the pause key
                // toggled GameManager meanwhile, undo it so the pause
                // panel and a running game never sit under the card.
                if (gm.IsPaused) gm.SetPaused(false);
                if (Time.timeScale != 0f) Time.timeScale = 0f;
                return;
            }
            if (gm.IsGameOver)
            {
                RecordGameOver(); // fallback if the stats event missed
                return;
            }
            if (gm.IsPaused) return;

            RefreshBlockCache();
            if (SectorEffects.MagneticPull) UpdateMagnets();
            if (SectorEffects.ConveyorFloor)
            {
                UpdateConveyorBoxes();
                UpdateVents();
            }
            UpdateGoal();
        }

        void FixedUpdate()
        {
            if (finished || gm == null || gm.IsPaused || gm.IsGameOver)
                return;
            if (playerRb == null || playerController == null) return;
            if (!playerController.IsGrounded)
            {
                slideVelocity = playerRb.linearVelocity.x;
                return;
            }

            Vector3 vel = playerRb.linearVelocity;
            if (SectorEffects.IceFloor && !EquipmentState.IceCleatsEquipped)
            {
                // PlayerController already set vel.x from input this
                // step; ease toward it instead of snapping, and decay
                // slowly with no input, so stops slide and starts drift.
                bool pushing = Mathf.Abs(playerController.HorizontalInput) > 0.1f;
                float rate = pushing ? 2.4f : 0.55f;
                float blend = 1f - Mathf.Exp(-rate * Time.fixedDeltaTime);
                slideVelocity = Mathf.Lerp(slideVelocity, vel.x, blend);
                vel.x = slideVelocity;
                playerRb.linearVelocity = vel;
            }
            else if (SectorEffects.ConveyorFloor
                     && !EquipmentState.ConveyorResist)
            {
                float x = playerRb.position.x;
                if (Mathf.Abs(x) >= 1.6f && Mathf.Abs(x) <= 5.225f)
                {
                    vel.x += Mathf.Sign(x) * 1.7f; // belt drag outward
                    playerRb.linearVelocity = vel;
                }
            }
        }

        void RefreshBlockCache()
        {
            blockCacheTimer -= Time.deltaTime;
            if (blockCacheTimer > 0f) return;
            blockCacheTimer = 0.25f;
            blockCache = FindObjectsByType<Block>();
        }

        void UpdateMagnets()
        {
            if (props == null || props.MagnetPoints.Length == 0) return;
            GridManager grid = GridManager.Instance;
            float dt = Time.deltaTime;
            foreach (Block block in blockCache)
            {
                if (block == null || block.IsHeld) continue; // drone grip wins
                Vector3 pos = block.transform.position;
                if (block.isLanded)
                {
                    // Settle back onto the grid column it reserved.
                    if (grid == null) continue;
                    float homeX = grid.GetColumnX(block.column);
                    if (Mathf.Abs(pos.x - homeX) > 0.01f)
                    {
                        pos.x = Mathf.MoveTowards(pos.x, homeX, 2.5f * dt);
                        block.transform.position = pos;
                    }
                    lateralVelocity.Remove(block);
                    continue;
                }
                // Only truly falling boxes curve: above their landing
                // row, not sliding sideways from a push.
                if (grid != null
                    && pos.y < grid.GetStackY(block.row) + 0.3f)
                    continue;
                if (pos.y < 1.2f) continue;

                Vector3 magnet = props.MagnetPoints[0];
                float best = float.MaxValue;
                foreach (Vector3 point in props.MagnetPoints)
                {
                    float d = Mathf.Abs(point.x - pos.x);
                    if (d < best) { best = d; magnet = point; }
                }
                float dx = magnet.x - pos.x;
                float accel = Mathf.Clamp(dx, -1f, 1f) * 4.2f
                    * (1f - Mathf.Min(Mathf.Abs(dx) / 5.225f, 0.7f));
                // Magnet-Proof Boots: the curve is still readable but
                // far weaker, so drops stay close to their column.
                if (EquipmentState.MagnetPullResist) accel *= 0.4f;

                Rigidbody rb = block.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.AddForce(new Vector3(accel, 0f, 0f),
                                ForceMode.Acceleration);
                    continue;
                }
                float vx;
                lateralVelocity.TryGetValue(block, out vx);
                vx = (vx + accel * dt) * (1f - 0.6f * dt);
                lateralVelocity[block] = vx;
                pos.x = Mathf.Clamp(pos.x + vx * dt, -4.65f, 4.65f);
                block.transform.position = pos;
            }
        }

        void UpdateConveyorBoxes()
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return;
            float dt = Time.deltaTime;
            foreach (Block block in blockCache)
            {
                if (block == null || !block.isLanded || block.row != 0)
                    continue;
                // Only lone floor boxes ride the belt: moving a box
                // out from under a stack would break grid bookkeeping.
                if (grid.GetColumnHeight(block.column) != 1) continue;
                float homeX = grid.GetColumnX(block.column);
                if (Mathf.Abs(homeX) < 1.6f) continue; // neutral centre
                float dir = Mathf.Sign(homeX);
                float offset;
                beltOffset.TryGetValue(block, out offset);
                offset += dir * 1.1f * dt;
                if (Mathf.Abs(offset) >= 0.62f)
                {
                    int target = block.column + (dir > 0f ? 1 : -1);
                    if (grid.MoveBlock(block, target))
                    {
                        beltOffset.Remove(block);
                        continue; // OnPushed slides it to the new column
                    }
                    offset = dir * 0.45f; // belt end / blocked: hold there
                }
                beltOffset[block] = offset;
                Vector3 pos = block.transform.position;
                pos.x = homeX + offset;
                block.transform.position = pos;
            }
        }

        void UpdateVents()
        {
            if (props == null) return;
            ventClock += Time.deltaTime;
            const float period = 4.6f;
            for (int i = 0; i < props.Vents.Count; i++)
            {
                VentVisual vent = props.Vents[i];
                float phase = (ventClock + i * 1.35f) % period;
                bool warning = phase > 3.0f && phase <= 3.9f;
                bool blasting = phase > 3.9f;

                if (vent.grate != null)
                {
                    Color grateColor = blasting
                        ? new Color(1f, 0.55f, 0.15f)
                        : warning
                            ? Color.Lerp(new Color(0.45f, 0.15f, 0.08f),
                                         new Color(1f, 0.45f, 0.12f),
                                         0.5f + 0.5f * Mathf.Sin(
                                             Time.time * 14f))
                            : new Color(0.35f, 0.12f, 0.08f);
                    Material mat = vent.grate.sharedMaterial;
                    mat.color = grateColor;
                    if (mat.HasProperty("_BaseColor"))
                        mat.SetColor("_BaseColor", grateColor);
                }
                if (vent.flame != null)
                {
                    vent.flame.gameObject.SetActive(warning || blasting);
                    float height = blasting ? 2.6f
                        : 0.35f + 0.15f * Mathf.Sin(Time.time * 20f + i);
                    vent.flame.localScale = new Vector3(0.85f, height, 0.85f);
                    vent.flame.localPosition = new Vector3(
                        vent.x, 0.25f + height * 0.5f, -0.1f);
                }

                if (blasting && i < ventBlasted.Length && !ventBlasted[i])
                {
                    ventBlasted[i] = true;
                    if (player != null && playerHealth != null
                        && Mathf.Abs(player.transform.position.x - vent.x) < 0.6f
                        && player.transform.position.y < 2.4f)
                        playerHealth.TakeDamage(1);
                }
                if (!blasting && i < ventBlasted.Length)
                    ventBlasted[i] = false;
            }
        }

        // ---- goals / run end ----

        int GoalProgress
        {
            get
            {
                if (daily != null) return gm != null ? gm.Score : 0;
                if (def == null) return 0;
                switch (def.goalKind)
                {
                    case SectorGoalKind.Survive:
                        return gm != null ? Mathf.FloorToInt(gm.Elapsed) : 0;
                    case SectorGoalKind.Deliveries:
                        return deliveries;
                    default:
                        return gm != null ? gm.Score : 0;
                }
            }
        }

        int GoalTarget
        {
            get { return daily != null ? daily.ScoreGoal
                        : def != null ? def.goalValue : 0; }
        }

        void UpdateGoal()
        {
            if (goalText != null && bossStarted && !bossDefeated)
            {
                if (lastGoalText != "BOSS")
                {
                    lastGoalText = "BOSS";
                    goalText.text = "BOSS - CONSTRUCT CONDUCTOR";
                    if (goalPill != null) goalPill.gameObject.SetActive(true);
                }
            }
            else if (goalText != null && (def != null || daily != null))
            {
                string label = (daily != null
                        ? "DAILY " + daily.Name.ToUpper() + "  "
                        : "SECTOR " + def.sectorId + "  ")
                    + GoalProgress + " / " + GoalTarget
                    + (def != null && def.goalKind == SectorGoalKind.Survive
                        ? "s" : "");
                if (label != lastGoalText)
                {
                    lastGoalText = label;
                    goalText.text = label;
                }
            }
            else if (goalText != null && lastGoalText != "ENDLESS")
            {
                // Endless: no goal banner at all.
                lastGoalText = "ENDLESS";
                goalText.text = "";
                if (goalPill != null) goalPill.gameObject.SetActive(false);
            }

            if ((def != null || daily != null)
                && GoalProgress >= GoalTarget)
            {
                if (def != null && def.sectorId == 1 && !bossDefeated)
                {
                    // Sector 1 finale: reaching the goal summons the
                    // Construct Conductor; the sector completes when
                    // it falls. If the boss cannot start (already
                    // active somehow), complete normally rather than
                    // stranding the player past the goal.
                    if (!bossStarted)
                    {
                        bossStarted = true;
                        if (!BossEncounter.StartBoss())
                            CompleteSector();
                    }
                }
                else if (def != null) CompleteSector();
                else CompleteDaily();
            }
            if (def == null && daily == null && gm != null)
                Achievements.ReportEndlessScore(gm.Score);
        }

        int StarsEarned()
        {
            int stars = 1;
            float hpFrac = playerHealth != null && playerHealth.maxHP > 0
                ? playerHealth.currentHP / (float)playerHealth.maxHP : 0f;
            if (hpFrac >= 0.6f) stars++;
            bool parMet = def.parSeconds > 0f
                ? gm.Elapsed <= def.parSeconds
                : deliveries >= 8; // survival sector: work while you last
            if (parMet) stars++;
            return stars;
        }

        string StatsLine()
        {
            int total = Mathf.FloorToInt(gm.Elapsed);
            return "Score " + gm.Score + "    Stage " + gm.Stage
                + "    Time " + (total / 60) + ":"
                + (total % 60).ToString("00")
                + "\nDeliveries " + deliveries
                + "    Best combo " + (combo != null ? combo.BestCombo : 0);
        }

        RunRecord MakeRecord(string result)
        {
            return new RunRecord
            {
                date = System.DateTime.Now.ToString("yyyy-MM-dd"),
                mode = SectorSession.ModeLabel,
                result = result,
                score = gm.Score,
                gears = gm.Gears,
                stage = gm.Stage,
                deliveries = deliveries,
                bestCombo = combo != null ? combo.BestCombo : 0,
                seconds = gm.Elapsed,
            };
        }

        void OnBossDefeated()
        {
            if (finished) return;
            Achievements.ReportBossKill();
            Achievements.ReportGearsEarned();
            if (def != null && def.sectorId == 1 && bossStarted)
            {
                bossDefeated = true;
                CompleteSector();
            }
        }

        void CompleteSector()
        {
            finished = true;
            int stars = StarsEarned();
            bool fullHp = playerHealth != null
                && playerHealth.currentHP >= playerHealth.maxHP;
            bool firstClear = SaveSystem.RecordSectorClear(
                def.sectorId, stars);
            int clearBonus = firstClear
                ? def.gearsReward + 5 * stars
                : 5 + stars;
            // Single banking owner: UpgradeApplier converts the run
            // earnings (run Gears + Score/stage bonus) into MetaGears
            // once; the sector deposits only its clear bonus on top.
            int banked = UpgradeApplier.Ensure().BankRunEarnings();
            GearsWallet.Deposit(clearBonus,
                "sector " + def.sectorId + " clear");
            Achievements.ReportSectorClear(def.sectorId, fullHp);
            Achievements.ReportGearsEarned();
            // Boss defeat already fired the SectorClear taunt via
            // TauntSystem's own subscription; don't double it.
            if (!bossDefeated) TauntSystem.NotifySectorClear();
            if (!recorded)
            {
                recorded = true;
                SaveSystem.RecordRun(MakeRecord(
                    "Cleared " + stars + " star" + (stars == 1 ? "" : "s")));
            }
            Time.timeScale = 0f;
            SectorCompleteUI.ShowSector(def, stars, StatsLine(),
                                        banked, clearBonus);
        }

        void CompleteDaily()
        {
            finished = true;
            bool firstClearToday = !daily.Cleared;
            int clearBonus = firstClearToday ? daily.GearsReward : 5;
            // Run earnings bank via UpgradeApplier (once per run);
            // the daily deposits only its clear bonus.
            int banked = UpgradeApplier.Ensure().BankRunEarnings();
            GearsWallet.Deposit(clearBonus, "daily clear");
            SaveSystem.RecordDaily(daily.DateKey, gm.Score, true);
            Achievements.ReportDailyClear();
            Achievements.ReportGearsEarned();
            if (!recorded)
            {
                recorded = true;
                SaveSystem.RecordRun(MakeRecord("Daily cleared"));
            }
            Time.timeScale = 0f;
            SectorCompleteUI.ShowDaily(daily, StatsLine(),
                                       banked, clearBonus);
        }

        void RecordGameOver()
        {
            if (recorded || finished || gm == null) return;
            recorded = true;
            // Run earnings are banked even on a failed shift. The
            // applier owns banking; calling its idempotent entry point
            // here (instead of depositing gm.Gears, which would bank
            // twice) also settles the lifetime stat before the
            // achievement check below, whichever Update runs first.
            UpgradeApplier.Ensure().BankRunEarnings();
            Achievements.ReportGearsEarned();
            if (def == null && daily == null)
            {
                SaveSystem.RecordEndless(gm.Score, gm.Stage, gm.Elapsed);
                Achievements.ReportEndlessScore(gm.Score);
            }
            else if (daily != null)
            {
                SaveSystem.RecordDaily(daily.DateKey, gm.Score, false);
            }
            SaveSystem.RecordRun(MakeRecord("Shift over"));
        }

        // ---- goal pill / banner UI ----

        void BuildGoalUi()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_SectorGoalCanvas", 16);
            Transform root = canvas.transform;
            Vector2 tc = new Vector2(0.5f, 1f);
            goalPill = BlockFallUI.PanelImage(root, "GoalPill",
                BlockFallUI.Ink, tc, new Vector2(0f, -188f),
                new Vector2(560f, 56f));
            goalPill.raycastTarget = false;
            goalPill.gameObject.SetActive(def != null || daily != null);
            goalText = BlockFallUI.Label(root, "GoalText", "", 30,
                def != null ? def.accent : BlockFallUI.Cream, tc,
                new Vector2(0f, -188f), new Vector2(560f, 56f));
            goalText.raycastTarget = false;

            // Top band under goal pill, clear of Optimizer eye centre.
            Image bannerBg = BlockFallUI.PanelImage(root, "BannerBg",
                BlockFallUI.Ink, tc, new Vector2(0f, -300f),
                new Vector2(980f, 132f));
            bannerBg.raycastTarget = false;
            bannerTitle = BlockFallUI.Label(root, "BannerTitle", "", 58,
                BlockFallUI.Cream, tc, new Vector2(0f, -278f),
                new Vector2(940f, 72f));
            bannerTitle.raycastTarget = false;
            bannerSub = BlockFallUI.Label(root, "BannerSub", "", 36,
                BlockFallUI.Dim, tc, new Vector2(0f, -338f),
                new Vector2(1400f, 56f), TextAnchor.MiddleCenter,
                FontStyle.Italic);
            bannerSub.raycastTarget = false;
        }

        void ShowBanner()
        {
            if (def != null)
            {
                bannerTitle.text = "SECTOR " + def.sectorId + " - "
                    + def.displayName.ToUpper();
                bannerTitle.color = def.accent;
                bannerSub.text = def.GoalText + ". " + def.tagline;
            }
            else if (daily != null)
            {
                bannerTitle.text = "DAILY - " + daily.Name.ToUpper();
                bannerTitle.color = new Color(1f, 0.82f, 0.20f);
                bannerSub.text = "Score " + daily.ScoreGoal + ". "
                    + daily.Description;
            }
            else
            {
                bannerTitle.text = "ENDLESS SHIFT";
                bannerSub.text = "Best score "
                    + SaveSystem.Data.endlessBestScore
                    + ". Survive as long as you can.";
            }
            bannerUntil = Time.unscaledTime + 3.4f;
        }

        void UpdateBanner()
        {
            if (bannerTitle == null) return;
            float remaining = bannerUntil - Time.unscaledTime;
            bool visible = remaining > 0f;
            if (bannerTitle.gameObject.activeSelf != visible)
            {
                bannerTitle.gameObject.SetActive(visible);
                Transform bgT = bannerTitle.transform.parent.Find("BannerBg");
                if (bgT != null) bgT.gameObject.SetActive(visible);
                bannerSub.gameObject.SetActive(visible);
            }
            if (!visible) return;
            float alpha = Mathf.Clamp01(remaining / 0.8f);
            Color title = bannerTitle.color;
            title.a = alpha;
            bannerTitle.color = title;
            Color sub = bannerSub.color;
            sub.a = alpha;
            bannerSub.color = sub;
        }
    }
}
