using System;
using UnityEngine;

namespace BlockFall.Sectors
{
    /// <summary>
    /// Persistent meta-Gears balance: earned by clearing sectors (and
    /// later by bosses/dailies), spent by the upgrades stream. This is
    /// NOT GameManager.Gears, which is the per-run counter Bolts feeds;
    /// the wallet is what survives between runs.
    ///
    /// API for other streams (upgrades shop, HUD, rewards):
    ///   GearsWallet.Balance                 current balance
    ///   GearsWallet.CanAfford(cost)         balance check
    ///   GearsWallet.TrySpend(cost)          deduct if affordable
    ///   GearsWallet.Deposit(amount, why)    award gears
    ///   GearsWallet.Changed                 event(int newBalance)
    /// Every mutation persists immediately via SaveSystem.
    /// </summary>
    public static class GearsWallet
    {
        /// <summary>Fired after any balance change, with the new balance.</summary>
        public static event Action<int> Changed;

        public static int Balance { get { return SaveSystem.Data.gearsBalance; } }

        /// <summary>Total gears ever deposited (achievements/stats).</summary>
        public static int LifetimeEarned
        {
            get { return SaveSystem.Data.lifetimeGearsEarned; }
        }

        public static bool CanAfford(int cost)
        {
            return cost >= 0 && Balance >= cost;
        }

        /// <summary>
        /// Spend gears (upgrade purchase). Returns false and changes
        /// nothing when the balance cannot cover the cost.
        /// </summary>
        public static bool TrySpend(int cost)
        {
            if (cost <= 0) return true;
            if (Balance < cost) return false;
            SaveSystem.Data.gearsBalance -= cost;
            SaveSystem.Save();
            RaiseChanged();
            return true;
        }

        /// <summary>
        /// Award gears (sector clear, daily, boss...). The reason is
        /// for logs/future analytics; it is not persisted.
        /// </summary>
        public static void Deposit(int amount, string reason = null)
        {
            if (amount <= 0) return;
            SaveSystem.Data.gearsBalance += amount;
            SaveSystem.Data.lifetimeGearsEarned += amount;
            SaveSystem.Save();
            RaiseChanged();
        }

        static void RaiseChanged()
        {
            if (Changed != null) Changed(Balance);
        }
    }
}
