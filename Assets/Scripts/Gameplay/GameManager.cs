using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Score / Gears / stage meter / difficulty ramp / pause / game over.
/// Created by the editor setup (BF_GameManager) or auto-created by
/// BlockSpawner so gameplay works even if setup was never run.
/// HUD polls this; panels live in GameHUD.
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Difficulty ramp")]
    public float startSpawnInterval = 2.0f;
    public float minSpawnInterval = 0.85f;
    public float rampSeconds = 180f;          // time to reach full speed
    public float hazardWeightStart = 0.25f;   // chance a spawn is a hazard
    public float hazardWeightEnd = 0.45f;

    [Header("Stage")]
    public int scorePerStage = 100;

    public int Score { get; private set; }
    public int Gears { get; private set; }
    public float Elapsed { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsGameOver { get; private set; }

    public int Stage { get { return 1 + Score / Mathf.Max(1, scorePerStage); } }
    public float StageProgress
    {
        get { return (Score % Mathf.Max(1, scorePerStage)) / (float)Mathf.Max(1, scorePerStage); }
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
        BlockFallSettings.ApplyAudio();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (IsPaused) Time.timeScale = 1f;
    }

    void Update()
    {
        if (!IsPaused && !IsGameOver) Elapsed += Time.deltaTime;

        bool pausePressed = Input.GetKeyDown(KeyCode.Escape)
            || Input.GetKeyDown(KeyCode.P)
            || Input.GetKeyDown(KeyCode.JoystickButton7); // Start (Xbox layout)
        if (pausePressed && !IsGameOver) TogglePause();
    }

    public void AddScore(int amount, Vector3? at = null)
    {
        if (IsGameOver) return;
        int before = Stage;
        Score += amount;
        if (Stage > before)
            BlockFallEffects.FloatingText(
                (at.HasValue ? at.Value : Vector3.zero) + Vector3.up * 1.2f,
                "STAGE " + Stage + "!", new Color(1f, 0.85f, 0.25f), 1.4f);
    }

    public void AddGears(int amount) { if (!IsGameOver) Gears += amount; }

    public void TogglePause() { SetPaused(!IsPaused); }

    public void SetPaused(bool paused)
    {
        if (IsGameOver) paused = false;
        IsPaused = paused;
        Time.timeScale = paused ? 0f : 1f;
        GameHUD hud = FindFirstObjectByType<GameHUD>();
        if (hud != null) hud.RefreshPanels();
    }

    public void GameOver()
    {
        if (IsGameOver) return;
        IsGameOver = true;
        IsPaused = false;
        Time.timeScale = 0f;
        GameHUD hud = FindFirstObjectByType<GameHUD>();
        if (hud != null) hud.RefreshPanels();
        else { Time.timeScale = 1f; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
    }

    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    public void GoToMenu()
    {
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
