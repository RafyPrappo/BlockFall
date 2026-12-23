using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Redesigned in-game HUD, built at runtime:
/// HP boxes + heart top-left, Score/Gears top-right, stage meter
/// top-centre, pause button top-right corner, carried-box indicator
/// bottom-centre, pause panel and game-over panel (controller-focusable,
/// initial selection set when shown). Polls GameManager/PlayerHealth.
/// Attach to BF_HUD in GameScene (editor setup does this).
/// </summary>
public class GameHUD : MonoBehaviour
{
    Image[] hpBoxes;
    Text scoreText, gearsText, stageText, carriedText;
    Image stageFill;
    GameObject pausePanel, gameOverPanel;
    Text gameOverStats;
    Button resumeButton, restartButton;
    PlayerHealth health;
    PlayerInteractor interactor;

    void Awake() { Build(); }

    void Start()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            health = player.GetComponent<PlayerHealth>();
            interactor = player.GetComponent<PlayerInteractor>();
        }
        RefreshPanels();
    }

    void Update()
    {
        GameManager gm = GameManager.Instance;
        if (scoreText != null) scoreText.text = gm != null ? gm.Score.ToString() : "0";
        if (gearsText != null) gearsText.text = gm != null ? gm.Gears.ToString() : "0";
        if (stageText != null) stageText.text = "STAGE " + (gm != null ? gm.Stage : 1);
        if (stageFill != null && gm != null)
        {
            RectTransform rt = stageFill.rectTransform;
            rt.anchorMax = new Vector2(Mathf.Clamp01(gm.StageProgress), 1f);
        }
        if (hpBoxes != null && health != null)
        {
            for (int i = 0; i < hpBoxes.Length; i++)
                hpBoxes[i].color = i < health.currentHP
                    ? new Color(0.35f, 0.95f, 0.45f)
                    : new Color(0.20f, 0.22f, 0.26f, 0.7f);
        }
        if (carriedText != null)
        {
            if (interactor != null && interactor.IsCarrying)
            {
                BoxTypeData d = BoxTypes.Get(interactor.CarriedType.Value);
                carriedText.text = "CARRYING: " + d.displayName.ToUpper()
                    + (d.isHazard ? "  →  BOLTS (right) for Gears"
                                  : "  →  RUSTY (left) for Score");
                carriedText.gameObject.SetActive(true);
            }
            else carriedText.gameObject.SetActive(false);
        }
    }

    public void RefreshPanels()
    {
        GameManager gm = GameManager.Instance;
        bool paused = gm != null && gm.IsPaused;
        bool over = gm != null && gm.IsGameOver;
        if (pausePanel != null) pausePanel.SetActive(paused && !over);
        if (gameOverPanel != null) gameOverPanel.SetActive(over);
        if (over && gameOverStats != null && gm != null)
            gameOverStats.text = "Score  " + gm.Score + "      Gears  " + gm.Gears
                + "\nStage reached  " + gm.Stage
                + "      Survived  " + Mathf.FloorToInt(gm.Elapsed) + "s";
        if (over) BlockFallUI.SelectFirst(restartButton);
        else if (paused) BlockFallUI.SelectFirst(resumeButton);
    }

    void Build()
    {
        Canvas canvas = BlockFallUI.MakeCanvas("BF_HUDCanvas", 15);
        Transform root = canvas.transform;
        Vector2 tl = new Vector2(0f, 1f), tr = new Vector2(1f, 1f),
                tc = new Vector2(0.5f, 1f), centre = new Vector2(0.5f, 0.5f);

        // --- HP top-left ---
        BlockFallUI.PanelImage(root, "HpCard", BlockFallUI.Ink, tl,
            new Vector2(215f, -58f), new Vector2(390f, 84f));
        BlockFallUI.Label(root, "HeartIcon", "♥", 52, new Color(1f, 0.35f, 0.40f),
            tl, new Vector2(58f, -56f), new Vector2(70f, 70f));
        hpBoxes = new Image[10];
        for (int i = 0; i < 10; i++)
        {
            Image box = BlockFallUI.PanelImage(root, "HpBox" + i,
                new Color(0.35f, 0.95f, 0.45f), tl,
                new Vector2(112f + i * 31f, -58f), new Vector2(24f, 44f));
            box.raycastTarget = false;
            hpBoxes[i] = box;
        }

        // --- Stage meter top-centre ---
        BlockFallUI.PanelImage(root, "StageCard", BlockFallUI.Ink, tc,
            new Vector2(0f, -58f), new Vector2(520f, 84f));
        stageText = BlockFallUI.Label(root, "StageText", "STAGE 1", 34,
            BlockFallUI.Cream, tc, new Vector2(0f, -38f), new Vector2(400f, 44f));
        Image barBg = BlockFallUI.PanelImage(root, "StageBarBg",
            new Color(0.25f, 0.30f, 0.38f), tc, new Vector2(0f, -78f),
            new Vector2(440f, 20f));
        barBg.raycastTarget = false;
        RectTransform fillRt = BlockFallUI.Rect(barBg.transform, "StageFill",
            Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
        fillRt.offsetMin = new Vector2(3f, 3f);
        fillRt.offsetMax = new Vector2(-3f, -3f);
        stageFill = fillRt.gameObject.AddComponent<Image>();
        stageFill.sprite = BlockFallUI.Rounded;
        stageFill.type = Image.Type.Sliced;
        stageFill.color = BlockFallUI.Accent;
        stageFill.raycastTarget = false;

        // --- Score / Gears top-right ---
        BlockFallUI.PanelImage(root, "ScoreCard", BlockFallUI.Ink, tr,
            new Vector2(-330f, -58f), new Vector2(560f, 84f));
        BlockFallUI.Label(root, "ScoreIcon", "★", 44, new Color(1f, 0.85f, 0.25f),
            tr, new Vector2(-555f, -56f), new Vector2(60f, 60f));
        scoreText = BlockFallUI.Label(root, "ScoreText", "0", 44, BlockFallUI.Cream,
            tr, new Vector2(-440f, -56f), new Vector2(170f, 60f), TextAnchor.MiddleLeft);
        BlockFallUI.Label(root, "GearIcon", "⚙", 44, BlockFallUI.AccentBlue,
            tr, new Vector2(-300f, -56f), new Vector2(60f, 60f));
        gearsText = BlockFallUI.Label(root, "GearsText", "0", 44, BlockFallUI.Cream,
            tr, new Vector2(-185f, -56f), new Vector2(170f, 60f), TextAnchor.MiddleLeft);

        // Pause button, top-right corner.
        BlockFallUI.ChunkyButton(root, "PauseButton", "❚❚", tr,
            new Vector2(-52f, -58f), new Vector2(72f, 72f),
            new Color(0.22f, 0.28f, 0.38f),
            () => { if (GameManager.Instance != null) GameManager.Instance.TogglePause(); },
            30);

        // Carried indicator bottom-centre.
        carriedText = BlockFallUI.Label(root, "CarriedText", "", 34,
            BlockFallUI.Cream, new Vector2(0.5f, 0f), new Vector2(0f, 64f),
            new Vector2(1200f, 56f));
        carriedText.gameObject.SetActive(false);

        pausePanel = BuildPanel(root, "BF_PausePanel", "PAUSED", centre, out resumeButton);
        gameOverPanel = BuildGameOver(root, centre);
        pausePanel.SetActive(false);
        gameOverPanel.SetActive(false);
    }

    GameObject BuildPanel(Transform root, string name, string title,
        Vector2 centre, out Button firstButton)
    {
        GameObject panel = new GameObject(name);
        panel.transform.SetParent(root, false);
        RectTransform rt = panel.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        Image dim = BlockFallUI.PanelImage(panel.transform, "Dim",
            new Color(0.04f, 0.06f, 0.09f, 0.72f), centre, Vector2.zero,
            new Vector2(1920f, 1080f));
        dim.raycastTarget = true;
        BlockFallUI.PanelImage(panel.transform, "Card", BlockFallUI.Panel,
            centre, Vector2.zero, new Vector2(640f, 560f));
        BlockFallUI.Label(panel.transform, "Title", title, 60, BlockFallUI.Cream,
            centre, new Vector2(0f, 195f), new Vector2(560f, 90f));
        firstButton = BlockFallUI.ChunkyButton(panel.transform, "ResumeButton",
            "RESUME", centre, new Vector2(0f, 70f), new Vector2(420f, 84f),
            BlockFallUI.Accent,
            () => { if (GameManager.Instance != null) GameManager.Instance.SetPaused(false); }, 40);
        BlockFallUI.ChunkyButton(panel.transform, "RestartButton", "RESTART",
            centre, new Vector2(0f, -40f), new Vector2(420f, 84f),
            new Color(0.22f, 0.28f, 0.38f),
            () => { if (GameManager.Instance != null) GameManager.Instance.Restart(); }, 40);
        BlockFallUI.ChunkyButton(panel.transform, "MenuButton", "MAIN MENU",
            centre, new Vector2(0f, -150f), new Vector2(420f, 84f),
            new Color(0.22f, 0.28f, 0.38f),
            () => { if (GameManager.Instance != null) GameManager.Instance.GoToMenu(); }, 40);
        return panel;
    }

    GameObject BuildGameOver(Transform root, Vector2 centre)
    {
        GameObject panel = new GameObject("BF_GameOverPanel");
        panel.transform.SetParent(root, false);
        RectTransform rt = panel.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        BlockFallUI.PanelImage(panel.transform, "Dim",
            new Color(0.10f, 0.04f, 0.05f, 0.78f), centre, Vector2.zero,
            new Vector2(1920f, 1080f));
        BlockFallUI.PanelImage(panel.transform, "Card", BlockFallUI.Panel,
            centre, Vector2.zero, new Vector2(760f, 620f));
        BlockFallUI.Label(panel.transform, "Title", "SHIFT OVER", 68,
            new Color(1f, 0.45f, 0.40f), centre, new Vector2(0f, 225f),
            new Vector2(680f, 100f));
        BlockFallUI.Label(panel.transform, "Sub", "The Optimizer wins this round.",
            32, BlockFallUI.Dim, centre, new Vector2(0f, 150f),
            new Vector2(680f, 50f), TextAnchor.MiddleCenter, FontStyle.Italic);
        gameOverStats = BlockFallUI.Label(panel.transform, "Stats", "", 38,
            BlockFallUI.Cream, centre, new Vector2(0f, 45f),
            new Vector2(680f, 120f));
        restartButton = BlockFallUI.ChunkyButton(panel.transform, "RestartButton",
            "↻  RETRY SHIFT", centre, new Vector2(0f, -95f), new Vector2(460f, 92f),
            BlockFallUI.Accent,
            () => { if (GameManager.Instance != null) GameManager.Instance.Restart(); }, 42);
        BlockFallUI.ChunkyButton(panel.transform, "MenuButton", "MAIN MENU",
            centre, new Vector2(0f, -210f), new Vector2(460f, 84f),
            new Color(0.22f, 0.28f, 0.38f),
            () => { if (GameManager.Instance != null) GameManager.Instance.GoToMenu(); }, 40);
        return panel;
    }
}
