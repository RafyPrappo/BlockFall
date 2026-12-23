using System;
using System.Collections.Generic;
using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BlockFall.Enemies
{
    /// <summary>
    /// Sector 1 finale: the Construct Conductor, a gantry-crane boss
    /// spanning the top of the arena. It conducts the drop zone like an
    /// orchestra — volleys of boxes on the beat, a sweep panel across
    /// the floor, a magnet pull — and periodically lowers its glowing
    /// core into headbutt-launch range. Launched boxes are the only
    /// weapon: 1 damage each, 2 for Heavy Iron. Armoured (core raised,
    /// cage shut) hits clang off harmlessly, which teaches the window.
    ///
    /// Phases by health: P1 volleys only; P2 adds sweep + magnet pull
    /// and faster beats; P3 enrages (denser volleys incl. Heavy Iron,
    /// quicker sweep, shorter but more frequent core exposure).
    /// Volleys always include launchable boxes, so the player never
    /// runs out of ammunition while normal spawns are paused.
    ///
    /// Trigger API for the sector system:
    ///   BossEncounter.StartBoss()          — start now (returns false
    ///                                        if one is already active)
    ///   BossEncounter.AutoTriggerStage = N — director auto-starts at
    ///                                        stage N (default 0 = off)
    ///   OnBossStarted / OnBossPhaseChanged / OnBossDefeated events
    /// Victory pays score + gears and raises OnBossDefeated (sector
    /// clear); defeat is the normal game over — the boss simply stops.
    /// During the fight EnemyDirector.BossModeActive pauses enemy
    /// spawns and the BlockSpawner is disabled (it has no pause API;
    /// its previous enabled state is restored afterwards).
    /// </summary>
    public class BossEncounter : MonoBehaviour
    {
        public static BossEncounter Instance { get; private set; }
        public static bool IsActive
        { get { return Instance != null && !Instance.finished; } }

        /// <summary>Stage at which EnemyDirector auto-starts the boss.
        /// 0 (default) = never; the sector system calls StartBoss().</summary>
        public static int AutoTriggerStage = 0;

        public static event Action OnBossStarted;
        public static event Action<int> OnBossPhaseChanged;
        public static event Action OnBossDefeated;

        [Header("Tuning")]
        public int maxHealth = 12;
        public int scoreReward = 300;
        public int gearReward = 15;
        public float exposeSeconds = 4.0f;

        public int Health { get; private set; }
        public int Phase { get; private set; }
        public bool CoreExposed { get { return state == State.Expose; } }

        enum State { Intro, Idle, VolleyTelegraph, VolleyDrop,
                     SweepTelegraph, Sweep, MagnetTelegraph, MagnetPull,
                     MagnetDrop, Expose, Dying, Done }
        State state = State.Intro;

        BossParts parts;
        EnemyFlash flash;
        MaterialPropertyBlock mpb;
        Vector3 pupilRest;

        float stateTimer;
        float introT;
        float carriageX;
        float coreLocalY = CoreClosedY;
        float cageOpen;                 // 0 shut .. 1 open
        int attacksSinceExpose;
        int attackCycle;
        bool finished;
        bool rewardsPaid;
        float burstTimer;

        // Volley bookkeeping
        readonly List<int> volleyColumns = new List<int>();
        readonly List<WarningTelegraph> volleyDiscs = new List<WarningTelegraph>();
        int volleyIndex;
        float volleyDropTimer;

        // Sweep / magnet bookkeeping
        float sweepDir = 1f;
        float sweepX;
        bool sweepHitDone;
        EnemyTelegraph lane;
        EnemyTelegraph beam;
        WarningTelegraph disc;
        BoxType stolenType;
        bool stoleBox;
        int magnetDropColumn = -1;

        BlockSpawner pausedSpawner;
        bool spawnerWasEnabled;

        // UI
        GameObject uiRoot;
        RectTransform healthFill;
        Text phaseLabel;
        Text bannerLabel;
        float bannerTimer;
        float bannerDuration;

        const float CoreClosedY = -1.6f;    // local to carriage (world ~6.3)
        const float CoreExposedY = -3.75f;  // world ~4.15: launch apex reach
        const float CarriageY = BossVisualBuilder.GantryY - 0.95f;

        public static bool StartBoss()
        {
            if (IsActive) return false;
            GameObject go = new GameObject("BF_BossEncounter");
            BossEncounter boss = go.AddComponent<BossEncounter>();
            boss.Begin();
            return true;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Health = maxHealth;
            Phase = 1;
            parts = BossVisualBuilder.Build(transform);
            flash = gameObject.AddComponent<EnemyFlash>();
            flash.Register(parts.AllRenderers);
            mpb = new MaterialPropertyBlock();
            pupilRest = parts.Pupil.localPosition;
            transform.position = new Vector3(0f, 2.4f, 0f); // intro drop-in
            BuildUI();
            SetHealthBar(1f);
            uiRoot.SetActive(false);
        }

        void Begin()
        {
            EnemyDirector.BossModeActive = true;
            EnemyDirector director = EnemyDirector.Instance;
            if (director != null) director.ClearAllEnemies(false);

            pausedSpawner = FindAnyObjectByType<BlockSpawner>();
            if (pausedSpawner != null)
            {
                spawnerWasEnabled = pausedSpawner.enabled;
                pausedSpawner.enabled = false;
            }

            state = State.Intro;
            introT = 0f;
            uiRoot.SetActive(true);
            ShowBanner("CONSTRUCT CONDUCTOR", 2.2f);
            EnemyAudio.Horn(new Vector3(0f, 7f, 0f), 0.45f);
            if (OnBossStarted != null) OnBossStarted();
        }

        void OnDestroy()
        {
            RestoreSpawner();
            if (Instance == this)
            {
                Instance = null;
                EnemyDirector.BossModeActive = false;
            }
            ClearTelegraphs();
            if (uiRoot != null) Destroy(uiRoot);
        }

        void RestoreSpawner()
        {
            if (pausedSpawner != null)
            {
                pausedSpawner.enabled = spawnerWasEnabled;
                pausedSpawner = null;
            }
        }

        void Update()
        {
            UpdateBanner(Time.unscaledDeltaTime);
            if (finished) return;
            if (!EnemyContext.GameRunning) return;
            float dt = Time.deltaTime;
            stateTimer -= dt;

            CheckCoreHit();
            if (finished) return;

            switch (state)
            {
                case State.Intro: TickIntro(dt); break;
                case State.Idle: TickIdle(dt); break;
                case State.VolleyTelegraph: TickVolleyTelegraph(dt); break;
                case State.VolleyDrop: TickVolleyDrop(dt); break;
                case State.SweepTelegraph: TickSweepTelegraph(dt); break;
                case State.Sweep: TickSweep(dt); break;
                case State.MagnetTelegraph: TickMagnetTelegraph(dt); break;
                case State.MagnetPull: TickMagnetPull(dt); break;
                case State.MagnetDrop: TickMagnetDrop(dt); break;
                case State.Expose: TickExpose(dt); break;
                case State.Dying: TickDying(dt); break;
            }

            Animate(dt);
        }

        // ---------- phases / pacing ----------

        float PhaseSpeed
        {
            get { return Phase == 1 ? 1f : Phase == 2 ? 1.25f : 1.55f; }
        }

        void UpdatePhase()
        {
            float frac = (float)Health / Mathf.Max(1, maxHealth);
            int phase = frac > 0.66f ? 1 : frac > 0.33f ? 2 : 3;
            if (phase == Phase) return;
            Phase = phase;
            if (phaseLabel != null) phaseLabel.text = "PHASE " + Phase;
            ShowBanner(Phase == 2 ? "TEMPO UP!" : "FINAL MOVEMENT!", 1.6f);
            EnemyAudio.Horn(new Vector3(carriageX, 7f, 0f), 0.5f);
            CameraShake.AddTrauma(0.3f);
            if (OnBossPhaseChanged != null) OnBossPhaseChanged(Phase);
        }

        // ---------- states ----------

        void TickIntro(float dt)
        {
            introT += dt / 1.6f;
            float t = Mathf.Clamp01(introT);
            float ease = 1f - (1f - t) * (1f - t);
            transform.position = new Vector3(0f, Mathf.Lerp(2.4f, 0f, ease), 0f);
            carriageX = Mathf.Sin(Time.time * 0.7f) * 1.2f;
            if (t >= 1f)
            {
                transform.position = Vector3.zero;
                CameraShake.AddTrauma(0.35f);
                CameraDirector.BossMoment(parts.Core, defeat: false);
                EnemyAudio.Play(SfxId.BoxLandHeavy, Vector3.zero, 1f, 0.5f);
                EnterIdle(1.2f);
            }
        }

        void EnterIdle(float pause)
        {
            state = State.Idle;
            stateTimer = pause / PhaseSpeed;
        }

        void TickIdle(float dt)
        {
            // Carriage drifts toward the player's side, conducting.
            float want = Mathf.Clamp(EnemyContext.PlayerPos.x * 0.55f, -3.4f, 3.4f);
            carriageX = Mathf.MoveTowards(carriageX, want, 2.2f * dt);
            if (stateTimer > 0f) return;

            // Guaranteed exposure window every two attacks.
            if (attacksSinceExpose >= 2)
            {
                attacksSinceExpose = 0;
                state = State.Expose;
                stateTimer = exposeSeconds * (Phase == 3 ? 0.8f : 1f);
                ShowBanner("CORE EXPOSED!", 1.3f);
                EnemyAudio.Play(SfxId.StageUp, new Vector3(carriageX, 6f, 0f),
                                0.8f, 0.8f);
                return;
            }

            attacksSinceExpose++;
            attackCycle++;
            if (Phase == 1)
            {
                StartVolley();
            }
            else
            {
                // Rotate volley / sweep / magnet so patterns stay readable.
                int pick = attackCycle % 3;
                if (pick == 1) StartSweep();
                else if (pick == 2) StartMagnet();
                else StartVolley();
            }
        }

        // ----- volley -----

        void StartVolley()
        {
            GridManager grid = GridManager.Instance;
            volleyColumns.Clear();
            if (grid == null) { EnterIdle(1f); return; }

            int count = Phase == 1 ? 3 : Phase == 2 ? 4 : 5;
            int playerCol = EnemyBoxDropper.PlayerColumn();
            if (Phase >= 2 && playerCol >= 0)
                volleyColumns.Add(playerCol);
            int guard = 0;
            while (volleyColumns.Count < count && guard++ < 40)
            {
                int col = EnemyBoxDropper.RandomOpenColumn();
                if (col < 0) break;
                if (!volleyColumns.Contains(col)) volleyColumns.Add(col);
            }
            if (volleyColumns.Count == 0) { EnterIdle(1f); return; }

            ClearVolleyDiscs();
            for (int i = 0; i < volleyColumns.Count; i++)
            {
                int col = volleyColumns[i];
                int row = Mathf.Min(grid.GetColumnHeight(col), grid.maxRows - 1);
                volleyDiscs.Add(BlockFallEffects.CreateWarningShadow(
                    new Vector3(grid.GetColumnX(col), grid.GetStackY(row), -0.2f)));
            }
            state = State.VolleyTelegraph;
            stateTimer = 0.85f / PhaseSpeed;
            EnemyAudio.Horn(new Vector3(carriageX, 7f, 0f), 0.75f);
        }

        void TickVolleyTelegraph(float dt)
        {
            float progress = 1f - Mathf.Clamp01(stateTimer * PhaseSpeed / 0.85f);
            for (int i = 0; i < volleyDiscs.Count; i++)
                if (volleyDiscs[i] != null) volleyDiscs[i].SetProgress(progress);
            carriageX = Mathf.MoveTowards(carriageX, 0f, 1.6f * dt);
            if (stateTimer > 0f) return;
            state = State.VolleyDrop;
            volleyIndex = 0;
            volleyDropTimer = 0f;
        }

        void TickVolleyDrop(float dt)
        {
            volleyDropTimer -= dt;
            if (volleyDropTimer > 0f) return;
            if (volleyIndex >= volleyColumns.Count)
            {
                ClearVolleyDiscs();
                EnterIdle(1.5f);
                return;
            }
            int col = EnemyBoxDropper.NearestOpenColumn(volleyColumns[volleyIndex]);
            if (col >= 0)
            {
                // Launchable types only (ammunition), Heavy Iron as the
                // phase-3 finale note.
                BoxType type;
                bool last = volleyIndex == volleyColumns.Count - 1;
                if (Phase == 3 && last) type = BoxType.HeavyIron;
                else if (volleyIndex % 3 == 1) type = BoxType.Fire;
                else if (volleyIndex % 3 == 2 && Phase >= 2) type = BoxType.Magnetic;
                else type = BoxType.Medium;
                EnemyBoxDropper.DropBox(type, col, 8.2f);
                EnemyAudio.Play(SfxId.CatchPop,
                    new Vector3(carriageX, 7.5f, 0f), 0.55f, 0.9f);
            }
            if (volleyIndex < volleyDiscs.Count && volleyDiscs[volleyIndex] != null)
            {
                Destroy(volleyDiscs[volleyIndex].gameObject);
                volleyDiscs[volleyIndex] = null;
            }
            volleyIndex++;
            volleyDropTimer = 0.30f / PhaseSpeed;
        }

        // ----- sweep -----

        void StartSweep()
        {
            sweepDir = EnemyContext.PlayerPos.x >= 0f ? -1f : 1f;
            sweepX = -sweepDir * 6.1f;
            sweepHitDone = false;
            parts.SweepPanel.gameObject.SetActive(true);
            lane = EnemyTelegraph.FloorLane(-6.1f, 6.1f,
                new Color(1f, 0.72f, 0.15f, 0.30f), 0.55f);
            state = State.SweepTelegraph;
            stateTimer = 0.9f / PhaseSpeed;
            EnemyAudio.Horn(new Vector3(sweepX, 2f, 0f), 0.6f);
            EnemyAnim.Label(new Vector3(sweepX, 2.9f, 0f), "SWEEP!",
                new Color(1f, 0.62f, 0.25f), 1.05f);
        }

        void TickSweepTelegraph(float dt)
        {
            if (lane != null)
                lane.SetUrgency(1f - stateTimer * PhaseSpeed / 0.9f);
            carriageX = Mathf.MoveTowards(carriageX,
                Mathf.Clamp(sweepX, -4.6f, 4.6f), 6f * dt);
            if (stateTimer > 0f) return;
            if (lane != null) Destroy(lane.gameObject);
            lane = null;
            state = State.Sweep;
            EnemyAudio.Play(SfxId.PushScrape, new Vector3(sweepX, 1f, 0f),
                            0.95f, 0.8f);
        }

        void TickSweep(float dt)
        {
            float speed = 4.3f * PhaseSpeed;
            sweepX += sweepDir * speed * dt;
            carriageX = Mathf.Clamp(sweepX, -4.6f, 4.6f);
            if (UnityEngine.Random.value < dt * 12f)
                BlockFallEffects.LandingDust(new Vector3(sweepX, 0.3f, -0.2f));

            if (!sweepHitDone
                && EnemyContext.TryHitPlayer(sweepX, 0.55f, 1.85f, 1,
                                             sweepDir * 7f, 3.6f))
                sweepHitDone = true;

            if (Mathf.Abs(sweepX) >= 6.1f)
            {
                parts.SweepPanel.gameObject.SetActive(false);
                EnterIdle(1.4f);
            }
        }

        // ----- magnet pull -----

        void StartMagnet()
        {
            stoleBox = false;
            state = State.MagnetTelegraph;
            stateTimer = 0.85f / PhaseSpeed;
            beam = EnemyTelegraph.ColumnBeam(EnemyContext.PlayerPos.x, 6.4f,
                new Color(0.72f, 0.35f, 1f, 0.30f));
            EnemyAnim.Label(EnemyContext.PlayerPos + Vector3.up * 2.7f,
                "MAGNET PULL — CROUCH!", new Color(0.85f, 0.55f, 1f), 0.95f);
            EnemyAudio.Horn(new Vector3(carriageX, 7f, 0f), 0.9f);
        }

        void TickMagnetTelegraph(float dt)
        {
            float playerX = EnemyContext.PlayerPos.x;
            carriageX = Mathf.MoveTowards(carriageX,
                Mathf.Clamp(playerX, -4.6f, 4.6f), 6f * dt);
            if (beam != null)
            {
                Vector3 bp = beam.transform.position;
                bp.x = carriageX;
                beam.transform.position = bp;
                beam.SetUrgency(1f - stateTimer * PhaseSpeed / 0.85f);
            }
            if (stateTimer > 0f) return;
            state = State.MagnetPull;
            stateTimer = 1.7f / PhaseSpeed;
        }

        void TickMagnetPull(float dt)
        {
            Vector3 player = EnemyContext.PlayerPos;
            if (beam != null)
            {
                Vector3 bp = beam.transform.position;
                bp.x = carriageX;
                beam.transform.position = bp;
                beam.SetUrgency(1f);
            }
            PlayerController controller = EnemyContext.Controller;
            bool anchored = controller != null && controller.IsCrouching;
            if (!anchored && player.y < 2.1f)
            {
                // Drag toward under the carriage; crouching anchors you.
                float dirTo = Mathf.Sign(carriageX - player.x);
                if (Mathf.Abs(carriageX - player.x) > 0.35f)
                    EnemyKnockback.Apply(EnemyContext.Player.gameObject,
                                         dirTo * 2.6f, 0f);
            }
            // Steal if the player is dragged under the magnet carrying.
            PlayerInteractor interactor = EnemyContext.Interactor;
            if (!stoleBox && interactor != null && interactor.IsCarrying
                && Mathf.Abs(player.x - carriageX) < 0.75f && !anchored)
            {
                BoxType stolen;
                if (interactor.TryStealCarried(out stolen))
                {
                    stoleBox = true;
                    stolenType = stolen;
                    EnemyAnim.Label(player + Vector3.up * 2.7f, "STOLEN!",
                        new Color(0.85f, 0.55f, 1f), 1.05f);
                    EnemyAudio.Play(SfxId.CatchPop, player + Vector3.up * 1.8f,
                                    0.9f, 0.6f);
                }
            }
            if (stateTimer > 0f) return;
            if (beam != null) Destroy(beam.gameObject);
            beam = null;
            if (stoleBox)
            {
                magnetDropColumn = EnemyBoxDropper.RandomOpenColumn(
                    EnemyBoxDropper.PlayerColumn());
                GridManager grid = GridManager.Instance;
                if (grid != null && magnetDropColumn >= 0)
                {
                    int row = Mathf.Min(grid.GetColumnHeight(magnetDropColumn),
                                        grid.maxRows - 1);
                    disc = BlockFallEffects.CreateWarningShadow(new Vector3(
                        grid.GetColumnX(magnetDropColumn),
                        grid.GetStackY(row), -0.2f));
                }
                state = State.MagnetDrop;
                stateTimer = 0.7f;
            }
            else EnterIdle(1.4f);
        }

        void TickMagnetDrop(float dt)
        {
            if (disc != null) disc.SetProgress(1f - stateTimer / 0.7f);
            if (stateTimer > 0f) return;
            if (disc != null) Destroy(disc.gameObject);
            disc = null;
            if (magnetDropColumn >= 0)
                EnemyBoxDropper.DropBox(stolenType, magnetDropColumn, 8.2f);
            EnterIdle(1.4f);
        }

        // ----- expose / damage / death -----

        void TickExpose(float dt)
        {
            // Core descends (Animate lerps it); carriage centres so the
            // window is reachable from anywhere in the zone.
            carriageX = Mathf.MoveTowards(carriageX,
                Mathf.Clamp(EnemyContext.PlayerPos.x * 0.4f, -2.2f, 2.2f),
                1.8f * dt);
            if (stateTimer > 0f) return;
            EnterIdle(1.1f);
        }

        void CheckCoreHit()
        {
            if (state == State.Intro || state == State.Dying
                || state == State.Done) return;
            BoxType type;
            Vector3 corePos = parts.Core.position;
            if (!LaunchedBoxTracker.TryConsumeHit(corePos, 1.05f, out type))
                return;

            if (!CoreExposed)
            {
                // Armoured clang: teaches the exposure window.
                flash.Flash(new Color(0.7f, 0.75f, 0.85f), 0.18f);
                EnemyAudio.Play(SfxId.HeadbuttBonk, corePos, 0.9f, 1.5f);
                BlockFallEffects.HeadbuttBurst(corePos);
                EnemyAnim.Label(corePos + Vector3.up * 0.9f, "ARMOURED!",
                    new Color(0.8f, 0.85f, 0.95f), 0.95f);
                return;
            }

            int damage = type == BoxType.HeavyIron ? 2 : 1;
            Health = Mathf.Max(0, Health - damage);
            SetHealthBar((float)Health / Mathf.Max(1, maxHealth));
            flash.Flash(Color.white, 0.3f);
            BlockFallEffects.HeadbuttBurst(corePos);
            BlockFallEffects.HurtBurst(corePos);
            EnemyAudio.Play(SfxId.HeadbuttBonk, corePos, 1f, 0.55f);
            EnemyAudio.Play(SfxId.CompanionSad, corePos, 0.8f, 0.65f);
            CameraShake.AddTrauma(0.35f);
            HitStop.Freeze(0.05f, 0.06f);
            int pts = ComboTracker.Ensure().RegisterAndApply(25 * damage, corePos);
            GameManager.Ensure().AddScore(pts, corePos);
            EnemyAnim.Label(corePos + Vector3.up * 1.0f,
                "CORE HIT! +" + pts, new Color(1f, 0.85f, 0.3f), 1.1f);

            if (Health <= 0) Die();
            else UpdatePhase();
        }

        void Die()
        {
            state = State.Dying;
            stateTimer = 2.4f;
            burstTimer = 0f;
            ClearTelegraphs();
            parts.SweepPanel.gameObject.SetActive(false);
            if (parts.EyeX != null) parts.EyeX.gameObject.SetActive(true);
            HitStop.SlowMo(0.9f, 0.35f);
            CameraShake.AddTrauma(0.7f);
            CameraDirector.BossMoment(parts.Core, defeat: true);
            EnemyAudio.Play(SfxId.BlockBreak, parts.Core.position, 1f, 0.5f);
            EnemyAudio.Play(SfxId.StageUp, Vector3.zero, 1f, 0.9f);
            ShowBanner("SECTOR CLEAR!", 2.6f);

            if (!rewardsPaid)
            {
                rewardsPaid = true;
                GameManager gm = GameManager.Ensure();
                gm.AddScore(scoreReward, parts.Core.position);
                gm.AddGears(gearReward);
                EnemyAnim.Label(parts.Core.position + Vector3.up * 1.4f,
                    "+" + scoreReward + "  +" + gearReward + " GEARS",
                    new Color(1f, 0.85f, 0.3f), 1.25f);
            }
            if (OnBossDefeated != null) OnBossDefeated();
        }

        void TickDying(float dt)
        {
            burstTimer -= dt;
            if (burstTimer <= 0f)
            {
                burstTimer = 0.22f;
                Vector3 at = new Vector3(
                    carriageX + UnityEngine.Random.Range(-1.4f, 1.4f),
                    UnityEngine.Random.Range(4.5f, 7.6f), -0.3f);
                BlockFallEffects.HurtBurst(at);
                BlockFallEffects.DeliverSparkle(at);
                EnemyAudio.Play(SfxId.BoxLandMedium, at, 0.6f,
                                UnityEngine.Random.Range(0.5f, 0.9f));
            }
            // Gantry sags and tilts as it comes down.
            float t = 1f - Mathf.Clamp01(stateTimer / 2.4f);
            transform.position = new Vector3(0f, -1.8f * t * t, 0f);
            transform.rotation = Quaternion.Euler(0f, 0f, 4.5f * t);
            if (stateTimer > 0f) return;

            state = State.Done;
            finished = true;
            RestoreSpawner();
            EnemyDirector.BossModeActive = false;
            if (uiRoot != null) uiRoot.SetActive(false);
            Destroy(gameObject);
        }

        // ---------- animation ----------

        void Animate(float dt)
        {
            // Carriage + core height + cage.
            parts.Carriage.localPosition = new Vector3(carriageX, CarriageY, 0f);
            float wantCoreY = state == State.Expose ? CoreExposedY : CoreClosedY;
            coreLocalY = Mathf.MoveTowards(coreLocalY, wantCoreY, 3.4f * dt);
            parts.CoreGroup.localPosition = new Vector3(0f, coreLocalY, 0f);
            float wantCage = state == State.Expose ? 1f : 0f;
            cageOpen = Mathf.MoveTowards(cageOpen, wantCage, 2.6f * dt);
            parts.CageBarL.localRotation = Quaternion.Euler(0f, 0f, cageOpen * 58f);
            parts.CageBarR.localRotation = Quaternion.Euler(0f, 0f, -cageOpen * 58f);

            // Cables stretch carriage -> core mount.
            float cableLen = Mathf.Max(0.15f, -0.55f - (coreLocalY + 0.75f));
            PositionCable(parts.CableL, -0.45f, cableLen);
            PositionCable(parts.CableR, 0.45f, cableLen);

            // Core pulse, brighter/faster while exposed.
            float pulse = state == State.Expose
                ? 1f + Mathf.Sin(Time.time * 10f) * 0.10f
                : 1f + Mathf.Sin(Time.time * 3f) * 0.04f;
            parts.Core.localScale = new Vector3(0.95f, 0.95f, 0.70f) * pulse;

            // Sweep panel follows its state; cable up to the gantry.
            if (parts.SweepPanel.gameObject.activeSelf)
            {
                float panelY = state == State.SweepTelegraph
                    ? Mathf.Lerp(5.5f, 0f,
                        1f - Mathf.Clamp01(stateTimer * PhaseSpeed / 0.9f))
                    : 0f;
                parts.SweepPanel.localPosition = new Vector3(sweepX, panelY, 0.15f);
            }

            EnemyAnim.TrackPupil(parts.Pupil, pupilRest,
                new Vector3(carriageX, CarriageY, 0f),
                EnemyContext.PlayerPos, 0.09f, dt);

            float urgency = state == State.Expose ? 0.4f
                          : state == State.Dying ? 1f : 0.65f;
            EnemyAnim.BlinkBeacon(parts.BeaconL, 3.2f, urgency, mpb);
            EnemyAnim.BlinkBeacon(parts.BeaconR, 3.2f, urgency, mpb);
        }

        void PositionCable(Transform cable, float x, float length)
        {
            cable.localPosition = new Vector3(x, -0.55f - length * 0.5f, 0f);
            cable.localScale = new Vector3(0.07f, length, 0.07f);
        }

        // ---------- telegraph cleanup ----------

        void ClearVolleyDiscs()
        {
            for (int i = 0; i < volleyDiscs.Count; i++)
                if (volleyDiscs[i] != null) Destroy(volleyDiscs[i].gameObject);
            volleyDiscs.Clear();
        }

        void ClearTelegraphs()
        {
            ClearVolleyDiscs();
            if (lane != null) Destroy(lane.gameObject);
            lane = null;
            if (beam != null) Destroy(beam.gameObject);
            beam = null;
            if (disc != null) Destroy(disc.gameObject);
            disc = null;
        }

        // ---------- UI ----------

        void BuildUI()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_BossCanvas", 18);
            uiRoot = canvas.gameObject;
            Vector2 topCentre = new Vector2(0.5f, 1f);

            BlockFallUI.Label(canvas.transform, "BossName",
                "CONSTRUCT CONDUCTOR", 34, new Color(1f, 0.55f, 0.45f),
                topCentre, new Vector2(0f, -42f), new Vector2(900f, 48f));
            phaseLabel = BlockFallUI.Label(canvas.transform, "BossPhase",
                "PHASE 1", 24, BlockFallUI.Dim,
                topCentre, new Vector2(0f, -78f), new Vector2(300f, 34f));

            Image bg = BlockFallUI.PanelImage(canvas.transform, "BossBarBg",
                new Color(0.10f, 0.11f, 0.15f, 0.92f),
                topCentre, new Vector2(0f, -112f), new Vector2(920f, 30f));
            Image fill = BlockFallUI.PanelImage(bg.transform, "BossBarFill",
                new Color(0.90f, 0.22f, 0.16f, 0.98f),
                new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 0f));
            healthFill = fill.rectTransform;
            healthFill.anchorMin = Vector2.zero;
            healthFill.anchorMax = Vector2.one;
            healthFill.offsetMin = new Vector2(5f, 5f);
            healthFill.offsetMax = new Vector2(-5f, -5f);
            fill.raycastTarget = false;
            bg.raycastTarget = false;

            bannerLabel = BlockFallUI.Label(canvas.transform, "BossBanner",
                "", 68, new Color(1f, 0.85f, 0.35f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 190f),
                new Vector2(1400f, 110f));
            bannerLabel.raycastTarget = false;
        }

        void SetHealthBar(float frac)
        {
            if (healthFill == null) return;
            frac = Mathf.Clamp01(frac);
            healthFill.anchorMax = new Vector2(frac, 1f);
            healthFill.offsetMin = new Vector2(5f, 5f);
            healthFill.offsetMax = new Vector2(-5f, -5f);
        }

        void ShowBanner(string text, float seconds)
        {
            if (bannerLabel == null) return;
            bannerLabel.text = text;
            bannerDuration = seconds;
            bannerTimer = seconds;
        }

        void UpdateBanner(float unscaledDt)
        {
            if (bannerLabel == null || bannerTimer <= 0f) return;
            bannerTimer -= unscaledDt;
            float t = Mathf.Clamp01(bannerTimer / Mathf.Max(0.01f, bannerDuration));
            Color c = bannerLabel.color;
            c.a = Mathf.Min(1f, t * 3f);
            bannerLabel.color = c;
            float pop = 1f + (t > 0.92f ? (t - 0.92f) * 1.2f : 0f);
            bannerLabel.rectTransform.localScale = Vector3.one * pop;
            if (bannerTimer <= 0f) bannerLabel.text = "";
        }
    }
}
