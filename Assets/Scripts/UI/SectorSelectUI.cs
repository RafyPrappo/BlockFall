using System.Text;
using BlockFall.Sectors;
using UnityEngine;
using UnityEngine.UI;

namespace BlockFall.UI
{
    /// <summary>
    /// Sector select screen, built in code in MainMenuUI's style:
    /// five campaign cards (goal, hazard, stars, lock state), plus
    /// Daily Challenge, Endless and Records (run history +
    /// achievements) along the bottom. Shown over the main menu via
    /// SectorSelectUI.Show(); rebuilt on every Show so stars, locks
    /// and bests are always current. Controller-first: the first
    /// unlocked sector button is selected on open, Cancel backs out.
    /// </summary>
    public class SectorSelectUI : MonoBehaviour
    {
        static SectorSelectUI instance;
        GameObject recordsPanel;
        Button firstButton;
        Button recordsCloseButton;

        public static void Show()
        {
            if (instance != null) Destroy(instance.gameObject);
            var go = new GameObject("BF_SectorSelect");
            instance = go.AddComponent<SectorSelectUI>();
            instance.Build();
        }

        public static void Hide()
        {
            if (instance != null) Destroy(instance.gameObject);
            instance = null;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Update()
        {
            if (UnityEngine.Input.GetButtonDown("Cancel")
                || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton1))
            {
                if (recordsPanel != null && recordsPanel.activeSelf)
                    recordsPanel.SetActive(false);
                else
                    Hide();
            }
        }

        void Build()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_SectorSelectCanvas", 25);
            Transform root = canvas.transform;
            Vector2 centre = new Vector2(0.5f, 0.5f);

            Image dim = BlockFallUI.PanelImage(root, "Dim",
                new Color(0.04f, 0.06f, 0.09f, 0.88f), centre, Vector2.zero,
                new Vector2(1920f, 1080f));
            dim.raycastTarget = true;

            BlockFallUI.Label(root, "Title", "SECTORS", 68, BlockFallUI.Cream,
                centre, new Vector2(0f, 445f), new Vector2(900f, 90f));
            BlockFallUI.Label(root, "Progress",
                "Stars " + SaveSystem.TotalStars + " / "
                + (SectorCatalog.SectorCount * 3)
                + "      Gears " + GearsWallet.Balance
                + "      Achievements " + Achievements.UnlockedCount
                + " / " + Achievements.All.Length,
                32, BlockFallUI.Dim, centre, new Vector2(0f, 378f),
                new Vector2(1200f, 48f));

            var sectors = SectorCatalog.All;
            for (int i = 0; i < sectors.Count; i++)
                BuildCard(root, sectors[i], (i - 2) * 368f);

            BuildBottomRow(root);
            BuildRecordsPanel(root);
            recordsPanel.SetActive(false);
            BlockFallUI.SelectFirst(firstButton);
        }

        void BuildCard(Transform root, SectorDefinition def, float x)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            bool unlocked = SaveSystem.IsUnlocked(def.sectorId);
            int stars = SaveSystem.StarsFor(def.sectorId);

            Image card = BlockFallUI.PanelImage(root,
                "SectorCard" + def.sectorId,
                unlocked ? BlockFallUI.Panel
                         : new Color(0.09f, 0.11f, 0.15f, 0.95f),
                centre, new Vector2(x, 30f), new Vector2(340f, 580f));
            Transform cardT = card.transform;

            Image strip = BlockFallUI.PanelImage(cardT, "AccentStrip",
                unlocked ? def.accent : new Color(0.30f, 0.34f, 0.40f),
                centre, new Vector2(0f, 268f), new Vector2(340f, 22f));
            strip.raycastTarget = false;

            BlockFallUI.Label(cardT, "SectorNumber",
                "SECTOR " + def.sectorId, 28, BlockFallUI.Dim,
                centre, new Vector2(0f, 222f), new Vector2(300f, 40f));
            Text name = BlockFallUI.Label(cardT, "SectorName",
                def.displayName.ToUpper(), 40,
                unlocked ? def.accent : BlockFallUI.Dim,
                centre, new Vector2(0f, 172f), new Vector2(320f, 96f));
            name.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Star squares, same treatment as the complete screen.
            for (int i = 0; i < 3; i++)
            {
                Image star = BlockFallUI.PanelImage(cardT, "Star" + i,
                    i < stars ? new Color(1f, 0.82f, 0.20f)
                              : new Color(0.25f, 0.30f, 0.38f),
                    centre, new Vector2((i - 1) * 62f, 102f),
                    new Vector2(40f, 40f));
                star.raycastTarget = false;
                star.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }

            BlockFallUI.Label(cardT, "Goal", def.GoalText, 34,
                BlockFallUI.Cream, centre, new Vector2(0f, 48f),
                new Vector2(320f, 48f));
            Text hazard = BlockFallUI.Label(cardT, "Hazard",
                unlocked ? def.hazardDescription
                         : "Clear Sector " + (def.sectorId - 1)
                           + " to unlock.",
                26, BlockFallUI.Dim, centre, new Vector2(0f, -78f),
                new Vector2(296f, 190f), TextAnchor.UpperCenter,
                FontStyle.Normal);
            hazard.horizontalOverflow = HorizontalWrapMode.Wrap;
            hazard.verticalOverflow = VerticalWrapMode.Truncate;

