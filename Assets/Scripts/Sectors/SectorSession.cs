using BlockFall.Equipment;
using UnityEngine.SceneManagement;

namespace BlockFall.Sectors
{
    /// <summary>What kind of run GameScene should set up.</summary>
    public enum RunMode
    {
        Endless, // the classic open-ended shift; bests recorded
        Sector,  // campaign sector with a goal (SectorId applies)
        Daily,   // date-seeded daily challenge
    }

    /// <summary>
    /// Static hand-off between the menu and GameScene: which mode and
    /// sector to run. Statics survive scene loads, so Replay/Next are
    /// just "set fields, reload GameScene". SectorRuntime reads this
    /// on scene load; nothing else needs wiring. Defaults to Endless
    /// so pressing Play (or launching GameScene directly) keeps the
    /// original open-ended loop, now with bests/history recorded.
    ///
    /// Playfield width is applied here, before the scene loads,
    /// because GridManager sizes its arrays from PlayfieldWidthConfig
    /// in Awake: sector runs use SectorDefinition.playfieldColumns
    /// (8 for every shipped sector), Endless/Daily reset to the
    /// 11-column / 10.45-unit base.
    /// </summary>
    public static class SectorSession
    {
        public const string GameSceneName = "GameScene";
        public const string MenuSceneName = "MainMenu";

        public static RunMode Mode { get; private set; }
        public static int SectorId { get; private set; }

        static SectorSession()
        {
            Mode = RunMode.Endless;
            SectorId = 1;
        }

        /// <summary>The sector definition for Mode == Sector runs.</summary>
        public static SectorDefinition CurrentSector
        {
            get { return SectorCatalog.Get(SectorId); }
        }

        /// <summary>Human label for records/history ("Sector 2", ...).</summary>
        public static string ModeLabel
        {
            get
            {
                switch (Mode)
                {
                    case RunMode.Sector:
                        return "Sector " + SectorId + " "
                               + CurrentSector.displayName;
                    case RunMode.Daily:
                        return "Daily " + DailyChallenge.Today.DateKey;
                    default:
                        return "Endless";
                }
            }
        }

        public static void StartEndless()
        {
            Mode = RunMode.Endless;
            PlayfieldWidthConfig.ResetToBase();
            LoadGame();
        }

        public static void StartSector(int sectorId)
        {
            Mode = RunMode.Sector;
            SectorId = sectorId < 1 ? 1
                : sectorId > SectorCatalog.SectorCount
                    ? SectorCatalog.SectorCount : sectorId;
            PlayfieldWidthConfig.SetWidth(CurrentSector.playfieldColumns);
            LoadGame();
        }

        public static void StartDaily()
        {
            Mode = RunMode.Daily;
            PlayfieldWidthConfig.ResetToBase();
            LoadGame();
        }

        /// <summary>Replay whatever mode/sector is current, re-applying
        /// its playfield width before the reload.</summary>
        public static void RestartCurrent()
        {
            if (Mode == RunMode.Sector)
                PlayfieldWidthConfig.SetWidth(
                    CurrentSector.playfieldColumns);
            else
                PlayfieldWidthConfig.ResetToBase();
            LoadGame();
        }

        static void LoadGame()
        {
            UnityEngine.Time.timeScale = 1f;
            SceneManager.LoadScene(GameSceneName);
        }

        public static void GoToMenu()
        {
            UnityEngine.Time.timeScale = 1f;
            SceneManager.LoadScene(MenuSceneName);
        }
    }
}
