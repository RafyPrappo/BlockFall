using BlockFall.Sectors;
using BlockFall.Upgrades;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine;

namespace BlockFall.UI
{

    /// <summary>
    /// Redesigned main menu, built at runtime: stacked-crate BLOCK FALL
    /// title (each letter on its own tilted crate tile), "Survive the shift.",
    /// Play / Settings / Quit chunky buttons, functional settings
    /// (music, SFX, quality, fullscreen, vibration — PlayerPrefs),
    /// footer credit. Controller-first: Play is selected on open,
    /// Left stick + Submit/Cancel navigate via EventSystem.
    /// Attach to BF_MainMenu in MainMenu scene (editor setup does this).
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        GameObject mainPanel;
        GameObject settingsPanel;
        Button playButton;
        Button upgradesButton;
        Button backButton;

        void Awake()
        {
            BlockFallSettings.ApplyAll();
            // Menu music/ambience + button clicks + live settings sliders.
            // DontDestroyOnLoad in AudioManager carries it into the game.
            BlockFall.Audio.AudioManager.Ensure();
            Build();
        }

        void Start()
        {
            BlockFallUI.SelectFirst(playButton);
        }

        void Update()
        {
            // Cancel (Esc / gamepad B) backs out of settings.
            if (settingsPanel != null && settingsPanel.activeSelf
                && (UnityEngine.Input.GetButtonDown("Cancel") || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton1)))
                ShowMain();
        }

        void Build()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_MenuCanvas", 20);
            Transform root = canvas.transform;
            Vector2 centre = new Vector2(0.5f, 0.5f);

            // Dim overlay so title pops over the warehouse background.
            Image dim = BlockFallUI.PanelImage(root, "BF_Dim",
                new Color(0.05f, 0.07f, 0.11f, 0.45f), centre, Vector2.zero,
                new Vector2(1920f, 1080f));
            dim.raycastTarget = false;

            mainPanel = new GameObject("BF_MainPanel");
            mainPanel.transform.SetParent(root, false);
            RectTransform mp = mainPanel.AddComponent<RectTransform>();
            mp.anchorMin = Vector2.zero; mp.anchorMax = Vector2.one;
            mp.offsetMin = Vector2.zero; mp.offsetMax = Vector2.zero;

            BuildTitle(mainPanel.transform);
            BlockFallUI.Label(mainPanel.transform, "Subtitle", "Survive the shift.",
                44, BlockFallUI.Dim, centre, new Vector2(0f, 175f),
                new Vector2(900f, 70f), TextAnchor.MiddleCenter, FontStyle.Italic);

            // PLAY is the classic open-ended shift (Endless, bests
            // recorded); SECTORS opens the campaign/daily/records.
            playButton = BlockFallUI.ChunkyButton(mainPanel.transform, "PlayButton",
                "PLAY", centre, new Vector2(0f, 98f), new Vector2(460f, 76f),
                BlockFallUI.Accent, () => SectorSession.StartEndless(), 44);
            BlockFallUI.ChunkyButton(mainPanel.transform, "SectorsButton",
                "SECTORS", centre, new Vector2(0f, 16f), new Vector2(460f, 72f),
                new Color(0.22f, 0.28f, 0.38f), () => SectorSelectUI.Show(), 36);
            upgradesButton = BlockFallUI.ChunkyButton(mainPanel.transform,
                "UpgradesButton", "UPGRADES", centre, new Vector2(0f, -64f),
                new Vector2(460f, 72f), new Color(0.22f, 0.28f, 0.38f),
                ShowUpgrades, 36);
            BlockFallUI.ChunkyButton(mainPanel.transform, "EquipmentButton",
                "EQUIPMENT", centre, new Vector2(0f, -144f), new Vector2(460f, 72f),
                new Color(0.22f, 0.28f, 0.38f),
                () => BlockFall.Equipment.EquipmentShopUI.Open(
                    () => BlockFallUI.SelectFirst(playButton)), 36);
            BlockFallUI.ChunkyButton(mainPanel.transform, "SettingsButton",
                "SETTINGS", centre, new Vector2(0f, -224f), new Vector2(460f, 72f),
                new Color(0.22f, 0.28f, 0.38f), ShowSettings, 36);
            BlockFallUI.ChunkyButton(mainPanel.transform, "QuitButton",
                "QUIT", centre, new Vector2(0f, -304f), new Vector2(460f, 72f),
                new Color(0.22f, 0.28f, 0.38f), Quit, 40);

            BlockFallUI.Label(mainPanel.transform, "DailyHint",
                DailyChallenge.Today.SummaryLine,
                28, new Color(1f, 0.82f, 0.20f), new Vector2(0.5f, 0f),
                new Vector2(0f, 140f), new Vector2(1200f, 44f),
                TextAnchor.MiddleCenter, FontStyle.Italic);

            BlockFallUI.Label(mainPanel.transform, "ControlsHint",
                "Move: A/D or Left Stick   |   Run: Shift or X/B   |   Jump: Space or A   |   Headbutt: J or Y   |   Catch: E or RB   |   EMP: Q   |   Repair: G   |   Pause: Esc / Start",
                26, BlockFallUI.Dim, new Vector2(0.5f, 0f), new Vector2(0f, 86f),
                new Vector2(1800f, 44f), TextAnchor.MiddleCenter, FontStyle.Normal);
            BlockFallUI.Label(mainPanel.transform, "Footer",
                "BLOCK FALL  |  Prappo & Pretom  |  v0.1",
                26, BlockFallUI.Dim, new Vector2(0.5f, 0f), new Vector2(0f, 38f),
                new Vector2(900f, 40f), TextAnchor.MiddleCenter, FontStyle.Normal);

            BuildSettings(root);
            settingsPanel.SetActive(false);
        }

        void BuildTitle(Transform parent)
        {
            // Two rows of crate tiles: BLOCK / FALL, slight random tilt.
            string[] rows = { "BLOCK", "FALL" };
            Color[] tileColors =
            {
                new Color(0.76f, 0.58f, 0.36f), new Color(1f, 0.82f, 0.20f),
                new Color(0.10f, 0.62f, 0.62f), new Color(0.85f, 0.30f, 0.18f),
                new Color(0.45f, 0.25f, 0.72f), new Color(0.98f, 0.80f, 0.10f),
                new Color(0.30f, 0.65f, 1f),   new Color(1f, 0.62f, 0.16f),
                new Color(0.35f, 0.75f, 0.40f),
            };
            Vector2 centre = new Vector2(0.5f, 0.5f);
            float tile = 118f, gap = 14f;
            int colorIndex = 0;
            System.Random rng = new System.Random(7);
            for (int r = 0; r < rows.Length; r++)
            {
                string word = rows[r];
                float totalW = word.Length * tile + (word.Length - 1) * gap;
                float y = r == 0 ? 395f : 262f;
                for (int i = 0; i < word.Length; i++)
                {
                    float x = -totalW * 0.5f + tile * 0.5f + i * (tile + gap);
                    Image tileImg = BlockFallUI.PanelImage(parent,
                        "TitleTile_" + word[i], tileColors[colorIndex++ % tileColors.Length],
                        centre, new Vector2(x, y), new Vector2(tile, tile));
                    tileImg.raycastTarget = false;
                    tileImg.transform.localRotation =
                        Quaternion.Euler(0f, 0f, (float)(rng.NextDouble() * 6.0 - 3.0));
                    // Crate frame lines.
                    Image frame = BlockFallUI.PanelImage(tileImg.transform, "Frame",
                        new Color(0f, 0f, 0f, 0.18f), centre, Vector2.zero,
                        new Vector2(tile - 18f, tile - 18f));
                    frame.raycastTarget = false;
                    BlockFallUI.Label(tileImg.transform, "Letter", word[i].ToString(),
                        84, BlockFallUI.Cream, centre, new Vector2(0f, 4f),
                        new Vector2(tile, tile));
                }
            }
        }

        void BuildSettings(Transform root)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            settingsPanel = new GameObject("BF_SettingsPanel");
            settingsPanel.transform.SetParent(root, false);
            RectTransform sp = settingsPanel.AddComponent<RectTransform>();
            sp.anchorMin = Vector2.zero; sp.anchorMax = Vector2.one;
            sp.offsetMin = Vector2.zero; sp.offsetMax = Vector2.zero;

            BlockFallUI.PanelImage(settingsPanel.transform, "SettingsCard",
                BlockFallUI.Panel, centre, Vector2.zero, new Vector2(1080f, 760f));
            BlockFallUI.Label(settingsPanel.transform, "SettingsTitle", "SETTINGS",
                56, BlockFallUI.Cream, centre, new Vector2(0f, 300f),
                new Vector2(800f, 80f));

            Selectable first = BlockFallUI.LabeledSlider(settingsPanel.transform,
                "MusicSlider", "Music", centre, new Vector2(0f, 195f),
                BlockFallSettings.MusicVolume, v => BlockFallSettings.MusicVolume = v);
            BlockFallUI.LabeledSlider(settingsPanel.transform,
                "SfxSlider", "Sound FX", centre, new Vector2(0f, 105f),
                BlockFallSettings.SfxVolume, v => BlockFallSettings.SfxVolume = v);
            BlockFallUI.CycleButton(settingsPanel.transform, "QualityCycle", "Quality",
                centre, new Vector2(0f, 10f),
                () => QualitySettings.names[BlockFallSettings.QualityIndex],
                () => BlockFallSettings.QualityIndex =
                    (BlockFallSettings.QualityIndex + 1) % QualitySettings.names.Length);
            BlockFallUI.CycleButton(settingsPanel.transform, "FullscreenCycle", "Fullscreen",
                centre, new Vector2(0f, -85f),
                () => BlockFallSettings.Fullscreen ? "ON" : "OFF",
                () => BlockFallSettings.Fullscreen = !BlockFallSettings.Fullscreen);
            BlockFallUI.CycleButton(settingsPanel.transform, "VibrationCycle", "Vibration",
                centre, new Vector2(0f, -180f),
                () => BlockFallSettings.Vibration ? "ON" : "OFF",
                () => BlockFallSettings.Vibration = !BlockFallSettings.Vibration);

            backButton = BlockFallUI.ChunkyButton(settingsPanel.transform, "BackButton",
                "BACK", centre, new Vector2(0f, -295f), new Vector2(380f, 80f),
                BlockFallUI.Accent, ShowMain, 40);
            settingsPanel.SetActive(false);
            // Keep reference so navigation has a starting point.
            _ = first;
        }

        void ShowUpgrades()
        {
            mainPanel.SetActive(false);
            UpgradeShopUI.Show(() =>
            {
                mainPanel.SetActive(true);
                BlockFallUI.SelectFirst(upgradesButton);
            });
        }

        void ShowSettings()
        {
            mainPanel.SetActive(false);
            settingsPanel.SetActive(true);
            BlockFallUI.SelectFirst(backButton);
        }

        void ShowMain()
        {
            settingsPanel.SetActive(false);
            mainPanel.SetActive(true);
            BlockFallUI.SelectFirst(playButton);
        }

        void Quit()
        {
            Application.Quit();
    #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
    #endif
        }
    }
}
