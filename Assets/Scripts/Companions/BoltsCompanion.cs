using UnityEngine;

namespace BlockFall.Companions
{
    /// <summary>
    /// Bolts — right companion (x = +6.55, behind the RightZone pad).
    /// Recycles hazard boxes for Gears. Boxy, teal, tougher than Rusty
    /// because hazards are his whole job.
    /// Needs BoltsVisualBuilder + CompanionAnimator on the same object
    /// (BlockFallSetup adds all three).
    /// </summary>
    [RequireComponent(typeof(BoltsVisualBuilder))]
    public class BoltsCompanion : CompanionBase
    {
        public override CompanionSide Side { get { return CompanionSide.Right; } }
        public override string DisplayName { get { return "BOLTS"; } }
        protected override int MaxHealthValue { get { return 14; } }
    }
}
