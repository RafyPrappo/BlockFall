using System;
using UnityEngine;
using BlockFall.Audio;
using BlockFall.Input;
using BlockFall.Boxes;
using BlockFall.Effects;
using BlockFall.Gameplay;

namespace BlockFall.Feel
{
    /// <summary>Snapshot of a finished (or in-progress) run for the HUD.</summary>
    public struct RunStats
    {
        public float TimeSeconds;
        public int Score;
        public int Gears;
        public int Stage;
        public int Deliveries;
        public int Catches;
        public int Headbutts;
        public int NearMisses;
        public int BestCombo;

        public string Format()
        {
            int total = Mathf.FloorToInt(TimeSeconds);
            string time = (total / 60) + ":" + (total % 60).ToString("00");
            return "Score  " + Score + "      Gears  " + Gears
                 + "\nStage reached  " + Stage + "      Survived  " + time
                 + "\nDeliveries  " + Deliveries
                 + "      Best combo  " + BestCombo
                 + "\nCatches  " + Catches + "      Headbutts  " + Headbutts
                 + "      Near misses  " + NearMisses;
        }
    }

    /// <summary>
    /// Coordinates the cross-cutting feel moments that don't belong to a
    /// single gameplay class:
    ///  - Stage-up: fanfare + slow-mo (0.9s @0.35) + banner. The banner
    ///    is an event (StageUpBanner) plus the floating text that
    ///    already existed, so a future HUD banner can subscribe without
    ///    touching GameManager.
    ///  - Box landed: thud by weight class, heavy shake/rumble, and
    ///    near-miss detection — a box that lands in the column adjacent
    ///    to the Sorter, close to their body and after a real fall,
    ///    pays +2, builds combo and whooshes (1.5s global cooldown so
    ///    a collapsing stack can't farm it).
    ///  - Game over: captures RunStats (LastStats + GameOverStatsReady)
    ///    for the HUD panel.
    /// Singleton; Ensure() auto-creates so wiring works without setup.
    /// </summary>
    public class FeelDirector : MonoBehaviour
    {
        public static FeelDirector Instance { get; private set; }

        [Header("Stage-up")]
        public float stageSlowMoSeconds = 0.9f;
        public float stageSlowMoScale = 0.35f;
        public float stageTrauma = 0.20f;

        [Header("Near miss")]
        public int nearMissBonus = 2;
        public float nearMissCooldown = 1.5f;
        [Tooltip("Max horizontal distance player<->box centre to count.")]
        public float nearMissMaxDistance = 1.55f;
        [Tooltip("Box must land within this height above the player.")]
        public float nearMissMaxHeightAbove = 2.4f;
        [Tooltip("Minimum fall distance; collapse drops of one row don't count.")]
        public float nearMissMinFall = 1.8f;

        public event Action<int> StageUpBanner;          // new stage
        public event Action<RunStats> GameOverStatsReady;
        public event Action<Vector3> NearMiss;           // box position

        public RunStats LastStats { get; private set; }
        public bool HasStats { get; private set; }

        Transform player;
        float nearMissReadyAt; // scaled time

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static FeelDirector Ensure()
        {
            if (Instance != null) return Instance;
            FeelDirector found = FindAnyObjectByType<FeelDirector>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_FeelDirector");
            return go.AddComponent<FeelDirector>();
        }

        Transform Player
        {
            get
            {
                if (player == null)
                {
                    GameObject p = GameObject.FindGameObjectWithTag("Player");
                    if (p != null) player = p.transform;
                }
                return player;
            }
        }

        // ---------- stage-up ----------

        public void OnStageUp(int stage, Vector3 at)
        {
            AudioManager.Sfx(SfxId.StageUp, 1f, 1f);
            HitStop.SlowMo(stageSlowMoSeconds, stageSlowMoScale);
            CameraShake.AddTrauma(stageTrauma);
            PlayerInputReader.RumbleNow(0.25f, 0.45f, 0.25f);
            ComboTracker.Ensure().RefreshWindow();
            BlockFallEffects.FloatingText(at + Vector3.up * 1.2f,
                "STAGE " + stage + "!", new Color(1f, 0.85f, 0.25f), 1.5f);
            if (StageUpBanner != null) StageUpBanner(stage);
        }

        // ---------- box landed / near miss ----------

