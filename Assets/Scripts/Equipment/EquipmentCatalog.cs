using System.Collections.Generic;
using UnityEngine;

namespace BlockFall.Equipment
{
    /// <summary>Equip slots. One permanent item per Hat/Gloves/Boots/Suit;
    /// Consumable items stack in the quick slots instead of equipping.</summary>
    public enum EquipmentSlot
    {
        Hat,
        Gloves,
        Boots,
        Suit,
        Consumable,
    }

    /// <summary>One shop item. Immutable catalog data; ownership, equipped
    /// state and consumable counts live in <see cref="EquipmentState"/>.</summary>
    public sealed class EquipmentItem
    {
        public readonly string id;
        public readonly string displayName;
        public readonly EquipmentSlot slot;
        public readonly int priceGears;
        public readonly string description;
        /// <summary>Where it earns its keep, e.g. "Cold Storage sector".
        /// Shown on the shop card so buying ahead of a sector is informed.</summary>
        public readonly string stageHint;
        /// <summary>Two-letter tag used as the slot icon (the built-in font
        /// has no reliable glyph icons; text tags always render).</summary>
        public readonly string iconTag;
        /// <summary>Card stripe / preview-figure colour for this item.</summary>
        public readonly Color accent;

        public bool IsConsumable { get { return slot == EquipmentSlot.Consumable; } }

        public EquipmentItem(string id, string displayName, EquipmentSlot slot,
            int priceGears, string description, string stageHint,
            string iconTag, Color accent)
        {
            this.id = id;
            this.displayName = displayName;
            this.slot = slot;
            this.priceGears = priceGears;
            this.description = description;
            this.stageHint = stageHint;
            this.iconTag = iconTag;
            this.accent = accent;
        }
    }

    /// <summary>
    /// The equipment shop catalog (Alien Shooter style: buy permanent gear
    /// that counters specific sector hazards, plus stackable consumables).
    ///
    /// Pricing is balanced against roughly 50 Gears per run and 20-75
    /// Gears per sector clear: consumables 40-60 (about one run each),
    /// permanents 150-450 (a few runs for a counter, a long save for the
    /// Double Jump Jets). Effects are wired in EquipmentEffects /
    /// EquipmentState; this file is data only, so it is EditMode-testable.
    /// </summary>
    public static class EquipmentCatalog
    {
        // Item ids (stable: they are persisted in bf_equipment_v1).
        public const string ThermalSuitId = "thermal_suit";
        public const string RadiationSuitId = "radiation_suit";
        public const string IceCleatsId = "ice_cleats";
        public const string HeadlampId = "headlamp";
        public const string MagnetProofBootsId = "magnet_proof_boots";
        public const string InsulatedGlovesId = "insulated_gloves";
        public const string HardHatId = "reinforced_hard_hat";
        public const string MagnetGlovesId = "magnet_gloves";
        public const string DashBootsId = "dash_boots";
        public const string GearMagnetId = "gear_magnet";
        public const string DoubleJumpJetsId = "double_jump_jets";
        public const string EmpGrenadeId = "emp_grenade";
        public const string RepairKitId = "companion_repair_kit";

        /// <summary>Max stack per consumable, so EMPs cannot be hoarded
        /// into a trivial boss/sector skip.</summary>
        public const int MaxConsumableStack = 5;

