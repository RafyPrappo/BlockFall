using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Feel;
using BlockFall.Gameplay;
using UnityEngine.UI;
using UnityEngine;

namespace BlockFall.UI
{

    /// <summary>
    /// Redesigned in-game HUD, built at runtime:
    /// HP boxes + heart top-left, dash pip under it, Score/Gears
    /// top-right, stage meter top-centre, co-op status bottom-left,
    /// pause button top-right corner, carried-box indicator
    /// bottom-centre, pause panel and game-over panel (controller-focusable,
    /// initial selection set when shown). Polls GameManager/PlayerHealth
    /// but only touches UI elements when a value actually changes
    /// (cached last values — no per-frame string allocations or mesh
    /// rebuilds). Text labels instead of glyph icons (heart/star/gear
    /// glyphs render as boxes in the built-in font on some platforms).
    /// Attach to BF_HUD in GameScene (editor setup does this).
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        Image[] hpBoxes;
        Text scoreText, gearsText, stageText, carriedText, comboText;
        Image stageFill;
        GameObject pausePanel, gameOverPanel;
        Text gameOverStats;
        Button resumeButton, restartButton;
        PlayerHealth health;
        PlayerInteractor interactor;
        PlayerController controller;
        Image dashFill;
        Text dashText;
        Text coopText;
        float lastDash01 = -1f;
        bool lastDashReady;
        string lastCoopText;

        // Update-on-change caches (sentinels force first paint).
        int lastScore = int.MinValue, lastGears = int.MinValue;
        int lastStage = int.MinValue, lastHp = int.MinValue;
        float lastStageProgress = -1f;
        BoxType? lastCarried;
        bool carriedShown;
        int lastComboStreak = int.MinValue, lastComboMult = int.MinValue;
        bool comboShown;
        float lastComboAlpha = -1f;
        static readonly Color HpOn = new Color(0.35f, 0.95f, 0.45f);
        static readonly Color HpOff = new Color(0.20f, 0.22f, 0.26f, 0.7f);

        void Awake() { Build(); }

