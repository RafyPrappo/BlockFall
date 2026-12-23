using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace BlockFall.Equipment
{
    /// <summary>
    /// Owned / equipped / consumable-count state for the equipment shop,
    /// persisted as JSON in PlayerPrefs "bf_equipment_v1", plus the Gears
    /// wallet and the derived effect flags other systems read.
    ///
    /// Cross-stream contract (this branch must compile standalone, so no
    /// direct references to the upgrades/sectors/movement streams):
    ///  - Wallet: PlayerPrefs int "bf_gears_meta" is the shared balance.
    ///    If a MetaGears type with static Get/Add/Spend exists after the
    ///    merge it is used via reflection instead, so a cached balance in
    ///    that class can never be overwritten by a direct prefs write.
    ///  - Derived prefs written on every equip change:
    ///      bf_catch_radius_bonus   float, world units (Magnet Gloves)
    ///      bf_gear_magnet_bonus    float, world units (Gear Magnet)
    ///      bf_dash_cooldown_mult   float (Dash Boots 0.70, else 1.0)
    ///      bf_unlock_doublejump    int 1 while Jets equipped; never
    ///                              cleared here, so a separately bought
    ///                              double-jump unlock is not revoked.
    ///    NOTE for the merge: if the upgrades stream also writes
    ///    bf_dash_cooldown_mult, the coordinator must combine the two
    ///    multipliers (final = upgrade * equipment) instead of letting
    ///    either writer overwrite the other.
    ///  - Static flags below (IceCleatsEquipped, MagnetPullResist, ...)
    ///    are the read API for sector runtime code: ice-floor friction,
    ///    conveyor/magnet pull and blackout darkness should consult them.
    /// </summary>
    public static class EquipmentState
    {
        public const string SaveKey = "bf_equipment_v1";
        public const string WalletKey = "bf_gears_meta";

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
            walletBridgeResolved = false;
            walletGet = walletAdd = walletSpend = null;
            movementBridgeResolved = false;
            movementDoubleJumpMember = null;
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

        // ---------- wallet ----------

        // Reflection bridge to the upgrades stream's MetaGears, if merged.
        static bool walletBridgeResolved;
        static MethodInfo walletGet, walletAdd, walletSpend;

        static void ResolveWalletBridge()
        {
            if (walletBridgeResolved) return;
            walletBridgeResolved = true;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t = null;
                    foreach (Type candidate in asm.GetTypes())
                        if (candidate.Name == "MetaGears") { t = candidate; break; }
                    if (t == null) continue;
                    walletGet = t.GetMethod("Get", BindingFlags.Public | BindingFlags.Static,
                        null, Type.EmptyTypes, null);
                    walletAdd = t.GetMethod("Add", BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(int) }, null);
                    walletSpend = t.GetMethod("Spend", BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(int) }, null);
                    if (walletGet != null && walletSpend != null) return;
                    walletGet = walletAdd = walletSpend = null;
                }
            }
            catch (Exception)
            {
                // Any reflection failure falls back to the prefs wallet.
                walletGet = walletAdd = walletSpend = null;
            }
        }

        public static int GearsBalance
        {
            get
            {
                ResolveWalletBridge();
                if (walletGet != null)
                {
                    try { return Mathf.Max(0, (int)walletGet.Invoke(null, null)); }
                    catch (Exception) { /* fall through to prefs */ }
                }
                return Mathf.Max(0, PlayerPrefs.GetInt(WalletKey, 0));
            }
        }

        public static void AddGears(int amount)
        {
            if (amount == 0) return;
            ResolveWalletBridge();
            if (walletAdd != null)
            {
                try { walletAdd.Invoke(null, new object[] { amount }); NotifyWalletOnly(); return; }
                catch (Exception) { /* fall through to prefs */ }
            }
            PlayerPrefs.SetInt(WalletKey, Mathf.Max(0, GearsBalance + amount));
            PlayerPrefs.Save();
            NotifyWalletOnly();
        }

        public static bool SpendGears(int amount)
        {
            if (amount <= 0) return true;
            ResolveWalletBridge();
            if (walletSpend != null)
            {
                try
                {
                    object result = walletSpend.Invoke(null, new object[] { amount });
                    bool ok = result is bool && (bool)result;
                    if (ok) NotifyWalletOnly();
                    return ok;
                }
                catch (Exception) { /* fall through to prefs */ }
            }
            int balance = GearsBalance;
            if (balance < amount) return false;
            PlayerPrefs.SetInt(WalletKey, balance - amount);
            PlayerPrefs.Save();
            NotifyWalletOnly();
            return true;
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
        /// streams read, and poke MovementUnlocks.DoubleJumpUnlocked via
        /// reflection when that type exists. Safe to call repeatedly.
        /// </summary>
        public static void ApplyDerivedPrefs()
        {
            EnsureLoaded();
            PlayerPrefs.SetFloat("bf_catch_radius_bonus", CatchRadiusBonus);
            PlayerPrefs.SetFloat("bf_gear_magnet_bonus", GearMagnetBonus);
            // Only touch the shared dash key once Dash Boots have actually
            // been equipped, so a value written by the upgrades stream is
            // never wiped by merely loading equipment state. Unequipping
            // after that reverts it to 1.0 (see merge note above).
            if (DashBootsEquipped)
            {
                PlayerPrefs.SetFloat("bf_dash_cooldown_mult", DashCooldownMult);
                PlayerPrefs.SetInt("bf_equip_dash_written", 1);
            }
            else if (PlayerPrefs.GetInt("bf_equip_dash_written", 0) == 1)
            {
                PlayerPrefs.SetFloat("bf_dash_cooldown_mult", 1f);
                PlayerPrefs.SetInt("bf_equip_dash_written", 0);
            }
            if (DoubleJumpJetsEquipped)
                PlayerPrefs.SetInt("bf_unlock_doublejump", 1);
            PlayerPrefs.Save();
            if (DoubleJumpJetsEquipped) TrySetMovementDoubleJump();
        }

        static bool movementBridgeResolved;
        static MemberInfo movementDoubleJumpMember;

        static void TrySetMovementDoubleJump()
        {
            try
            {
                if (!movementBridgeResolved)
                {
                    movementBridgeResolved = true;
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        foreach (Type t in asm.GetTypes())
                        {
                            if (t.Name != "MovementUnlocks") continue;
                            movementDoubleJumpMember =
                                (MemberInfo)t.GetProperty("DoubleJumpUnlocked",
                                    BindingFlags.Public | BindingFlags.Static)
                                ?? t.GetField("DoubleJumpUnlocked",
                                    BindingFlags.Public | BindingFlags.Static);
                            if (movementDoubleJumpMember != null) break;
                        }
                        if (movementDoubleJumpMember != null) break;
                    }
                }
                PropertyInfo prop = movementDoubleJumpMember as PropertyInfo;
                if (prop != null && prop.CanWrite) prop.SetValue(null, true, null);
                FieldInfo field = movementDoubleJumpMember as FieldInfo;
                if (field != null) field.SetValue(null, true);
            }
            catch (Exception)
            {
                // Prefs key above is the contract; reflection is a bonus.
            }
        }
    }
}
