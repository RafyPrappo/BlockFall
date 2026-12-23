using UnityEngine;

namespace BlockFall.Companions
{
    /// <summary>
    /// Rusty — left companion (x = -6.85, behind the LeftZone pad).
    /// Takes useful boxes for Score. Round, rusty-orange, friendly;
    /// hazards hurt him, so protect him from launched boxes.
    /// Needs RustyVisualBuilder + CompanionAnimator on the same object
    /// (BlockFallSetup adds all three).
    /// </summary>
    [RequireComponent(typeof(RustyVisualBuilder))]
    public class RustyCompanion : CompanionBase
    {
        public override CompanionSide Side { get { return CompanionSide.Left; } }
        public override string DisplayName { get { return "RUSTY"; } }
        protected override int MaxHealthValue { get { return 12; } }
    }
}
