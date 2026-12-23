using System;
using System.Collections.Generic;

namespace BlockFall.Sectors
{
    /// <summary>One local achievement definition.</summary>
    public class AchievementDef
    {
        public string Id;
        public string Name;
        public string Description;

        public AchievementDef(string id, string name, string description)
        {
            Id = id;
            Name = name;
            Description = description;
        }
    }

    /// <summary>
    /// Local achievements: definitions, unlock state (in SaveSystem),
    /// and the checks SectorRuntime feeds with run events. Unlocking
    /// raises Unlocked so AchievementToast can pop; other streams can
    /// subscribe too, or call the Report* hooks directly.
    ///
    /// Boss hook: there is no boss yet, so ReportBossKill() is the
    /// placeholder the boss stream should call on a kill; it counts
    /// into SaveData.bossKills and unlocks "boss_slayer".
    /// </summary>
    public static class Achievements
    {
        public static readonly AchievementDef[] All =
        {
            new AchievementDef("first_delivery", "First Delivery",
                "Deliver a box to the right companion."),
            new AchievementDef("deliveries_25", "Regular Shift",
                "25 lifetime deliveries."),
            new AchievementDef("deliveries_100", "Warehouse Regular",
                "100 lifetime deliveries."),
            new AchievementDef("deliveries_500", "Employee of the Month",
                "500 lifetime deliveries."),
            new AchievementDef("combo_x4", "Full Combo",
                "Reach the x4 score multiplier."),
            new AchievementDef("combo_streak_12", "On a Roll",
                "Keep a 12-action combo streak alive."),
            new AchievementDef("first_sector", "Sector Cleared",
                "Clear any campaign sector."),
            new AchievementDef("all_sectors", "Whole Depot",
                "Clear all five sectors."),
            new AchievementDef("flawless_sector", "Untouchable",
                "Clear a sector at full HP."),
            new AchievementDef("daily_clear", "Daily Grind",
                "Meet a daily challenge goal."),
            new AchievementDef("endless_1000", "Long Shift",
                "Score 1000 in Endless."),
            new AchievementDef("gears_250", "Gear Hoarder",
                "Earn 250 meta Gears over your career."),
            new AchievementDef("boss_slayer", "Optimizer's Nightmare",
                "Defeat a boss."),
        };

        /// <summary>Fired once per newly unlocked achievement.</summary>
        public static event Action<AchievementDef> Unlocked;

        public static bool IsUnlocked(string id)
        {
            return SaveSystem.Data.achievements.Contains(id);
        }

        public static int UnlockedCount
        {
            get { return SaveSystem.Data.achievements.Count; }
        }

        /// <summary>Unlock by id. Returns true only the first time.</summary>
        public static bool Unlock(string id)
        {
            if (IsUnlocked(id)) return false;
            AchievementDef def = null;
            foreach (AchievementDef candidate in All)
                if (candidate.Id == id) { def = candidate; break; }
            if (def == null) return false;
            SaveSystem.Data.achievements.Add(id);
            SaveSystem.Save();
            if (Unlocked != null) Unlocked(def);
            return true;
        }

        // ---- event reports (called by SectorRuntime / other streams) ----

        /// <summary>A correct-zone delivery; totals already incremented.</summary>
        public static void ReportDelivery()
        {
            int total = SaveSystem.Data.totalDeliveries;
            if (total >= 1) Unlock("first_delivery");
            if (total >= 25) Unlock("deliveries_25");
            if (total >= 100) Unlock("deliveries_100");
            if (total >= 500) Unlock("deliveries_500");
        }

        public static void ReportCombo(int streak, int multiplier)
        {
            if (multiplier >= 4) Unlock("combo_x4");
            if (streak >= 12) Unlock("combo_streak_12");
        }

        public static void ReportSectorClear(int sectorId, bool fullHp)
        {
            Unlock("first_sector");
            if (fullHp) Unlock("flawless_sector");
            bool all = true;
            for (int id = 1; id <= SectorCatalog.SectorCount; id++)
                if (SaveSystem.StarsFor(id) == 0) { all = false; break; }
            if (all) Unlock("all_sectors");
        }

        public static void ReportDailyClear()
        {
            Unlock("daily_clear");
        }

        public static void ReportEndlessScore(int score)
        {
            if (score >= 1000) Unlock("endless_1000");
        }

        public static void ReportGearsEarned()
        {
            if (GearsWallet.LifetimeEarned >= 250) Unlock("gears_250");
        }

        /// <summary>Placeholder hook for the boss stream.</summary>
        public static void ReportBossKill()
        {
            SaveSystem.Data.bossKills++;
            SaveSystem.Save();
            Unlock("boss_slayer");
        }
    }
}
