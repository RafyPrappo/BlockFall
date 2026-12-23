using UnityEngine;

namespace BlockFall.Upgrades
{
    /// <summary>
    /// Persistent (meta) Gears wallet — the currency that survives a run
    /// and pays for permanent upgrades in the shop.
    ///
    /// Naming note for whoever merges the expansion streams: this is
    /// deliberately called MetaGears, not GearsWallet, because the
    /// sectors stream may define its own wallet. There must only ever be
    /// ONE balance, so unify on a single class at merge time and keep
    /// this PlayerPrefs key ("bf_gears_meta") so saved balances survive.
    ///
    /// Run Gears (GameManager.Gears) are NOT this: they are earned during
    /// a shift and converted into meta Gears when the run ends
    /// (see BankRun / UpgradeApplier, which watches for game over).
    /// </summary>
    public static class MetaGears
    {
        public const string PrefsKey = "bf_gears_meta";

        /// <summary>Meta Gears banked by the most recent run (for UI).</summary>
        public static int LastRunEarned { get; private set; }

        public static int Get()
        {
            return Mathf.Max(0, PlayerPrefs.GetInt(PrefsKey, 0));
        }

        public static void Add(int amount)
        {
            if (amount <= 0) return;
            PlayerPrefs.SetInt(PrefsKey, Get() + amount);
            PlayerPrefs.Save();
        }

        /// <summary>Spend if affordable. Returns false (and changes
        /// nothing) when the balance is too low.</summary>
        public static bool Spend(int amount)
        {
            if (amount < 0) return false;
            int balance = Get();
            if (balance < amount) return false;
            PlayerPrefs.SetInt(PrefsKey, balance - amount);
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>
        /// Pure conversion math (EditMode-testable, no PlayerPrefs):
        /// run Gears bank 1:1, plus 1 meta Gear per 50 Score, plus
        /// 2 per stage cleared past stage 1. A typical decent shift
        /// (30 run Gears, 500 Score, stage 6) banks about 50.
        /// </summary>
        public static int ComputeEarned(int runGears, int score, int stage)
        {
            int earned = Mathf.Max(0, runGears)
                       + Mathf.Max(0, score) / 50
                       + Mathf.Max(0, stage - 1) * 2;
            return earned;
        }

        /// <summary>
        /// Convert a finished run into meta Gears and bank them.
        /// Callers must call this at most once per run (UpgradeApplier
        /// guards that); it intentionally does not de-duplicate itself,
        /// so a sectors flow can bank a sector the same way.
        /// Returns the amount banked.
        /// </summary>
        public static int BankRun(int runGears, int score, int stage)
        {
            int earned = ComputeEarned(runGears, score, stage);
            LastRunEarned = earned;
            Add(earned);
            return earned;
        }
    }
}