            int sectorId = def.sectorId;
            Button play = BlockFallUI.ChunkyButton(cardT, "PlayButton",
                unlocked ? (stars > 0 ? "PLAY AGAIN" : "PLAY") : "LOCKED",
                centre, new Vector2(0f, -232f), new Vector2(272f, 80f),
                unlocked ? BlockFallUI.Accent
                         : new Color(0.22f, 0.28f, 0.38f),
                unlocked
                    ? (UnityEngine.Events.UnityAction)(
                        () => SectorSession.StartSector(sectorId))
                    : null,
                34);
            play.interactable = unlocked;
            if (unlocked && firstButton == null) firstButton = play;
        }

        void BuildBottomRow(Transform root)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            DailyChallenge daily = DailyChallenge.Today;

            BlockFallUI.ChunkyButton(root, "DailyButton",
                daily.SummaryLine, centre, new Vector2(-580f, -345f),
                new Vector2(600f, 92f), new Color(0.45f, 0.35f, 0.10f),
                () => SectorSession.StartDaily(), 30);
            BlockFallUI.Label(root, "DailyDesc", daily.Description, 26,
                BlockFallUI.Dim, centre, new Vector2(-580f, -422f),
                new Vector2(620f, 44f), TextAnchor.MiddleCenter,
                FontStyle.Italic);

            string endlessLabel = "ENDLESS"
                + (SaveSystem.Data.endlessBestScore > 0
                    ? "  best " + SaveSystem.Data.endlessBestScore : "");
            BlockFallUI.ChunkyButton(root, "EndlessButton", endlessLabel,
                centre, new Vector2(-66f, -345f), new Vector2(380f, 92f),
                new Color(0.22f, 0.28f, 0.38f),
                () => SectorSession.StartEndless(), 32);
            BlockFallUI.ChunkyButton(root, "RecordsButton", "RECORDS",
                centre, new Vector2(338f, -345f), new Vector2(380f, 92f),
                new Color(0.22f, 0.28f, 0.38f),
                () =>
                {
                    recordsPanel.SetActive(true);
                    BlockFallUI.SelectFirst(recordsCloseButton);
                }, 32);
            BlockFallUI.ChunkyButton(root, "BackButton", "BACK",
                centre, new Vector2(702f, -345f), new Vector2(300f, 92f),
                new Color(0.22f, 0.28f, 0.38f), Hide, 32);
        }

        void BuildRecordsPanel(Transform root)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            recordsPanel = new GameObject("BF_RecordsPanel");
            recordsPanel.transform.SetParent(root, false);
            RectTransform rt = recordsPanel.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image dim = BlockFallUI.PanelImage(recordsPanel.transform, "Dim",
                new Color(0.04f, 0.06f, 0.09f, 0.92f), centre, Vector2.zero,
                new Vector2(1920f, 1080f));
            dim.raycastTarget = true;
            BlockFallUI.PanelImage(recordsPanel.transform, "Card",
                BlockFallUI.Panel, centre, Vector2.zero,
                new Vector2(1560f, 820f));
            BlockFallUI.Label(recordsPanel.transform, "Title", "RECORDS",
                56, BlockFallUI.Cream, centre, new Vector2(0f, 340f),
                new Vector2(800f, 80f));

            // Left: endless bests + last 10 runs.
            var history = new StringBuilder();
            history.AppendLine("ENDLESS BESTS");
            history.AppendLine("Score " + SaveSystem.Data.endlessBestScore
                + "   Stage " + SaveSystem.Data.endlessBestStage
                + "   Time " + FormatTime(SaveSystem.Data.endlessBestSeconds));
            history.AppendLine();
            history.AppendLine("RECENT RUNS");
            if (SaveSystem.Data.history.Count == 0)
                history.AppendLine("No runs yet. The shift awaits.");
            foreach (RunRecord run in SaveSystem.Data.history)
            {
                history.AppendLine(run.date + "  " + run.mode + "  "
                    + run.result);
                history.AppendLine("   score " + run.score + ", "
                    + run.deliveries + " deliveries, "
                    + FormatTime(run.seconds));
            }
            Text historyText = BlockFallUI.Label(recordsPanel.transform,
                "History", history.ToString(), 25, BlockFallUI.Cream,
                centre, new Vector2(-390f, 0f), new Vector2(720f, 580f),
                TextAnchor.UpperLeft, FontStyle.Normal);
            historyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            historyText.verticalOverflow = VerticalWrapMode.Truncate;

            // Right: achievements checklist.
            var achievements = new StringBuilder();
            achievements.AppendLine("ACHIEVEMENTS "
                + Achievements.UnlockedCount + " / "
                + Achievements.All.Length);
            achievements.AppendLine();
            foreach (AchievementDef def in Achievements.All)
            {
                bool unlocked = Achievements.IsUnlocked(def.Id);
                achievements.AppendLine((unlocked ? "[x] " : "[ ] ")
                    + def.Name + " - " + def.Description);
            }
            Text achievementsText = BlockFallUI.Label(recordsPanel.transform,
                "Achievements", achievements.ToString(), 25,
                BlockFallUI.Cream, centre, new Vector2(390f, 0f),
                new Vector2(720f, 580f), TextAnchor.UpperLeft,
                FontStyle.Normal);
            achievementsText.horizontalOverflow = HorizontalWrapMode.Wrap;
            achievementsText.verticalOverflow = VerticalWrapMode.Truncate;

            recordsCloseButton = BlockFallUI.ChunkyButton(
                recordsPanel.transform, "CloseButton", "CLOSE",
                centre, new Vector2(0f, -345f), new Vector2(360f, 80f),
                BlockFallUI.Accent,
                () =>
                {
                    recordsPanel.SetActive(false);
                    BlockFallUI.SelectFirst(firstButton);
                }, 36);
        }

        static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            return (total / 60) + ":" + (total % 60).ToString("00");
        }
    }
}
