using System;
using UnityEngine;

namespace BlockFall.Upgrades
{
    /// <summary>
    /// The one persistent (meta) Gears wallet: the currency that
    /// survives a run and pays for permanent upgrades and equipment.
    /// Canonical balance lives in PlayerPrefs "bf_gears_meta"; every
    /// other wallet-shaped API (Sectors.GearsWallet, EquipmentState's
    /// GearsBalance/SpendGears) delegates here, so there is never a
    /// second balance to drift out of sync.
    ///
    /// Run Gears (GameManager.Gears) are NOT this: they are earned
    /// during a shift and converted into meta Gears when the run ends.
    /// UpgradeApplier is the single owner of that conversion (game
    /// over, sector/daily completion, or leaving mid-run); sector code
    /// only deposits its clear/daily bonus on top, never the run
    /// earnings again.
    /// </summary>
    public static class MetaGears
    {
        public const string PrefsKey = "bf_gears_meta";

        /// <summary>Fired after any balance change, with the new balance.</summary>
        public static event Action<int> Changed;

        /// <summary>Meta Gears banked by the most recent run (for UI).</summary>
        public static int LastRunEarned { get; private set; }

        public static int Get()
        {
            return Mathf.Max(0, PlayerPrefs.GetInt(PrefsKey, 0));
        }

        public static void Add(int amount)
        {
            if (amount <= 0) return;
            int balance = Get() + amount;
            PlayerPrefs.SetInt(PrefsKey, balance);
            PlayerPrefs.Save();
            RaiseChanged(balance);
        }

        /// <summary>Spend if affordable. Returns false (and changes
        /// nothing) when the balance is too low.</summary>
        public static bool Spend(int amount)
        {
            if (amount < 0) return false;
            if (amount == 0) return true;
            int balance = Get();
            if (balance < amount) return false;
            balance -= amount;
            PlayerPrefs.SetInt(PrefsKey, balance);
            PlayerPrefs.Save();
            RaiseChanged(balance);
            return true;
        }

        static void RaiseChanged(int balance)
        {
            Action<int> handler = Changed;
            if (handler != null) handler(balance);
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
        /// Callers must call this at most once per run; UpgradeApplier
        /// is that caller and guards it (see BankRunEarnings there).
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
