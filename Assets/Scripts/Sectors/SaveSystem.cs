using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlockFall.Sectors
{
    /// <summary>One finished run, for the records panel (last 10 kept).</summary>
    [Serializable]
    public class RunRecord
    {
        public string date = "";       // yyyy-MM-dd, local
        public string mode = "";       // Sector 2 / Daily / Endless
        public string result = "";     // Cleared 2 stars / Shift over
        public int score;
        public int gears;              // gears earned inside the run
        public int stage;
        public int deliveries;
        public int bestCombo;
        public float seconds;
    }

    /// <summary>
    /// Everything the campaign/retention layer persists, as one JSON
    /// blob. Plain fields only so JsonUtility round-trips it.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int version = 1;

        // Campaign progression.
        public int unlockedSector = 1;          // highest playable id
        public int[] stars = new int[SectorCatalog.SectorCount];

        // Legacy meta-currency balance from before wallet unification.
        // GearsWallet moves it into MetaGears (bf_gears_meta) once and
        // zeroes it; the field stays so old saves still parse.
        public int gearsBalance;
        public bool gearsMigratedToMeta;
        // Lifetime meta Gears earned (achievements read this; fed by
        // GearsWallet watching MetaGears balance increases).
        public int lifetimeGearsEarned;

        // Lifetime totals (achievements read these).
        public int totalDeliveries;
        public int totalRuns;
        public int bossKills;                   // Construct Conductor kills

        // Achievements: unlocked ids, see Achievements.All.
        public List<string> achievements = new List<string>();

        // Endless bests.
        public int endlessBestScore;
        public int endlessBestStage;
        public float endlessBestSeconds;

        // Daily challenge: best score per date key (yyyy-MM-dd).
        public string dailyBestDate = "";
        public int dailyBestScore;
        public string dailyClearedDate = "";    // last date the goal was met

        // Recent runs, newest first, capped at SaveSystem.MaxHistory.
        public List<RunRecord> history = new List<RunRecord>();
    }

    /// <summary>
    /// PlayerPrefs JSON save for sectors, stars, gears, achievements,
    /// bests and run history. One key: "bf_save_v1". Loaded lazily,
    /// cached, and written on every mutation through Save() — callers
    /// mutate Data then call Save(). Corrupt or missing JSON degrades
    /// to a fresh save instead of throwing.
    ///
    /// Note this is separate from BlockFallSettings' bf_* keys, from
    /// GameManager's per-run Score/Gears, and from the persistent meta
    /// balance itself, which lives in MetaGears (bf_gears_meta) — see
    /// GearsWallet for the one-time migration of the legacy field.
    /// </summary>
    public static class SaveSystem
    {
        public const string PrefsKey = "bf_save_v1";
        public const int MaxHistory = 10;

        static SaveData cached;

        public static SaveData Data
        {
            get
            {
                if (cached == null) cached = Load();
                return cached;
            }
        }

        static SaveData Load()
        {
            try
            {
                string json = PlayerPrefs.GetString(PrefsKey, "");
                if (!string.IsNullOrEmpty(json))
                {
                    SaveData data = JsonUtility.FromJson<SaveData>(json);
                    if (data != null) return Sanitize(data);
                }
            }
            catch (Exception)
            {
                // Corrupt save: start fresh rather than brick the menu.
            }
            return Sanitize(new SaveData());
        }

        static SaveData Sanitize(SaveData data)
        {
            if (data.stars == null
                || data.stars.Length != SectorCatalog.SectorCount)
            {
                int[] old = data.stars;
                data.stars = new int[SectorCatalog.SectorCount];
                if (old != null)
                    for (int i = 0; i < Mathf.Min(old.Length, data.stars.Length); i++)
                        data.stars[i] = Mathf.Clamp(old[i], 0, 3);
            }
            data.unlockedSector = Mathf.Clamp(
                data.unlockedSector, 1, SectorCatalog.SectorCount);
            data.gearsBalance = Mathf.Max(0, data.gearsBalance);
            if (data.achievements == null)
                data.achievements = new List<string>();
            if (data.history == null) data.history = new List<RunRecord>();
            return data;
        }

        /// <summary>Write the cached save to PlayerPrefs immediately.</summary>
        public static void Save()
        {
            try
            {
                PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(Data));
                PlayerPrefs.Save();
            }
            catch (Exception)
            {
                // Storage failure must never take gameplay down with it.
            }
        }

        /// <summary>Wipe campaign/retention progress (settings untouched).</summary>
        public static void ResetAll()
        {
            cached = Sanitize(new SaveData());
            PlayerPrefs.DeleteKey(PrefsKey);
            Save();
        }

        // ---- campaign helpers ----

        public static bool IsUnlocked(int sectorId)
        {
            return sectorId >= 1 && sectorId <= Data.unlockedSector;
        }

        public static int StarsFor(int sectorId)
        {
            if (sectorId < 1 || sectorId > SectorCatalog.SectorCount) return 0;
            return Data.stars[sectorId - 1];
        }

        public static int TotalStars
        {
            get
            {
                int total = 0;
                foreach (int s in Data.stars) total += s;
                return total;
            }
        }

        /// <summary>
        /// Record a sector clear: keeps the best star count, unlocks
        /// the next sector. Returns true on a first clear.
        /// </summary>
        public static bool RecordSectorClear(int sectorId, int stars)
        {
            bool firstClear = StarsFor(sectorId) == 0;
            if (sectorId >= 1 && sectorId <= SectorCatalog.SectorCount)
            {
                Data.stars[sectorId - 1] = Mathf.Max(
                    Data.stars[sectorId - 1], Mathf.Clamp(stars, 1, 3));
                Data.unlockedSector = Mathf.Max(Data.unlockedSector,
                    Mathf.Min(sectorId + 1, SectorCatalog.SectorCount));
            }
            Save();
            return firstClear;
        }

        // ---- run history / bests ----

        /// <summary>Push a finished run onto the last-10 history.</summary>
        public static void RecordRun(RunRecord record)
        {
            if (record == null) return;
            Data.totalRuns++;
            Data.history.Insert(0, record);
            while (Data.history.Count > MaxHistory)
                Data.history.RemoveAt(Data.history.Count - 1);
            Save();
        }

        /// <summary>Update endless bests; true if the score is a new best.</summary>
        public static bool RecordEndless(int score, int stage, float seconds)
        {
            bool newBest = score > Data.endlessBestScore;
            Data.endlessBestScore = Mathf.Max(Data.endlessBestScore, score);
            Data.endlessBestStage = Mathf.Max(Data.endlessBestStage, stage);
            Data.endlessBestSeconds = Mathf.Max(Data.endlessBestSeconds, seconds);
            Save();
            return newBest;
        }

        /// <summary>Update today's daily best; true if it improved.</summary>
        public static bool RecordDaily(string dateKey, int score, bool cleared)
        {
            if (Data.dailyBestDate != dateKey)
            {
                Data.dailyBestDate = dateKey;
                Data.dailyBestScore = 0;
            }
            bool improved = score > Data.dailyBestScore;
            Data.dailyBestScore = Mathf.Max(Data.dailyBestScore, score);
            if (cleared) Data.dailyClearedDate = dateKey;
            Save();
            return improved;
        }
    }
}
