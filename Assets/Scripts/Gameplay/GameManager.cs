using BlockFall.Audio;
using BlockFall.Config;
using BlockFall.Equipment;
using BlockFall.Feel;
using BlockFall.Input;
using BlockFall.Sectors;
using BlockFall.UI;
using BlockFall.Upgrades;
using UnityEngine.SceneManagement;
using UnityEngine;

namespace BlockFall.Gameplay
{

    /// <summary>
    /// Score / Gears / stage meter / difficulty ramp / pause / game over.
    /// Created by the editor setup (BF_GameManager) or auto-created by
    /// BlockSpawner so gameplay works even if setup was never run.
    /// HUD polls this; panels live in GameHUD.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Config (optional)")]
        [Tooltip("If assigned, tuning below is read from this asset in Awake. " +
                 "If empty, the Inspector/default values are used unchanged.")]
        public GameConfig config;

        [Header("Difficulty ramp")]
        public float startSpawnInterval = 2.4f;
        public float minSpawnInterval = 1.25f;
        public float rampSeconds = 240f;          // time to reach full speed
        public float hazardWeightStart = 0.22f;   // chance a spawn is a hazard
        public float hazardWeightEnd = 0.38f;

        [Header("Stage")]
        // 350 (was 100): stage-ups — and the run-upgrade choice each
        // one grants — come ~3.5x slower, so a stage is earned.
        public int scorePerStage = 350;

        public int Score { get; private set; }
        public int Gears { get; private set; }
        public float Elapsed { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsGameOver { get; private set; }

        public int Stage { get { return StageForScore(Score, scorePerStage); } }
        public float StageProgress
        {
            get { return StageProgressForScore(Score, scorePerStage); }
        }

        /// <summary>Pure stage math (EditMode-testable, no scene).</summary>
        public static int StageForScore(int score, int scorePerStage)
        {
            return 1 + score / Mathf.Max(1, scorePerStage);
        }

        /// <summary>Pure stage-progress math, 0..1 (EditMode-testable).</summary>
        public static float StageProgressForScore(int score, int scorePerStage)
        {
            int per = Mathf.Max(1, scorePerStage);
            return (score % per) / (float)per;
        }
        public float Difficulty01 { get { return Mathf.Clamp01(Elapsed / Mathf.Max(1f, rampSeconds)); } }
        public float CurrentSpawnInterval
        {
            get { return Mathf.Lerp(startSpawnInterval, minSpawnInterval, Difficulty01); }
        }
        public float HazardWeight
        {
            get { return Mathf.Lerp(hazardWeightStart, hazardWeightEnd, Difficulty01); }
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (config != null) config.ApplyTo(this);
            BlockFallSettings.ApplyAudio();
            // Feel/audio/input singletons: scene objects from editor setup
            // are found, otherwise auto-created so a run works without it.
            AudioManager.Ensure();
            CameraShake.Ensure();
            CameraDirector.Ensure();
            HitStop.Ensure();
            ComboTracker.Ensure();
            FeelDirector.Ensure();
            PlayerInputReader.Ensure();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (IsPaused) Time.timeScale = 1f;
        }

        void Update()
        {
            if (!IsPaused && !IsGameOver) Elapsed += Time.deltaTime;

            // Pause comes through the Input System reader (Esc/P/Start);
            // it also auto-pauses if the active gamepad disconnects.
            // Suppressed while a modal owns Esc/the freeze: either shop
            // (Esc closes it / it paused us itself) or the sector
            // complete screen (it holds timeScale at 0 directly).
            bool modalOpen = EquipmentShopUI.IsOpen
                || UpgradeShopUI.IsOpen
                || (SectorRuntime.Instance != null
                    && SectorRuntime.Instance.IsCompleteShowing);
            PlayerInputReader reader = PlayerInputReader.Instance;
            if (reader != null && reader.PausePressed && !IsGameOver
                && !modalOpen) TogglePause();
        }

        public void AddScore(int amount, Vector3? at = null)
        {
            if (IsGameOver) return;
            int before = Stage;
            Score = Mathf.Max(0, Score + amount); GameEvents.RaiseScore(Score); // penalties never go negative
            if (Stage > before)
                FeelDirector.Ensure().OnStageUp(Stage,
                    at.HasValue ? at.Value : Vector3.zero);
        }

        public void AddGears(int amount) { if (!IsGameOver) { Gears += amount; GameEvents.RaiseGears(Gears); } }

        public void TogglePause() { SetPaused(!IsPaused); }

        public void SetPaused(bool paused)
        {
            if (IsGameOver) paused = false;
            if (paused != IsPaused) AudioManager.UiClick(); // throttled vs button click
            IsPaused = paused;
            // HitStop re-applies any active dip next frame after unpause;
            // while paused it leaves this 0 alone.
            Time.timeScale = paused ? 0f : 1f;
            GameHUD hud = FindAnyObjectByType<GameHUD>();
            if (hud != null) hud.RefreshPanels();
        }

        public void GameOver()
        {
            if (IsGameOver) return;
            IsGameOver = true;
            IsPaused = false;
            Time.timeScale = 0f;
            FeelDirector.Ensure().OnGameOver(); // sting, shake, stats snapshot
            GameHUD hud = FindAnyObjectByType<GameHUD>();
            if (hud != null) hud.RefreshPanels();
            else { Time.timeScale = 1f; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
        }

        public void Restart()
        {
            HitStop.Cancel();
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        public void GoToMenu()
        {
            HitStop.Cancel();
            Time.timeScale = 1f;
            SceneManager.LoadScene("MainMenu");
        }

        /// <summary>Auto-create so score/difficulty work without editor setup.</summary>
        public static GameManager Ensure()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("BF_GameManager");
            return go.AddComponent<GameManager>();
        }
    }
}
