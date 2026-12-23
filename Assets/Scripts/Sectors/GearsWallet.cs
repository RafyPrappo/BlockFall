using System;
using BlockFall.Upgrades;

namespace BlockFall.Sectors
{
    /// <summary>
    /// Sector-facing view of the meta-Gears wallet. The balance itself
    /// is canonical in Upgrades.MetaGears (PlayerPrefs "bf_gears_meta")
    /// and shared with the upgrade and equipment shops; this class
    /// only adds the sector vocabulary (Deposit/TrySpend), the
    /// lifetime-earned stat achievements read, and the one-time
    /// migration of the pre-unification SaveData.gearsBalance.
    ///
    /// API:
    ///   GearsWallet.Balance                 current balance
    ///   GearsWallet.CanAfford(cost)         balance check
    ///   GearsWallet.TrySpend(cost)          deduct if affordable
    ///   GearsWallet.Deposit(amount, why)    award gears (clear bonus)
    ///   GearsWallet.Changed                 event(int newBalance)
    ///
    /// Run earnings are NOT deposited here: UpgradeApplier banks them
    /// into MetaGears once per run. Sector code deposits only its
    /// clear/daily bonus, so a sector run can never bank twice.
    /// </summary>
    public static class GearsWallet
    {
        // Lifetime tracking: every MetaGears increase counts, whoever
        // paid it (run banking, sector bonus, equipment refunds). The
        // baseline is set when tracking starts (bootstrap calls
        // EnsureMigrated in the menu, before any run can bank), and
        // the migration deposit itself is excluded because those gears
        // were already counted when originally earned.
        static bool tracking;
        static int lastBalance;
        static bool suppressLifetime;

        /// <summary>Fired after any balance change, with the new balance.
        /// Forwards MetaGears.Changed, so shop spends fire it too.</summary>
        public static event Action<int> Changed
        {
            add { MetaGears.Changed += value; }
            remove { MetaGears.Changed -= value; }
        }

        /// <summary>
        /// Move any pre-unification SaveData.gearsBalance into
        /// MetaGears, exactly once (flag in the save), and start
        /// lifetime tracking. Safe to call repeatedly and from any
        /// scene; UpgradeBootstrap calls it on every scene load so the
        /// balance is correct before any shop can open.
        /// </summary>
        public static void EnsureMigrated()
        {
            StartTracking();
            SaveData data = SaveSystem.Data;
            if (data.gearsMigratedToMeta) return;
            int legacy = data.gearsBalance;
            data.gearsBalance = 0;
            data.gearsMigratedToMeta = true;
            SaveSystem.Save();
            if (legacy > 0)
            {
                suppressLifetime = true;
                try { MetaGears.Add(legacy); }
                finally { suppressLifetime = false; }
            }
        }

        static void StartTracking()
        {
            if (tracking) return;
            tracking = true;
            lastBalance = MetaGears.Get();
            MetaGears.Changed += OnMetaGearsChanged;
        }

        static void OnMetaGearsChanged(int balance)
        {
            int delta = balance - lastBalance;
            lastBalance = balance;
            if (delta <= 0 || suppressLifetime) return;
            SaveSystem.Data.lifetimeGearsEarned += delta;
            SaveSystem.Save();
        }

        public static int Balance
        {
            get { EnsureMigrated(); return MetaGears.Get(); }
        }

        /// <summary>Total meta Gears ever earned (achievements/stats).</summary>
        public static int LifetimeEarned
        {
            get { return SaveSystem.Data.lifetimeGearsEarned; }
        }

        public static bool CanAfford(int cost)
        {
            return cost >= 0 && Balance >= cost;
        }

        /// <summary>
        /// Spend gears. Returns false and changes nothing when the
        /// balance cannot cover the cost.
        /// </summary>
        public static bool TrySpend(int cost)
        {
            if (cost <= 0) return true;
            EnsureMigrated();
            return MetaGears.Spend(cost);
        }

        /// <summary>
        /// Award gears (sector clear bonus, daily bonus). The reason
        /// is for logs/future analytics; it is not persisted. Run
        /// earnings must not come through here — UpgradeApplier banks
        /// those into MetaGears directly, once per run.
        /// </summary>
        public static void Deposit(int amount, string reason = null)
        {
            if (amount <= 0) return;
            EnsureMigrated();
            MetaGears.Add(amount);
        }
    }
}
