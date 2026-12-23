using System;
using System.Collections.Generic;
using BlockFall.Character;
using BlockFall.Upgrades;
using UnityEngine;

namespace BlockFall.Equipment
{
    /// <summary>
    /// Owned / equipped / consumable-count state for the equipment shop,
    /// persisted as JSON in PlayerPrefs "bf_equipment_v1", plus the Gears
    /// wallet and the derived effect flags other systems read.
    ///
    /// Shared contracts (single Runtime assembly, direct references):
    ///  - Wallet: MetaGears (PlayerPrefs "bf_gears_meta") is the one
    ///    canonical balance, shared with the upgrade shop and sector
    ///    rewards; GearsBalance/AddGears/SpendGears delegate to it.
    ///  - Derived prefs written on every equip change:
    ///      bf_catch_radius_bonus    float, world units (Magnet Gloves)
    ///      bf_gear_magnet_bonus     float, world units (Gear Magnet)
    ///      bf_dash_mult_equipment   float (Dash Boots 0.70, else 1.0);
    ///                               PlayerController multiplies it with
    ///                               bf_dash_mult_upgrades (Oiled Boots)
    ///      bf_unlock_doublejump     int 1 while Jets equipped; never
    ///                               cleared here, so a separately bought
    ///                               double-jump unlock is not revoked.
    ///  - Static flags below (IceCleatsEquipped, MagnetPullResist, ...)
    ///    are the read API for sector runtime code: ice-floor friction,
    ///    conveyor/magnet pull and blackout darkness should consult them.
    /// </summary>
    public static class EquipmentState
    {
        public const string SaveKey = "bf_equipment_v1";
        public const string WalletKey = MetaGears.PrefsKey;

        // Effect magnitudes (single source; EquipmentEffects reads these).
        public const float CatchRadiusBonusValue = 0.35f;
        public const float GearMagnetBonusValue = 1.5f;
        public const float DashCooldownMultValue = 0.70f;
        public const int HardHatShieldCharges = 2;

        /// <summary>Fired after any buy/equip/unequip/consume/wallet change.</summary>
        public static event Action Changed;

        [Serializable]
        class SaveData
        {
            public int version = 1;
            public List<string> owned = new List<string>();
            public string hat = "";
            public string gloves = "";
            public string boots = "";
            public string suit = "";
            public int empCount;
            public int repairCount;
        }

        static SaveData data;
        static bool loaded;

        // Reset statics when domain reload is disabled (Enter Play Mode
        // options), so a fresh play session re-reads PlayerPrefs.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            data = null;
            loaded = false;
            Changed = null;
        }

