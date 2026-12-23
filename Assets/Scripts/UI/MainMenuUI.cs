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
        Selectable firstSettingsControl;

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
            Image dim = BlockFallUI.DimOverlay(root, "BF_Dim", 0.45f);
            dim.raycastTarget = false;

            mainPanel = new GameObject("BF_MainPanel");
            mainPanel.transform.SetParent(root, false);
            RectTransform mp = mainPanel.AddComponent<RectTransform>();
            mp.anchorMin = Vector2.zero; mp.anchorMax = Vector2.one;
            mp.offsetMin = Vector2.zero; mp.offsetMax = Vector2.zero;

            // Explicit vertical stack, centre-anchored, fits 1080 with
            // 73px top/bottom margins (y = centre, height, span):
            //   BLOCK tiles  421, 92  (375..467)
            //   FALL tiles   307, 92  (261..353)   gap 22
            //   Subtitle     217, 44  (195..239)   gap 22
            //   6 buttons 64 high, 12 gap, centres
            //     135 / 59 / -17 / -93 / -169 / -245  (bottom -277)
            //   Daily pill  -323, 56  (-351..-295) gap 18
            //   Controls    -403, 36  (-421..-385) gap 34
            //   Footer      -451, 32  (-467..-435) gap 14
            // Nothing overlaps; Daily/controls/footer each own a band.
            BuildTitle(mainPanel.transform);
            BlockFallUI.Label(mainPanel.transform, "Subtitle", "Survive the shift.",
                38, BlockFallUI.Dim, centre, new Vector2(-520f, 217f),
                new Vector2(560f, 44f), TextAnchor.MiddleCenter, FontStyle.Italic);

            // PLAY is the classic open-ended shift (Endless, bests
            // recorded); SECTORS opens the campaign/daily/records.
            Vector2 btnSize = new Vector2(500f, 64f);
            playButton = BlockFallUI.ChunkyButton(mainPanel.transform, "PlayButton",
                "PLAY", centre, new Vector2(-520f, 135f), new Vector2(560f, 64f),
                BlockFallUI.Accent, () => SectorSession.StartEndless(), 44);
            BlockFallUI.SecondaryButton(mainPanel.transform, "SectorsButton",
                "SECTORS", centre, new Vector2(-520f, 59f), btnSize,
                () => SectorSelectUI.Show(), 34);
            upgradesButton = BlockFallUI.SecondaryButton(mainPanel.transform,
                "UpgradesButton", "UPGRADES", centre, new Vector2(-520f, -17f),
                btnSize, ShowUpgrades, 34);
            BlockFallUI.SecondaryButton(mainPanel.transform, "EquipmentButton",
                "EQUIPMENT", centre, new Vector2(-520f, -93f), btnSize,
                () => BlockFall.Equipment.EquipmentShopUI.Open(
                    () => BlockFallUI.SelectFirst(playButton)), 34);
            BlockFallUI.SecondaryButton(mainPanel.transform, "SettingsButton",
                "SETTINGS", centre, new Vector2(-520f, -169f), btnSize,
                ShowSettings, 34);
            BlockFallUI.SecondaryButton(mainPanel.transform, "QuitButton",
                "QUIT", centre, new Vector2(-520f, -245f), btnSize, Quit, 34);

            // Daily gets its own pill/card band below the buttons —
            // it can no longer sit on top of Settings/Quit.
            BlockFallUI.Card(mainPanel.transform, "DailyPill", centre,
                new Vector2(0f, -323f), new Vector2(820f, 56f),
                new Color(0.16f, 0.14f, 0.07f, 0.95f), BlockFallUI.Gold);
            BlockFallUI.WrappedLabel(mainPanel.transform, "DailyHint",
                DailyChallenge.Today.SummaryLine,
                26, BlockFallUI.Gold, centre, new Vector2(0f, -323f),
                new Vector2(780f, 48f), TextAnchor.MiddleCenter,
                FontStyle.Bold);

            BlockFallUI.WrappedLabel(mainPanel.transform, "ControlsHint",
                "Move A/D · Run Shift · Jump Space · Climb Up+Toward · Headbutt J · Catch E · EMP Q · Repair G · Pause Esc  |  Pad: Stick · X · A · Y · RB · Start",
                23, BlockFallUI.Dim, centre, new Vector2(0f, -403f),
                new Vector2(1760f, 36f), TextAnchor.MiddleCenter,
                FontStyle.Normal);
            BlockFallUI.Label(mainPanel.transform, "Footer",
                "BLOCK FALL  |  Prappo & Pretom  |  v0.1",
                24, BlockFallUI.Dim, centre, new Vector2(0f, -451f),
                new Vector2(900f, 32f), TextAnchor.MiddleCenter, FontStyle.Normal);

            BuildSettings(root);
            settingsPanel.SetActive(false);
        }

        void BuildTitle(Transform parent)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            BlockFallUI.Label(parent, "TitleBlock", "BLOCK", 118,
                BlockFallUI.Cream, centre, new Vector2(0f, 425f),
                new Vector2(1100f, 130f));
            BlockFallUI.Label(parent, "TitleFall", "FALL", 118,
                BlockFallUI.Accent, centre, new Vector2(0f, 310f),
                new Vector2(1100f, 130f));
            Image rule = BlockFallUI.PanelImage(parent, "TitleRule",
                BlockFallUI.Accent, centre, new Vector2(0f, 252f),
                new Vector2(420f, 5f));
            rule.raycastTarget = false;
        }

        void BuildSettings(Transform root)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            settingsPanel = new GameObject("BF_SettingsPanel");
            settingsPanel.transform.SetParent(root, false);
            RectTransform sp = settingsPanel.AddComponent<RectTransform>();
            sp.anchorMin = Vector2.zero; sp.anchorMax = Vector2.one;
            sp.offsetMin = Vector2.zero; sp.offsetMax = Vector2.zero;

            // Card 980x720 (top 360, bottom -360). Title inside the
            // card top, five 92-spaced rows, BACK clear at the bottom:
            // eyebrow 316, title 272, rows 188/96/4/-88/-180,
            // BACK -288 (64 high, bottom -320, 40px card margin).
            BlockFallUI.Card(settingsPanel.transform, "SettingsCard",
                centre, Vector2.zero, new Vector2(980f, 720f));
            BlockFallUI.SectionTitle(settingsPanel.transform, "SettingsEyebrow",
                "OPTIONS", centre, new Vector2(0f, 316f),
                new Vector2(600f, 36f));
            BlockFallUI.Label(settingsPanel.transform, "SettingsTitle", "SETTINGS",
                52, BlockFallUI.Cream, centre, new Vector2(0f, 262f),
                new Vector2(800f, 64f));

            // Hairline dividers between the five rows (midpoints of
            // the 92px row pitch), inset from the card edges.
            foreach (float dividerY in new[] { 142f, 50f, -42f, -134f })
            {
                Image divider = BlockFallUI.PanelImage(settingsPanel.transform,
                    "SettingsDivider", new Color(1f, 1f, 1f, 0.08f),
                    centre, new Vector2(0f, dividerY),
                    new Vector2(860f, 2f));
                divider.raycastTarget = false;
            }

            firstSettingsControl = BlockFallUI.LabeledSlider(settingsPanel.transform,
                "MusicSlider", "Music", centre, new Vector2(0f, 188f),
                BlockFallSettings.MusicVolume, v => BlockFallSettings.MusicVolume = v);
            BlockFallUI.LabeledSlider(settingsPanel.transform,
                "SfxSlider", "Sound FX", centre, new Vector2(0f, 96f),
                BlockFallSettings.SfxVolume, v => BlockFallSettings.SfxVolume = v);
            BlockFallUI.CycleButton(settingsPanel.transform, "QualityCycle", "Quality",
                centre, new Vector2(0f, 4f),
                () => QualitySettings.names[BlockFallSettings.QualityIndex],
                () => BlockFallSettings.QualityIndex =
                    (BlockFallSettings.QualityIndex + 1) % QualitySettings.names.Length);
            BlockFallUI.CycleButton(settingsPanel.transform, "FullscreenCycle", "Fullscreen",
                centre, new Vector2(0f, -88f),
                () => BlockFallSettings.Fullscreen ? "ON" : "OFF",
                () => BlockFallSettings.Fullscreen = !BlockFallSettings.Fullscreen);
            BlockFallUI.CycleButton(settingsPanel.transform, "VibrationCycle", "Vibration",
                centre, new Vector2(0f, -180f),
                () => BlockFallSettings.Vibration ? "ON" : "OFF",
                () => BlockFallSettings.Vibration = !BlockFallSettings.Vibration);

            backButton = BlockFallUI.ChunkyButton(settingsPanel.transform, "BackButton",
                "BACK", centre, new Vector2(0f, -288f), new Vector2(380f, 64f),
                BlockFallUI.Accent, ShowMain, 36);
            settingsPanel.SetActive(false);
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
            BlockFallUI.SelectFirst(firstSettingsControl, backButton);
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
