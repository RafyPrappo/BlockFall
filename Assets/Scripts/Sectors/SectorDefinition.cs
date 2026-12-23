using BlockFall.Boxes;
using UnityEngine;

namespace BlockFall.Sectors
{
    /// <summary>What finishing a sector asks of the player.</summary>
    public enum SectorGoalKind
    {
        Score,      // reach goalValue Score
        Survive,    // stay alive goalValue seconds
        Deliveries, // land goalValue correct-zone deliveries
    }

    /// <summary>The environmental twist SectorRuntime switches on.</summary>
    public enum SectorHazardKind
    {
        None,       // Sector 1: plain warehouse, learn the loop
        IceFloor,   // Sector 2: slippery floor, ice boxes common
        Furnace,    // Sector 3: conveyor floor + telegraphed fire vents
        Magnetic,   // Sector 4: falling boxes curve toward magnet points
        Blackout,   // Sector 5: dark depot, spotlight cones, bright telegraphs
    }

    /// <summary>
    /// One campaign sector as data. Assets are OPTIONAL: SectorCatalog
    /// builds the five shipped sectors in code when no asset is found
    /// under Resources/Sectors, so the campaign works with zero editor
    /// setup. Create assets via BlockFall > Sector Definition only to
    /// override tuning; field defaults here mirror Sector 1.
    ///
    /// Geometry note: every shipped sector keeps the settled drop
    /// zone, 11 columns x 0.95 = 10.45 units (playfieldColumns
    /// defaults to 11 and the catalog sets 11 for all five). The field
    /// exists so a later sector can go wider via catalog data alone,
    /// but wider than 11 also needs the delivery zones/companions
    /// (fixed at x = +/-6.6 / +/-6.85) moved outward first — see
    /// docs/EXPANSION.md.
    /// </summary>
    [CreateAssetMenu(fileName = "SectorDefinition",
                     menuName = "BlockFall/Sector Definition")]
    public class SectorDefinition : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("1-based campaign order. Unlocks and stars key off this.")]
        public int sectorId = 1;
        public string displayName = "Warehouse";
        [TextArea(2, 3)]
        public string tagline = "The regular shift. Learn the ropes.";
        [TextArea(2, 3)]
        public string hazardDescription = "No tricks. Just falling boxes.";

        [Header("Goal")]
        public SectorGoalKind goalKind = SectorGoalKind.Score;
        [Tooltip("Score points, seconds, or deliveries, per goalKind.")]
        public int goalValue = 1050; // mirrors Sector 1 (was 300)
        [Tooltip("Finish at or under this time for a star (0 = ignore).")]
        public float parSeconds = 525f; // mirrors Sector 1 (was 150)

        [Header("Hazard")]
        public SectorHazardKind hazard = SectorHazardKind.None;
        [Tooltip("Box type converted into more often (weight-up). " +
                 "Ignored when featuredConversion is 0.")]
        public BoxType featuredType = BoxType.Ice;
        [Range(0f, 1f)]
        [Tooltip("Chance a released hazard box becomes featuredType.")]
        public float featuredConversion = 0f;

        [Header("Difficulty (applied over GameManager defaults)")]
        [Tooltip("Multiplier on spawn intervals. Below 1 = faster drops.")]
        public float spawnIntervalScale = 1f;
        [Tooltip("Added to GameManager hazard weights (clamped 0..0.8).")]
        public float hazardWeightDelta = 0f;

        [Header("Look")]
        [Tooltip("Tint washed over the warehouse background layer.")]
        public Color paletteTint = new Color(1f, 0.85f, 0.60f, 0.08f);
        [Tooltip("Accent for sector cards, goal pill and props.")]
        public Color accent = new Color(1f, 0.62f, 0.16f);

        [Header("Layout")]
        [Tooltip("Drop-zone columns for this sector (x 0.95 units each). " +
                 "11 = the settled 10.45-wide base every shipped sector " +
                 "uses. Applied by SectorSession before the scene loads.")]
        public int playfieldColumns = 11;

        [Header("Reward")]
        [Tooltip("Meta Gears clear bonus on first clear, plus 5 per " +
                 "star. Replays pay a smaller amount. Run earnings " +
                 "bank separately via UpgradeApplier.")]
        public int gearsReward = 20;

        /// <summary>Short goal line for cards and the goal pill.</summary>
        public string GoalText
        {
            get
            {
                switch (goalKind)
                {
                    case SectorGoalKind.Survive:
                        return "Survive " + goalValue + "s";
                    case SectorGoalKind.Deliveries:
                        return "Deliver " + goalValue + " boxes";
                    default:
                        return "Score " + goalValue;
                }
            }
        }
    }
}
