using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlockFall.Upgrades
{
    /// <summary>One permanent upgrade: identity, shop copy, per-level
    /// costs and per-level effect text. Levels are 1..MaxLevel;
    /// level 0 means not owned.</summary>
    public sealed class UpgradeDef
    {
        public readonly string id;
        public readonly string displayName;
        public readonly string tagline;
        public readonly int[] costs;          // costs[level - 1] buys that level
        public readonly string[] effectText;  // effectText[level - 1]

        public UpgradeDef(string id, string displayName, string tagline,
                          int[] costs, string[] effectText)
        {
            this.id = id;
            this.displayName = displayName;
            this.tagline = tagline;
            this.costs = costs;
            this.effectText = effectText;
        }

        public int MaxLevel { get { return costs.Length; } }
    }

    /// <summary>
    /// The permanent-upgrade catalogue plus owned-level persistence.
    ///
    /// Owned levels live as JSON in PlayerPrefs key "bf_upgrades_v1"
    /// (parallel id/level arrays — JsonUtility cannot do dictionaries).
    /// Buying spends MetaGears, saves, then asks UpgradeApplier to
    /// re-apply so a mid-run purchase (shop between sectors) takes
    /// effect immediately. Unknown ids in the save are ignored, so
    /// removing/renaming an upgrade later cannot corrupt the rest.
    ///
    /// Effect numbers themselves live in UpgradeApplier (single place
    /// that touches gameplay); the effectText here must match it.
    /// </summary>
    public static class UpgradeCatalog
    {
        public const string PrefsKey = "bf_upgrades_v1";

        // Stable ids — never rename once shipped, saves key off these.
        public const string HardHatShield = "hard_hat_shield";
        public const string MagnetGloves = "magnet_gloves";
        public const string DashCooldown = "dash_cooldown";
        public const string CompanionDodge = "companion_dodge";
        public const string GearMagnet = "gear_magnet";
        public const string DoubleJump = "double_jump";
        public const string ExtraHeart = "extra_heart";
        public const string ComboKeeper = "combo_keeper";

        static readonly UpgradeDef[] Defs =
        {
            new UpgradeDef(HardHatShield, "HARD HAT SHIELD",
                "The hat takes the hit, not you.",
                new[] { 80, 200, 400 },
                new[]
                {
                    "Block 1 damaging box per stage.",
                    "Block 2 damaging boxes per stage.",
                    "Block 3 damaging boxes per stage.",
                }),
            new UpgradeDef(MagnetGloves, "MAGNET GLOVES",
                "Boxes lean toward your hands.",
                new[] { 40, 100, 220 },
                new[]
                {
                    "Catch reach +0.30.",
                    "Catch reach +0.60.",
                    "Catch reach +0.95.",
                }),
            new UpgradeDef(DashCooldown, "OILED BOOTS",
                "Dash again sooner.",
                new[] { 40, 90, 180 },
                new[]
                {
                    "Dash cooldown -15%.",
                    "Dash cooldown -30%.",
                    "Dash cooldown -45%.",
                }),
            new UpgradeDef(CompanionDodge, "AUTO-DODGE",
                "Rusty and Bolts sidestep trouble.",
                new[] { 50, 120, 240 },
                new[]
                {
                    "Companions dodge 25% of launched boxes.",
                    "Companions dodge 45% of launched boxes.",
                    "Companions dodge 65% of launched boxes.",
                }),
            new UpgradeDef(GearMagnet, "GEAR MAGNET",
                "Loose gears find their way to you.",
                new[] { 50, 120, 260 },
                new[]
                {
                    "+15% bonus Gears during a run.",
                    "+30% bonus Gears during a run.",
                    "+50% bonus Gears during a run.",
                }),
            new UpgradeDef(DoubleJump, "SPRING SOLES",
                "One jump was never enough.",
                new[] { 150, 260, 420 },
                new[]
                {
                    "Unlock double jump.",
                    "Double jump +15% power.",
                    "Double jump +30% power.",
                }),
            new UpgradeDef(ExtraHeart, "EXTRA HEART",
                "More shift in you.",
                new[] { 60, 140, 300 },
                new[]
                {
                    "+2 max HP.",
                    "+4 max HP.",
                    "+6 max HP.",
                }),
            new UpgradeDef(ComboKeeper, "COMBO KEEPER",
                "Keep the streak breathing.",
                new[] { 40, 100, 220 },
                new[]
                {
                    "Combo window +1s.",
                    "Combo window +2s.",
                    "Combo window +3s.",
                }),
        };

        public static IReadOnlyList<UpgradeDef> All { get { return Defs; } }

        public static UpgradeDef GetDef(string id)
        {
            for (int i = 0; i < Defs.Length; i++)
                if (Defs[i].id == id) return Defs[i];
            return null;
        }

        // ---------- owned levels ----------

        [Serializable]
        class SaveData
        {
            public string[] ids;
            public int[] levels;
        }

        static Dictionary<string, int> owned; // lazily loaded

        static Dictionary<string, int> Owned
        {
            get
            {
                if (owned == null) Load();
                return owned;
            }
        }

        static void Load()
        {
            owned = new Dictionary<string, int>();
            string json = PlayerPrefs.GetString(PrefsKey, "");
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                SaveData data = JsonUtility.FromJson<SaveData>(json);
                if (data == null || data.ids == null || data.levels == null) return;
                int n = Mathf.Min(data.ids.Length, data.levels.Length);
                for (int i = 0; i < n; i++)
                {
                    UpgradeDef def = GetDef(data.ids[i]);
                    if (def == null) continue; // retired upgrade: drop it
                    owned[def.id] = Mathf.Clamp(data.levels[i], 0, def.MaxLevel);
                }
            }
            catch (Exception)
            {
                // Corrupt save: start clean rather than crash the shop.
                owned.Clear();
            }
        }

        static void Save()
        {
            SaveData data = new SaveData
            {
                ids = new string[Owned.Count],
                levels = new int[Owned.Count],
            };
            int i = 0;
            foreach (KeyValuePair<string, int> pair in Owned)
            {
                data.ids[i] = pair.Key;
                data.levels[i] = pair.Value;
                i++;
            }
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        /// <summary>Owned level of an upgrade, 0 = not owned.</summary>
        public static int LevelOf(string id)
        {
            int level;
            return Owned.TryGetValue(id, out level) ? level : 0;
        }

        /// <summary>Cost of the next level, or -1 when maxed/unknown.</summary>
        public static int NextCost(string id)
        {
            UpgradeDef def = GetDef(id);
            if (def == null) return -1;
            int level = LevelOf(id);
            return level >= def.MaxLevel ? -1 : def.costs[level];
        }

        public static bool CanAffordNext(string id)
        {
            int cost = NextCost(id);
            return cost >= 0 && MetaGears.Get() >= cost;
        }

        /// <summary>
        /// Buy the next level: spend meta Gears, persist, re-apply
        /// effects live. Returns false if maxed or unaffordable.
        /// </summary>
        public static bool TryBuy(string id)
        {
            UpgradeDef def = GetDef(id);
            if (def == null) return false;
            int cost = NextCost(id);
            if (cost < 0) return false;
            if (!MetaGears.Spend(cost)) return false;
            Owned[id] = LevelOf(id) + 1;
            Save();
            if (UpgradeApplier.Instance != null)
                UpgradeApplier.Instance.ApplyAll();
            return true;
        }

        /// <summary>Forget cached levels (tests / save wipes). The
        /// PlayerPrefs entry itself is left alone.</summary>
        public static void ReloadFromPrefs()
        {
            owned = null;
        }
    }
}