        // ---------- load / save ----------

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            data = new SaveData();
            string json = PlayerPrefs.GetString(SaveKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    SaveData parsed = JsonUtility.FromJson<SaveData>(json);
                    if (parsed != null) data = parsed;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Equipment save unreadable, starting fresh: " + e.Message);
                    data = new SaveData();
                }
            }
            if (data.owned == null) data.owned = new List<string>();
            // Drop unknown ids and equipped items that are not owned or
            // are in the wrong slot (catalog changes, hand-edited prefs).
            data.owned.RemoveAll(id => EquipmentCatalog.Get(id) == null
                                       || EquipmentCatalog.Get(id).IsConsumable);
            data.hat = ValidEquipped(data.hat, EquipmentSlot.Hat);
            data.gloves = ValidEquipped(data.gloves, EquipmentSlot.Gloves);
            data.boots = ValidEquipped(data.boots, EquipmentSlot.Boots);
            data.suit = ValidEquipped(data.suit, EquipmentSlot.Suit);
            data.empCount = Mathf.Clamp(data.empCount, 0, EquipmentCatalog.MaxConsumableStack);
            data.repairCount = Mathf.Clamp(data.repairCount, 0, EquipmentCatalog.MaxConsumableStack);
            ApplyDerivedPrefs();
        }

        static string ValidEquipped(string id, EquipmentSlot slot)
        {
            EquipmentItem item = EquipmentCatalog.Get(id);
            if (item == null || item.slot != slot || !data.owned.Contains(id)) return "";
            return id;
        }

        static void Save()
        {
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        static void Notify()
        {
            Save();
            ApplyDerivedPrefs();
            Action handler = Changed;
            if (handler != null) handler();
        }

        // ---------- wallet (canonical: MetaGears) ----------

        public static int GearsBalance
        {
            get { return MetaGears.Get(); }
        }

        public static void AddGears(int amount)
        {
            if (amount == 0) return;
            if (amount > 0) MetaGears.Add(amount);
            else MetaGears.Spend(-amount);
            NotifyWalletOnly();
        }

        public static bool SpendGears(int amount)
        {
            if (amount <= 0) return true;
            bool ok = MetaGears.Spend(amount);
            if (ok) NotifyWalletOnly();
            return ok;
        }

        static void NotifyWalletOnly()
        {
            EnsureLoaded();
            Action handler = Changed;
            if (handler != null) handler();
        }

        // ---------- ownership / equip ----------

        public static bool IsOwned(string id)
        {
            EnsureLoaded();
            EquipmentItem item = EquipmentCatalog.Get(id);
            if (item == null) return false;
            if (item.IsConsumable) return Count(id) > 0;
            return data.owned.Contains(id);
        }

        public static int Count(string id)
        {
            EnsureLoaded();
            if (id == EquipmentCatalog.EmpGrenadeId) return data.empCount;
            if (id == EquipmentCatalog.RepairKitId) return data.repairCount;
            return IsOwned(id) ? 1 : 0;
        }

        public static string EquippedId(EquipmentSlot slot)
        {
            EnsureLoaded();
            switch (slot)
            {
                case EquipmentSlot.Hat: return data.hat;
                case EquipmentSlot.Gloves: return data.gloves;
                case EquipmentSlot.Boots: return data.boots;
                case EquipmentSlot.Suit: return data.suit;
                default: return "";
            }
        }

        public static EquipmentItem EquippedItem(EquipmentSlot slot)
        {
            return EquipmentCatalog.Get(EquippedId(slot));
        }

        public static bool IsEquipped(string id)
        {
            EquipmentItem item = EquipmentCatalog.Get(id);
            if (item == null || item.IsConsumable) return false;
            return EquippedId(item.slot) == id;
        }

        /// <summary>
        /// Buy an item with Gears. Permanent gear is auto-equipped on buy
        /// (buying a sector counter between sectors means wearing it);
        /// the previously equipped item in that slot stays owned.
        /// Returns false with a player-facing reason in <paramref name="error"/>.
        /// </summary>
        public static bool TryBuy(string id, out string error)
        {
            EnsureLoaded();
            error = "";
            EquipmentItem item = EquipmentCatalog.Get(id);
            if (item == null) { error = "Unknown item."; return false; }
            if (item.IsConsumable)
            {
                if (Count(id) >= EquipmentCatalog.MaxConsumableStack)
                { error = "Already carrying the max (" + EquipmentCatalog.MaxConsumableStack + ")."; return false; }
            }
            else if (data.owned.Contains(id))
            { error = "Already owned."; return false; }

            if (!SpendGears(item.priceGears))
            { error = "Not enough Gears."; return false; }

            if (item.IsConsumable)
            {
                if (id == EquipmentCatalog.EmpGrenadeId) data.empCount++;
                else if (id == EquipmentCatalog.RepairKitId) data.repairCount++;
            }
            else
            {
                data.owned.Add(id);
                SetEquipped(item.slot, id);
            }
            Notify();
            return true;
        }

        public static bool Equip(string id)
        {
            EnsureLoaded();
            EquipmentItem item = EquipmentCatalog.Get(id);
            if (item == null || item.IsConsumable || !data.owned.Contains(id)) return false;
            if (EquippedId(item.slot) == id) return true;
            SetEquipped(item.slot, id);
            Notify();
            return true;
        }

        public static bool Unequip(EquipmentSlot slot)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(EquippedId(slot))) return false;
            SetEquipped(slot, "");
            Notify();
            return true;
        }

        static void SetEquipped(EquipmentSlot slot, string id)
        {
            switch (slot)
            {
                case EquipmentSlot.Hat: data.hat = id; break;
                case EquipmentSlot.Gloves: data.gloves = id; break;
                case EquipmentSlot.Boots: data.boots = id; break;
                case EquipmentSlot.Suit: data.suit = id; break;
            }
        }

        /// <summary>Spend one consumable. False (and no change) at zero.</summary>
        public static bool Consume(string id)
        {
            EnsureLoaded();
            if (id == EquipmentCatalog.EmpGrenadeId && data.empCount > 0) data.empCount--;
            else if (id == EquipmentCatalog.RepairKitId && data.repairCount > 0) data.repairCount--;
            else return false;
            Notify();
            return true;
        }

        // ---------- derived flags (read API for other systems) ----------

        public static bool ThermalSuitEquipped { get { return IsEquipped(EquipmentCatalog.ThermalSuitId); } }
        public static bool RadiationSuitEquipped { get { return IsEquipped(EquipmentCatalog.RadiationSuitId); } }
        public static bool IceCleatsEquipped { get { return IsEquipped(EquipmentCatalog.IceCleatsId); } }
        public static bool HeadlampEquipped { get { return IsEquipped(EquipmentCatalog.HeadlampId); } }
        public static bool MagnetProofBootsEquipped { get { return IsEquipped(EquipmentCatalog.MagnetProofBootsId); } }
        public static bool InsulatedGlovesEquipped { get { return IsEquipped(EquipmentCatalog.InsulatedGlovesId); } }
        public static bool HardHatEquipped { get { return IsEquipped(EquipmentCatalog.HardHatId); } }
        public static bool MagnetGlovesEquipped { get { return IsEquipped(EquipmentCatalog.MagnetGlovesId); } }
        public static bool DashBootsEquipped { get { return IsEquipped(EquipmentCatalog.DashBootsId); } }
        public static bool GearMagnetEquipped { get { return IsEquipped(EquipmentCatalog.GearMagnetId); } }
        public static bool DoubleJumpJetsEquipped { get { return IsEquipped(EquipmentCatalog.DoubleJumpJetsId); } }

        // Immunities / resistances, named for the sector runtime hooks.
        public static bool BurnImmune { get { return ThermalSuitEquipped; } }
        public static bool RadiationImmune { get { return RadiationSuitEquipped; } }
        /// <summary>Ice-box slow immunity (Ice Cleats). Sector ice-floor
        /// friction should also check IceCleatsEquipped directly.</summary>
        public static bool IceSlowImmune { get { return IceCleatsEquipped; } }
        /// <summary>Magnetic-box suit-disrupt immunity (Insulated Gloves).</summary>
        public static bool MagnetDisruptImmune { get { return InsulatedGlovesEquipped; } }
        /// <summary>Conveyor-belt drag resistance (Magnet-Proof Boots).</summary>
        public static bool ConveyorResist { get { return MagnetProofBootsEquipped; } }
        /// <summary>Magnetic pull on the player (Magnet-Proof Boots).</summary>
        public static bool MagnetPullResist { get { return MagnetProofBootsEquipped; } }
        /// <summary>Either magnetic defence; prefer the specific flags.</summary>
        public static bool MagnetImmune { get { return MagnetDisruptImmune || MagnetPullResist; } }

        public static float CatchRadiusBonus
        { get { return MagnetGlovesEquipped ? CatchRadiusBonusValue : 0f; } }
        public static float GearMagnetBonus
        { get { return GearMagnetEquipped ? GearMagnetBonusValue : 0f; } }
        public static float DashCooldownMult
        { get { return DashBootsEquipped ? DashCooldownMultValue : 1f; } }
        public static int ShieldChargesMax
        { get { return HardHatEquipped ? HardHatShieldCharges : 0; } }

        /// <summary>
        /// Mirror derived values into the shared PlayerPrefs keys other
        /// systems read. The dash multiplier goes to the equipment-only
        /// key (PlayerController multiplies it with the upgrades key),
        /// so it is always safe to write. Safe to call repeatedly.
        /// </summary>
        public static void ApplyDerivedPrefs()
        {
            EnsureLoaded();
            PlayerPrefs.SetFloat("bf_catch_radius_bonus", CatchRadiusBonus);
            PlayerPrefs.SetFloat("bf_gear_magnet_bonus", GearMagnetBonus);
            PlayerPrefs.SetFloat(PlayerController.DashMultEquipmentKey,
                                 DashCooldownMult);
            // Retired keys from the shared-dash-key era.
            PlayerPrefs.DeleteKey(PlayerController.LegacyDashMultKey);
            PlayerPrefs.DeleteKey("bf_equip_dash_written");
            PlayerPrefs.Save();
            // Grant-only, like Spring Soles: unequipping the Jets does
            // not revoke a double jump bought as an upgrade.
            if (DoubleJumpJetsEquipped)
                MovementUnlocks.DoubleJumpUnlocked = true;
        }

    }
}