        static readonly EquipmentItem[] Items =
        {
            // ---- Suit ----
            new EquipmentItem(ThermalSuitId, "Thermal Suit", EquipmentSlot.Suit, 280,
                "Fire boxes cannot set you burning.",
                "Furnace / fire-heavy sectors", "SU",
                new Color(0.92f, 0.36f, 0.14f)),
            new EquipmentItem(RadiationSuitId, "Radiation Suit", EquipmentSlot.Suit, 320,
                "Radiation boxes deal no damage and no slow.",
                "Radiation sectors", "SU",
                new Color(0.55f, 0.85f, 0.25f)),
            new EquipmentItem(GearMagnetId, "Gear Magnet", EquipmentSlot.Suit, 180,
                "Wider pickup/bonus radius, easier deliveries.",
                "Any sector", "SU",
                new Color(0.95f, 0.75f, 0.20f)),

            // ---- Boots ----
            new EquipmentItem(IceCleatsId, "Ice Cleats", EquipmentSlot.Boots, 180,
                "Full grip on ice floors; ice boxes cannot slow you.",
                "Cold Storage sector", "BT",
                new Color(0.55f, 0.85f, 0.95f)),
            new EquipmentItem(MagnetProofBootsId, "Magnet-Proof Boots", EquipmentSlot.Boots, 220,
                "Conveyors and magnetic pull barely move you.",
                "Conveyor / magnetic sectors", "BT",
                new Color(0.65f, 0.45f, 0.95f)),
            new EquipmentItem(DashBootsId, "Dash Boots", EquipmentSlot.Boots, 200,
                "Dash recharges 30% faster.",
                "Any sector", "BT",
                new Color(0.30f, 0.65f, 1.00f)),
            new EquipmentItem(DoubleJumpJetsId, "Double Jump Jets", EquipmentSlot.Boots, 450,
                "Jump again in mid-air.",
                "Any sector", "BT",
                new Color(1.00f, 0.62f, 0.16f)),

            // ---- Hat ----
            new EquipmentItem(HeadlampId, "Headlamp", EquipmentSlot.Hat, 150,
                "Lights the floor around you in the dark.",
                "Blackout sectors", "HT",
                new Color(1.00f, 0.90f, 0.45f)),
            new EquipmentItem(HardHatId, "Reinforced Hard Hat", EquipmentSlot.Hat, 240,
                "2 shield charges per run. A charge breaks a falling box that would hit you.",
                "Heavy / hazard sectors", "HT",
                new Color(1.00f, 0.78f, 0.10f)),

            // ---- Gloves ----
            new EquipmentItem(InsulatedGlovesId, "Insulated Gloves", EquipmentSlot.Gloves, 200,
                "Magnetic boxes cannot disrupt your suit; catch them safely.",
                "Magnetic sectors", "GL",
                new Color(0.45f, 0.30f, 0.85f)),
            new EquipmentItem(MagnetGlovesId, "Magnet Gloves", EquipmentSlot.Gloves, 160,
                "Catch boxes from noticeably further away.",
                "Any sector", "GL",
                new Color(0.85f, 0.30f, 0.55f)),

            // ---- Consumables ----
            new EquipmentItem(EmpGrenadeId, "EMP Grenade", EquipmentSlot.Consumable, 60,
                "One use [Q]: fries every falling box on screen.",
                "Panic button, any sector", "USE",
                new Color(0.35f, 0.90f, 0.95f)),
            new EquipmentItem(RepairKitId, "Companion Repair Kit", EquipmentSlot.Consumable, 40,
                "One use [G]: instantly reboots Rusty and Bolts if either is offline.",
                "Any sector", "USE",
                new Color(0.40f, 0.90f, 0.50f)),
        };

        static Dictionary<string, EquipmentItem> byId;

        public static IReadOnlyList<EquipmentItem> All { get { return Items; } }

        public static EquipmentItem Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (byId == null)
            {
                byId = new Dictionary<string, EquipmentItem>();
                foreach (EquipmentItem item in Items) byId[item.id] = item;
            }
            EquipmentItem found;
            return byId.TryGetValue(id, out found) ? found : null;
        }

        public static List<EquipmentItem> ForSlot(EquipmentSlot slot)
        {
            List<EquipmentItem> result = new List<EquipmentItem>();
            foreach (EquipmentItem item in Items)
                if (item.slot == slot) result.Add(item);
            return result;
        }

        public static string SlotLabel(EquipmentSlot slot)
        {
            switch (slot)
            {
                case EquipmentSlot.Hat: return "HAT";
                case EquipmentSlot.Gloves: return "GLOVES";
                case EquipmentSlot.Boots: return "BOOTS";
                case EquipmentSlot.Suit: return "SUIT";
                default: return "USE";
            }
        }
    }
}