        void Start()
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                health = player.GetComponent<PlayerHealth>();
                interactor = player.GetComponent<PlayerInteractor>();
                controller = player.GetComponent<PlayerController>();
            }
            // Local co-op lives even if editor setup never added it:
            // CoopManager only listens for a P2 join until one happens.
            CoopManager.Ensure();
            RefreshPanels();
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            int score = gm != null ? gm.Score : 0;
            if (scoreText != null && score != lastScore)
            { lastScore = score; scoreText.text = score.ToString(); }
            int gears = gm != null ? gm.Gears : 0;
            if (gearsText != null && gears != lastGears)
            { lastGears = gears; gearsText.text = gears.ToString(); }
            int stage = gm != null ? gm.Stage : 1;
            if (stageText != null && stage != lastStage)
            { lastStage = stage; stageText.text = "STAGE " + stage; }
            if (stageFill != null && gm != null)
            {
                float progress = Mathf.Clamp01(gm.StageProgress);
                if (!Mathf.Approximately(progress, lastStageProgress))
                {
                    lastStageProgress = progress;
                    stageFill.rectTransform.anchorMax = new Vector2(progress, 1f);
                }
            }
            if (hpBoxes != null && health != null && health.currentHP != lastHp)
            {
                lastHp = health.currentHP;
                for (int i = 0; i < hpBoxes.Length; i++)
                    hpBoxes[i].color = i < lastHp ? HpOn : HpOff;
            }
            if (comboText != null)
            {
                ComboTracker combo = ComboTracker.Instance;
                bool show = combo != null && combo.Streak >= 2;
                if (show != comboShown)
                {
                    comboShown = show;
                    comboText.gameObject.SetActive(show);
                }
                if (show)
                {
                    if (combo.Streak != lastComboStreak
                        || combo.Multiplier != lastComboMult)
                    {
                        lastComboStreak = combo.Streak;
                        lastComboMult = combo.Multiplier;
                        comboText.text = "COMBO " + combo.Streak
                            + (combo.Multiplier > 1 ? "  x" + combo.Multiplier : "");
                    }
                    // Fade as the combo window drains (only on change).
                    float alpha = 0.35f + 0.65f * combo.Window01;
                    if (!Mathf.Approximately(alpha, lastComboAlpha))
                    {
                        lastComboAlpha = alpha;
                        Color c = comboText.color;
                        c.a = alpha;
                        comboText.color = c;
                    }
                }
            }
            if (dashFill != null && controller != null)
            {
                float dash01 = controller.DashCooldown01;
                if (Mathf.Abs(dash01 - lastDash01) > 0.01f)
                {
                    lastDash01 = dash01;
                    dashFill.rectTransform.anchorMax = new Vector2(dash01, 1f);
                }
                bool ready = dash01 >= 0.999f;
                if (ready != lastDashReady)
                {
                    lastDashReady = ready;
                    dashFill.color = ready
                        ? new Color(0.45f, 0.90f, 1f)
                        : new Color(0.30f, 0.45f, 0.60f);
                    if (dashText != null)
                        dashText.text = ready ? "DASH READY" : "DASH";
                }
            }
            if (coopText != null)
            {
                CoopManager coop = CoopManager.Instance;
                string text = coop != null ? coop.HudText : "";
                if (text != lastCoopText)
                {
                    lastCoopText = text;
                    coopText.text = text;
                    coopText.gameObject.SetActive(text.Length > 0);
                }
            }
            if (carriedText != null)
            {
                bool carrying = interactor != null && interactor.IsCarrying;
                BoxType? carried = carrying ? interactor.CarriedType : null;
                if (carrying != carriedShown || carried != lastCarried)
                {
                    carriedShown = carrying;
                    lastCarried = carried;
                    if (carrying)
                    {
                        BoxTypeData d = BoxTypes.Get(carried.Value);
                        carriedText.text = "CARRYING: " + d.displayName.ToUpper()
                            + (d.isHazard ? "  ->  BOLTS (right) for Gears"
                                          : "  ->  RUSTY (left) for Score");
                    }
                    carriedText.gameObject.SetActive(carrying);
                }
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
            {
                // Full run stats snapshot from FeelDirector (captured in
                // GameManager.GameOver before this refresh); fall back to
                // a live capture if the panel is shown some other way.
                FeelDirector director = FeelDirector.Instance;
                RunStats stats = director != null && director.HasStats
                    ? director.LastStats
                    : FeelDirector.Ensure().CaptureStats();
                gameOverStats.text = stats.Format();
            }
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
            BlockFallUI.Label(root, "HeartIcon", "HP", 40, new Color(1f, 0.35f, 0.40f),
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

            // --- Dash pip under the HP card (fills as it recharges) ---
            BlockFallUI.PanelImage(root, "DashCard", BlockFallUI.Ink, tl,
                new Vector2(215f, -128f), new Vector2(390f, 52f));
            dashText = BlockFallUI.Label(root, "DashText", "DASH READY", 26,
                new Color(0.45f, 0.90f, 1f), tl,
                new Vector2(112f, -128f), new Vector2(170f, 44f),
                TextAnchor.MiddleLeft);
            Image dashBg = BlockFallUI.PanelImage(root, "DashBarBg",
                new Color(0.25f, 0.30f, 0.38f), tl,
                new Vector2(300f, -128f), new Vector2(190f, 22f));
            dashBg.raycastTarget = false;
            RectTransform dashRt = BlockFallUI.Rect(dashBg.transform,
                "DashFill", Vector2.zero, new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);
            dashRt.offsetMin = new Vector2(3f, 3f);
            dashRt.offsetMax = new Vector2(-3f, -3f);
            dashFill = dashRt.gameObject.AddComponent<Image>();
            dashFill.sprite = BlockFallUI.Rounded;
            dashFill.type = Image.Type.Sliced;
            dashFill.color = new Color(0.45f, 0.90f, 1f);
            dashFill.raycastTarget = false;

            // --- Co-op status / join prompt, bottom-left ---
            coopText = BlockFallUI.Label(root, "CoopText", "", 28,
                new Color(0.55f, 0.95f, 1f), new Vector2(0f, 0f),
                new Vector2(330f, 52f), new Vector2(620f, 48f),
                TextAnchor.MiddleLeft);
            coopText.gameObject.SetActive(false);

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
            BlockFallUI.Label(root, "ScoreIcon", "SCORE", 26, new Color(1f, 0.85f, 0.25f),
                tr, new Vector2(-545f, -56f), new Vector2(120f, 60f));
            scoreText = BlockFallUI.Label(root, "ScoreText", "0", 44, BlockFallUI.Cream,
                tr, new Vector2(-440f, -56f), new Vector2(170f, 60f), TextAnchor.MiddleLeft);
            BlockFallUI.Label(root, "GearIcon", "GEARS", 26, BlockFallUI.AccentBlue,
                tr, new Vector2(-295f, -56f), new Vector2(120f, 60f));
            gearsText = BlockFallUI.Label(root, "GearsText", "0", 44, BlockFallUI.Cream,
                tr, new Vector2(-185f, -56f), new Vector2(170f, 60f), TextAnchor.MiddleLeft);

            // Pause button, top-right corner.
            BlockFallUI.ChunkyButton(root, "PauseButton", "II", tr,
                new Vector2(-52f, -58f), new Vector2(72f, 72f),
                new Color(0.22f, 0.28f, 0.38f),
                () => { if (GameManager.Instance != null) GameManager.Instance.TogglePause(); },
                30);

            // Combo streak under the stage meter (hidden below streak 2).
            comboText = BlockFallUI.Label(root, "ComboText", "", 36,
                new Color(1f, 0.85f, 0.25f), tc, new Vector2(0f, -128f),
                new Vector2(520f, 48f));
            comboText.gameObject.SetActive(false);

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
            gameOverStats = BlockFallUI.Label(panel.transform, "Stats", "", 34,
                BlockFallUI.Cream, centre, new Vector2(0f, 35f),
                new Vector2(700f, 170f));
            restartButton = BlockFallUI.ChunkyButton(panel.transform, "RestartButton",
                "RETRY SHIFT", centre, new Vector2(0f, -95f), new Vector2(460f, 92f),
                BlockFallUI.Accent,
                () => { if (GameManager.Instance != null) GameManager.Instance.Restart(); }, 42);
            BlockFallUI.ChunkyButton(panel.transform, "MenuButton", "MAIN MENU",
                centre, new Vector2(0f, -210f), new Vector2(460f, 84f),
                new Color(0.22f, 0.28f, 0.38f),
                () => { if (GameManager.Instance != null) GameManager.Instance.GoToMenu(); }, 40);
            return panel;
        }
    }
}
