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

            Image dim = BlockFallUI.DimOverlay(root, "Dim", 0.88f);
            dim.raycastTarget = true;

            // Stack (centre y, height): title 452/72 (top margin 52),
            // progress 386/40, cards 36/580 (-254..326), bottom row
            // -330/88, daily desc -408/40, back hint -472/32.
            // Eyebrow in the 52px top margin band (496..528), title
            // below it: same hierarchy as Settings/Equipment.
            BlockFallUI.SectionTitle(root, "Eyebrow", "CAMPAIGN",
                centre, new Vector2(0f, 512f), new Vector2(600f, 32f));
            BlockFallUI.Label(root, "Title", "SECTORS", 60, BlockFallUI.Cream,
                centre, new Vector2(0f, 452f), new Vector2(900f, 72f));
            // Progress sits on its own pill, clear of title and cards.
            Image progressPill = BlockFallUI.PanelImage(root, "ProgressPill",
                new Color(0.08f, 0.10f, 0.14f, 0.78f), centre,
                new Vector2(0f, 386f), new Vector2(1180f, 52f));
            progressPill.raycastTarget = false;
            BlockFallUI.Label(root, "Progress",
                "Stars " + SaveSystem.TotalStars + " / "
                + (SectorCatalog.SectorCount * 3)
                + "      Gears " + GearsWallet.Balance
                + "      Achievements " + Achievements.UnlockedCount
                + " / " + Achievements.All.Length,
                30, BlockFallUI.Dim, centre, new Vector2(0f, 386f),
                new Vector2(1400f, 40f));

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

            // Card 340x580 at y=36; five across, 368 pitch, 28 gaps,
            // 64px side margins. Inner bands (card-local y):
            // number 238, name 182/88, stars 108, goal 52,
            // hazard -52/132, play -222/76 (bottom margin 30).
            Image card = BlockFallUI.Card(root,
                "SectorCard" + def.sectorId, centre, new Vector2(x, 36f),
                new Vector2(340f, 580f),
                unlocked ? BlockFallUI.CardBg
                         : new Color(0.09f, 0.11f, 0.15f, 0.95f),
                unlocked ? def.accent : new Color(0.30f, 0.34f, 0.40f));
            Transform cardT = card.transform;

            BlockFallUI.Label(cardT, "SectorNumber",
                BlockFallUI.Spaced("SECTOR") + " " + def.sectorId, 25,
                BlockFallUI.Dim, centre, new Vector2(0f, 238f),
                new Vector2(300f, 36f));
            Text name = BlockFallUI.WrappedLabel(cardT, "SectorName",
                def.displayName.ToUpper(), 36,
                unlocked ? def.accent : BlockFallUI.Dim,
                centre, new Vector2(0f, 182f), new Vector2(304f, 88f),
                TextAnchor.MiddleCenter, FontStyle.Bold);

            // Star squares, same treatment as the complete screen.
            for (int i = 0; i < 3; i++)
            {
                Image star = BlockFallUI.PanelImage(cardT, "Star" + i,
                    i < stars ? new Color(1f, 0.82f, 0.20f)
                              : new Color(0.25f, 0.30f, 0.38f),
                    centre, new Vector2((i - 1) * 58f, 108f),
                    new Vector2(36f, 36f));
                star.raycastTarget = false;
                star.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }

            BlockFallUI.WrappedLabel(cardT, "Goal", def.GoalText, 30,
                BlockFallUI.Cream, centre, new Vector2(0f, 52f),
                new Vector2(304f, 44f), TextAnchor.MiddleCenter,
                FontStyle.Bold);
            Text hazard = BlockFallUI.WrappedLabel(cardT, "Hazard",
                unlocked ? def.hazardDescription
                         : "Clear Sector " + (def.sectorId - 1)
                           + " to unlock.",
                24, BlockFallUI.Dim, centre, new Vector2(0f, -52f),
                new Vector2(292f, 132f), TextAnchor.UpperCenter,
                FontStyle.Normal);
            _ = hazard;

            int sectorId = def.sectorId;
            Button play = BlockFallUI.ChunkyButton(cardT, "PlayButton",
                unlocked ? (stars > 0 ? "PLAY AGAIN" : "PLAY") : "LOCKED",
                centre, new Vector2(0f, -222f), new Vector2(272f, 76f),
                unlocked ? BlockFallUI.Accent : BlockFallUI.Secondary,
                unlocked
                    ? (UnityEngine.Events.UnityAction)(
                        () => SectorSession.StartSector(sectorId))
                    : null,
                32);
            play.interactable = unlocked;
            if (unlocked && firstButton == null) firstButton = play;
        }

        void BuildBottomRow(Transform root)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            DailyChallenge daily = DailyChallenge.Today;

            // Row y=-330, 88 high; widths 600/380/380/300, 24 gaps,
            // 94px side margins (centres -566/-52/352/716).
            BlockFallUI.ChunkyButton(root, "DailyButton",
                daily.SummaryLine, centre, new Vector2(-566f, -330f),
                new Vector2(600f, 88f), new Color(0.45f, 0.35f, 0.10f),
                () => SectorSession.StartDaily(), 28);
            BlockFallUI.WrappedLabel(root, "DailyDesc", daily.Description, 24,
                BlockFallUI.Dim, centre, new Vector2(-566f, -408f),
                new Vector2(600f, 40f), TextAnchor.MiddleCenter,
                FontStyle.Italic);
            BlockFallUI.Label(root, "BackHint", "Esc / B — back", 23,
                BlockFallUI.Dim, centre, new Vector2(0f, -472f),
                new Vector2(600f, 32f), TextAnchor.MiddleCenter,
                FontStyle.Normal);

            string endlessLabel = "ENDLESS"
                + (SaveSystem.Data.endlessBestScore > 0
                    ? "  best " + SaveSystem.Data.endlessBestScore : "");
            BlockFallUI.SecondaryButton(root, "EndlessButton", endlessLabel,
                centre, new Vector2(-52f, -330f), new Vector2(380f, 88f),
                () => SectorSession.StartEndless(), 30);
            BlockFallUI.SecondaryButton(root, "RecordsButton", "RECORDS",
                centre, new Vector2(352f, -330f), new Vector2(380f, 88f),
                () =>
                {
                    recordsPanel.SetActive(true);
                    BlockFallUI.SelectFirst(recordsCloseButton);
                }, 30);
            BlockFallUI.SecondaryButton(root, "BackButton", "BACK",
                centre, new Vector2(716f, -330f), new Vector2(300f, 88f),
                Hide, 30);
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

            Image dim = BlockFallUI.DimOverlay(recordsPanel.transform,
                "Dim", 0.92f);
            dim.raycastTarget = true;
            // Card 1560x860; title inside top (356), columns 10/560,
            // CLOSE -348/72, 46px bottom card margin.
            BlockFallUI.Card(recordsPanel.transform, "Card",
                centre, Vector2.zero, new Vector2(1560f, 860f));
            BlockFallUI.Label(recordsPanel.transform, "Title", "RECORDS",
                52, BlockFallUI.Cream, centre, new Vector2(0f, 356f),
                new Vector2(800f, 64f));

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
            Text historyText = BlockFallUI.WrappedLabel(recordsPanel.transform,
                "History", history.ToString(), 24, BlockFallUI.Cream,
                centre, new Vector2(-390f, 10f), new Vector2(700f, 560f),
                TextAnchor.UpperLeft, FontStyle.Normal);
            _ = historyText;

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
            Text achievementsText = BlockFallUI.WrappedLabel(
                recordsPanel.transform, "Achievements",
                achievements.ToString(), 24, BlockFallUI.Cream,
                centre, new Vector2(390f, 10f), new Vector2(700f, 560f),
                TextAnchor.UpperLeft, FontStyle.Normal);
            _ = achievementsText;

            recordsCloseButton = BlockFallUI.ChunkyButton(
                recordsPanel.transform, "CloseButton", "CLOSE",
                centre, new Vector2(0f, -348f), new Vector2(360f, 72f),
                BlockFallUI.Accent,
                () =>
                {
                    recordsPanel.SetActive(false);
                    BlockFallUI.SelectFirst(firstButton);
                }, 34);
        }

        static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            return (total / 60) + ":" + (total % 60).ToString("00");
        }
    }
}
