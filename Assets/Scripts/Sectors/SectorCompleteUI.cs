using BlockFall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BlockFall.Sectors
{
    /// <summary>
    /// Sector/daily complete screen: stars earned, run stats, gears
    /// banked, Next / Replay / Menu. Built in code like GameHUD's
    /// panels, on a canvas above the HUD (sorting 30 vs 15) because
    /// SectorRuntime freezes time directly instead of pausing through
    /// GameManager (which would raise the pause panel underneath).
    /// Buttons route through SectorSession, which restores timeScale.
    /// </summary>
    public static class SectorCompleteUI
    {
        public static void ShowSector(SectorDefinition def, int stars,
            string stats, int gearsBanked, int clearBonus)
        {
            bool hasNext = def.sectorId < SectorCatalog.SectorCount;
            Build("SECTOR " + def.sectorId + " CLEAR", def.displayName,
                def.accent, stars, stats, gearsBanked, clearBonus,
                hasNext
                    ? (System.Action)(() =>
                        SectorSession.StartSector(def.sectorId + 1))
                    : null,
                () => SectorSession.StartSector(def.sectorId));
        }

        public static void ShowDaily(DailyChallenge daily, string stats,
            int gearsBanked, int clearBonus)
        {
            Build("DAILY COMPLETE", daily.Name + " - " + daily.DateKey,
                new Color(1f, 0.82f, 0.20f), 0, stats,
                gearsBanked, clearBonus, null,
                () => SectorSession.StartDaily());
        }

        static void Build(string title, string subtitle, Color accent,
            int stars, string stats, int gearsBanked, int clearBonus,
            System.Action onNext, System.Action onReplay)
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_SectorCompleteCanvas", 30);
            Transform root = canvas.transform;
            Vector2 centre = new Vector2(0.5f, 0.5f);

            Image dim = BlockFallUI.PanelImage(root, "Dim",
                new Color(0.04f, 0.07f, 0.05f, 0.78f), centre, Vector2.zero,
                new Vector2(1920f, 1080f));
            dim.raycastTarget = true;
            BlockFallUI.PanelImage(root, "Card", BlockFallUI.Panel,
                centre, Vector2.zero,
                new Vector2(820f, onNext != null ? 780f : 640f));
            BlockFallUI.Label(root, "Title", title, 64, accent,
                centre, new Vector2(0f, 270f), new Vector2(760f, 90f));
            BlockFallUI.Label(root, "Sub", subtitle, 34, BlockFallUI.Dim,
                centre, new Vector2(0f, 205f), new Vector2(760f, 50f),
                TextAnchor.MiddleCenter, FontStyle.Italic);

            // Star squares (glyph stars render as boxes in the built-in
            // font on some platforms, same reason GameHUD uses labels).
            if (stars > 0)
            {
                for (int i = 0; i < 3; i++)
                {
                    bool earned = i < stars;
                    float size = i == 1 ? 104f : 84f;
                    Image star = BlockFallUI.PanelImage(root, "Star" + i,
                        earned ? new Color(1f, 0.82f, 0.20f)
                               : new Color(0.25f, 0.30f, 0.38f),
                        centre, new Vector2((i - 1) * 150f,
                                            i == 1 ? 118f : 108f),
                        new Vector2(size, size));
                    star.raycastTarget = false;
                    star.transform.localRotation =
                        Quaternion.Euler(0f, 0f, 45f);
                }
                BlockFallUI.Label(root, "StarsLabel",
                    stars + " / 3 STARS", 30, BlockFallUI.Cream,
                    centre, new Vector2(0f, 28f), new Vector2(400f, 44f));
            }

            BlockFallUI.Label(root, "Stats", stats, 34, BlockFallUI.Cream,
                centre, new Vector2(0f, stars > 0 ? -62f : 40f),
                new Vector2(740f, 150f));
            // gearsBanked is the run-earnings conversion banked by
            // UpgradeApplier; clearBonus is the sector/daily bonus
            // deposited on top. Balance already includes both.
            string gearsLine = "Gears banked: " + gearsBanked
                + " run earnings + " + clearBonus + " clear bonus"
                + "  (balance " + GearsWallet.Balance + ")";
            BlockFallUI.Label(root, "Gears", gearsLine, 30,
                BlockFallUI.AccentBlue, centre,
                new Vector2(0f, stars > 0 ? -152f : -52f),
                new Vector2(780f, 44f));

            float buttonY = stars > 0 ? -232f : -142f;
            Button first = null;
            if (onNext != null)
            {
                first = BlockFallUI.ChunkyButton(root, "NextButton",
                    "NEXT SECTOR", centre, new Vector2(-215f, buttonY),
                    new Vector2(400f, 88f), BlockFallUI.Accent,
                    () => onNext(), 38);
                BlockFallUI.ChunkyButton(root, "ReplayButton", "REPLAY",
                    centre, new Vector2(215f, buttonY),
                    new Vector2(400f, 88f), new Color(0.22f, 0.28f, 0.38f),
                    () => onReplay(), 38);
            }
            else
            {
                first = BlockFallUI.ChunkyButton(root, "ReplayButton",
                    "PLAY AGAIN", centre, new Vector2(-215f, buttonY),
                    new Vector2(400f, 88f), BlockFallUI.Accent,
                    () => onReplay(), 38);
            }
            Button menu = BlockFallUI.ChunkyButton(root, "MenuButton",
                "MAIN MENU", centre,
                new Vector2(onNext != null ? 0f : 215f,
                            onNext != null ? buttonY - 105f : buttonY),
                new Vector2(400f, 80f), new Color(0.22f, 0.28f, 0.38f),
                () => SectorSession.GoToMenu(), 36);
            BlockFallUI.SelectFirst(first != null ? first : menu);
        }
    }
}