        /// <summary>
        /// Called by Block when a fall ends in a landing (not pushes).
        /// fallDistance distinguishes a real drop from a one-row
        /// collapse settle, which thuds quietly and never near-misses.
        /// </summary>
        public void OnBoxLanded(Block block, float fallDistance)
        {
            if (block == null) return;
            Vector3 pos = block.transform.position;
            float drop01 = Mathf.Clamp01(fallDistance / 6f);

            SfxId thud;
            float thudVolume;
            switch (block.boxType)
            {
                case BoxType.HeavyIron:
                case BoxType.Radiation:
                    thud = SfxId.BoxLandHeavy;
                    thudVolume = 0.55f + 0.45f * drop01;
                    if (fallDistance > 1.2f)
                    {
                        CameraShake.AddTrauma(0.16f * drop01 + 0.05f);
                        // Bullet cam only on a real heavy slam, not settles.
                        if (fallDistance > 3.2f)
                            CameraDirector.HeavyDrop(pos);
                        if (Player != null
                            && Mathf.Abs(Player.position.x - pos.x) < 3f)
                            PlayerInputReader.RumbleNow(0.45f, 0.20f, 0.18f);
                    }
                    break;
                case BoxType.Light:
                case BoxType.Useful:
                    thud = SfxId.BoxLandLight;
                    thudVolume = 0.40f + 0.40f * drop01;
                    break;
                default:
                    thud = SfxId.BoxLandMedium;
                    thudVolume = 0.45f + 0.45f * drop01;
                    break;
            }
            AudioManager.SfxAt(thud, pos, thudVolume);

            TryNearMiss(block, fallDistance);
        }

        void TryNearMiss(Block block, float fallDistance)
        {
            if (fallDistance < nearMissMinFall) return;
            if (Time.time < nearMissReadyAt) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsGameOver || gm.IsPaused) return;
            Transform p = Player;
            if (p == null || GridManager.Instance == null) return;

            int playerColumn = GridManager.Instance.NearestColumn(p.position.x);
            if (Mathf.Abs(block.column - playerColumn) != 1) return; // adjacent only

            Vector3 pos = block.transform.position;
            if (Mathf.Abs(p.position.x - pos.x) > nearMissMaxDistance) return;
            float heightAbove = pos.y - p.position.y;
            if (heightAbove < -0.6f || heightAbove > nearMissMaxHeightAbove) return;

            nearMissReadyAt = Time.time + nearMissCooldown;
            ComboTracker combo = ComboTracker.Ensure();
            combo.CountNearMiss();
            int pts = combo.RegisterAndApply(nearMissBonus, p.position + Vector3.up * 1.2f);
            gm.AddScore(pts, p.position);
            AudioManager.SfxAt(SfxId.NearMiss, pos, 0.9f);
            BlockFallEffects.FloatingText(p.position + Vector3.up * 1.7f,
                "CLOSE! +" + pts, new Color(0.55f, 0.95f, 1f), 1.05f);
            if (NearMiss != null) NearMiss(pos);
        }

        // ---------- game over / stats ----------

        public RunStats CaptureStats()
        {
            GameManager gm = GameManager.Instance;
            ComboTracker combo = ComboTracker.Instance;
            RunStats stats = new RunStats
            {
                TimeSeconds = gm != null ? gm.Elapsed : 0f,
                Score = gm != null ? gm.Score : 0,
                Gears = gm != null ? gm.Gears : 0,
                Stage = gm != null ? gm.Stage : 1,
                Deliveries = combo != null ? combo.Deliveries : 0,
                Catches = combo != null ? combo.Catches : 0,
                Headbutts = combo != null ? combo.Headbutts : 0,
                NearMisses = combo != null ? combo.NearMisses : 0,
                BestCombo = combo != null ? combo.BestCombo : 0,
            };
            LastStats = stats;
            HasStats = true;
            return stats;
        }

        public void OnGameOver()
        {
            RunStats stats = CaptureStats();
            HitStop.Cancel();
            AudioManager audio = AudioManager.Ensure();
            audio.Play(SfxId.GameOver, 1f, 1f, 0f);
            audio.DuckMusic(2.5f, 0.25f);
            CameraShake.AddTrauma(0.70f);
            PlayerInputReader.RumbleNow(0.85f, 0.65f, 0.55f);
            if (GameOverStatsReady != null) GameOverStatsReady(stats);
        }
    }
}
