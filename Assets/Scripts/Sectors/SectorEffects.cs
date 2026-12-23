using BlockFall.Boxes;

namespace BlockFall.Sectors
{
    /// <summary>
    /// Live flags describing the current sector's environmental rules,
    /// set by SectorRuntime at run start and cleared on teardown.
    /// Other streams should READ these instead of re-deriving sector
    /// state (e.g. audio can chill its mix when IceFloor is on, the
    /// drone can brighten its telegraph when Blackout is on).
    /// </summary>
    public static class SectorEffects
    {
        public static SectorHazardKind ActiveHazard { get; internal set; }
        public static bool IceFloor
        {
            get { return ActiveHazard == SectorHazardKind.IceFloor; }
        }
        public static bool ConveyorFloor
        {
            get { return ActiveHazard == SectorHazardKind.Furnace; }
        }
        public static bool MagneticPull
        {
            get { return ActiveHazard == SectorHazardKind.Magnetic; }
        }
        public static bool Blackout
        {
            get { return ActiveHazard == SectorHazardKind.Blackout; }
        }

        /// <summary>Box type being weight-boosted this run, if any.</summary>
        public static BoxType FeaturedType { get; internal set; }
        public static float FeaturedConversion { get; internal set; }
        public static bool ConvertFromHazardsOnly { get; internal set; }

        internal static void Clear()
        {
            ActiveHazard = SectorHazardKind.None;
            FeaturedConversion = 0f;
            ConvertFromHazardsOnly = true;
        }
    }
}
