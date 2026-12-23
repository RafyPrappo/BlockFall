using System.Collections.Generic;
using BlockFall.Boxes;
using BlockFall.Equipment;
using UnityEngine;

namespace BlockFall.Sectors
{
    /// <summary>
    /// The five campaign sectors. Built-in definitions are created in
    /// code so the campaign runs with no assets and no editor setup;
    /// if a SectorDefinition asset exists at
    /// Resources/Sectors/Sector1..Sector5 it overrides the built-in
    /// with the same sectorId (designer tuning path). Missing or
    /// malformed assets degrade to the built-ins, never to a crash.
    /// </summary>
    public static class SectorCatalog
    {
        public const int SectorCount = 5;

        static List<SectorDefinition> cached;

        /// <summary>All sectors in campaign order (ids 1..5).</summary>
        public static IReadOnlyList<SectorDefinition> All
        {
            get
            {
                if (cached == null) cached = Build();
                return cached;
            }
        }

        /// <summary>Sector by 1-based id; clamps into range, never null.</summary>
        public static SectorDefinition Get(int sectorId)
        {
            IReadOnlyList<SectorDefinition> all = All;
            int index = Mathf.Clamp(sectorId, 1, all.Count) - 1;
            return all[index];
        }

        static List<SectorDefinition> Build()
        {
            var list = new List<SectorDefinition>(SectorCount);
            for (int id = 1; id <= SectorCount; id++)
            {
                SectorDefinition def = null;
                try
                {
                    def = Resources.Load<SectorDefinition>(
                        "Sectors/Sector" + id);
                }
                catch (System.Exception)
                {
                    def = null; // fall through to the built-in
                }
                if (def == null) def = BuiltIn(id);
                def.sectorId = id; // order is the catalog's, not the asset's
                // Assets saved before playfieldColumns existed may
                // deserialize it as 0; that means the base width.
                if (def.playfieldColumns <= 0)
                    def.playfieldColumns = PlayfieldWidthConfig.BaseColumns;
                list.Add(def);
            }
            return list;
        }

        static SectorDefinition BuiltIn(int id)
        {
            var def = ScriptableObject.CreateInstance<SectorDefinition>();
            def.name = "Sector" + id + " (built-in)";
            switch (id)
            {
                case 1:
                    def.displayName = "Warehouse";
                    def.tagline = "The regular shift. Learn the ropes.";
                    def.hazardDescription =
                        "No tricks. Useful boxes to Rusty (left), " +
                        "hazards to Bolts (right).";
                    def.goalKind = SectorGoalKind.Score;
                    def.goalValue = 1050;   // was 300 (3.5x)
                    def.parSeconds = 525f;  // was 150 (scaled with goal)
                    def.hazard = SectorHazardKind.None;
                    def.featuredConversion = 0f;
                    def.spawnIntervalScale = 1f;
                    def.hazardWeightDelta = 0f;
                    def.paletteTint = new Color(1f, 0.85f, 0.60f, 0.08f);
                    def.accent = new Color(1f, 0.62f, 0.16f);
                    def.gearsReward = 20;
                    break;

                case 2:
                    def.displayName = "Cold Storage";
                    def.tagline = "Mind the floor. It minds you back.";
                    def.hazardDescription =
                        "Ice floor: you slide when you stop and drift " +
                        "when you start. Ice boxes fall far more often.";
                    def.goalKind = SectorGoalKind.Deliveries;
                    def.goalValue = 42;     // was 14 (3x)
                    def.parSeconds = 540f;  // was 180 (scaled with goal)
                    def.hazard = SectorHazardKind.IceFloor;
                    def.featuredType = BoxType.Ice;
                    def.featuredConversion = 0.45f;
                    def.spawnIntervalScale = 0.95f;
                    def.hazardWeightDelta = 0.05f;
                    def.paletteTint = new Color(0.55f, 0.80f, 1f, 0.16f);
                    def.accent = new Color(0.45f, 0.80f, 1f);
                    def.gearsReward = 30;
                    break;

                case 3:
                    def.displayName = "Furnace Line";
                    def.tagline = "The floor has somewhere to be.";
                    def.hazardDescription =
                        "Conveyor belts drag you and lone floor boxes " +
                        "toward the delivery zones. Floor vents glow, " +
                        "then blast flame: do not stand on one.";
                    def.goalKind = SectorGoalKind.Survive;
                    def.goalValue = 360;    // was 120s survive (3x)
                    def.parSeconds = 0f; // survival IS the clock here
                    def.hazard = SectorHazardKind.Furnace;
                    def.featuredType = BoxType.Fire;
                    def.featuredConversion = 0.40f;
                    def.spawnIntervalScale = 0.90f;
                    def.hazardWeightDelta = 0.08f;
                    def.paletteTint = new Color(1f, 0.45f, 0.20f, 0.14f);
                    def.accent = new Color(1f, 0.45f, 0.20f);
                    def.gearsReward = 40;
                    break;

                case 4:
                    def.displayName = "Magnetic Bay";
                    def.tagline = "Straight lines are a rumour here.";
                    def.hazardDescription =
                        "Wall magnets bend falling boxes sideways as " +
                        "they drop. Watch the curve, not the column. " +
                        "Magnetic boxes fall far more often.";
                    def.goalKind = SectorGoalKind.Score;
                    def.goalValue = 1750;   // was 500 (3.5x)
                    def.parSeconds = 735f;  // was 210 (scaled with goal)
                    def.hazard = SectorHazardKind.Magnetic;
                    def.featuredType = BoxType.Magnetic;
                    def.featuredConversion = 0.45f;
                    def.spawnIntervalScale = 0.88f;
                    def.hazardWeightDelta = 0.10f;
                    def.paletteTint = new Color(0.65f, 0.45f, 1f, 0.14f);
                    def.accent = new Color(0.70f, 0.50f, 1f);
                    def.gearsReward = 50;
                    break;

                default: // 5
                    def.displayName = "Blackout Depot";
                    def.tagline = "The Optimizer turned the lights off.";
                    def.hazardDescription =
                        "Near darkness. Drone spotlights sweep the " +
                        "floor and drop telegraphs burn extra bright. " +
                        "Trust the glow.";
                    def.goalKind = SectorGoalKind.Deliveries;
                    def.goalValue = 48;     // was 16 (3x)
                    def.parSeconds = 630f;  // was 210 (scaled with goal)
                    def.hazard = SectorHazardKind.Blackout;
                    def.featuredType = BoxType.Radiation;
                    def.featuredConversion = 0.25f;
                    def.spawnIntervalScale = 0.85f;
                    def.hazardWeightDelta = 0.12f;
                    def.paletteTint = new Color(0.10f, 0.15f, 0.35f, 0.20f);
                    def.accent = new Color(1f, 0.85f, 0.35f);
                    def.gearsReward = 75;
                    break;
            }
            // First expansion pass: every sector stays at the settled
            // base width. Widening a later sector is a catalog change
            // here plus moving the fixed delivery zones/companions.
            def.playfieldColumns = PlayfieldWidthConfig.BaseColumns;
            return def;
        }
    }
}
