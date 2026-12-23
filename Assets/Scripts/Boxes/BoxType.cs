namespace BlockFall.Boxes
{
    /// <summary>
    /// Box types from the design doc, with their gameplay data in one place.
    /// Visuals live in BoxVisualBuilder; falling motion in BoxFallAnimator.
    /// Numbers are the doc's starting values — tune for balance later.
    /// </summary>
    public enum BoxType
    {
        Useful,     // cardboard, deliver to Rusty for Score
        Light,      // yellow, easy headbutt break
        Medium,     // teal, standard
        HeavyIron,  // dark gray, 3 damage, headbutt hurts, stun on catch
        Fire,       // red, burn damage over time when carried
        Ice,        // pale cyan, slows movement
        Radiation,  // hazard stripes, damage + slow
        Magnetic,   // purple, disrupts suit, attracts Heavy Iron
    }

    public enum HeadbuttResult
    {
        LaunchOnly,     // just launches the block
        Break,          // block breaks
        LaunchAndHurt,  // launches but damages the player (Heavy Iron)
    }

    public enum CatchEffect
    {
        None,
        Score,          // deliver for score
        Gears,          // recycle for gears
        Stun,           // Heavy Iron stuns on catch
        BurnOverTime,   // Fire
        Slow,           // Ice
        DamageAndSlow,  // Radiation
        Disrupt,        // Magnetic: suit disruption / attracts Heavy Iron
    }

    public struct BoxTypeData
    {
        public BoxType type;
        public string displayName;
        public int fallingDamage;       // damage when it lands on the player
        public HeadbuttResult headbutt;
        public int headbuttSelfDamage;  // damage the player takes for headbutting it
        public CatchEffect catchEffect;
        public bool isHazard;           // true = recycle to Bolts for Gears
        public int scoreValue;          // score when delivered (Useful)
        public int gearValue;           // gears when recycled (hazards)
    }

    public static class BoxTypes
    {
        public static BoxTypeData Get(BoxType type)
        {
            switch (type)
            {
                case BoxType.Useful:
                    return new BoxTypeData { type = type, displayName = "Useful Box",
                        fallingDamage = 0, headbutt = HeadbuttResult.LaunchOnly,
                        headbuttSelfDamage = 0, catchEffect = CatchEffect.Score,
                        isHazard = false, scoreValue = 10, gearValue = 0 };
                case BoxType.Light:
                    return new BoxTypeData { type = type, displayName = "Light Box",
                        fallingDamage = 1, headbutt = HeadbuttResult.Break,
                        headbuttSelfDamage = 0, catchEffect = CatchEffect.None,
                        isHazard = false, scoreValue = 2, gearValue = 0 };
                case BoxType.Medium:
                    return new BoxTypeData { type = type, displayName = "Medium Box",
                        fallingDamage = 2, headbutt = HeadbuttResult.LaunchOnly,
                        headbuttSelfDamage = 0, catchEffect = CatchEffect.None,
                        isHazard = false, scoreValue = 4, gearValue = 0 };
                case BoxType.HeavyIron:
                    return new BoxTypeData { type = type, displayName = "Heavy Iron",
                        fallingDamage = 3, headbutt = HeadbuttResult.LaunchAndHurt,
                        headbuttSelfDamage = 1, catchEffect = CatchEffect.Stun,
                        isHazard = true, scoreValue = 0, gearValue = 3 };
                case BoxType.Fire:
                    return new BoxTypeData { type = type, displayName = "Fire Box",
                        fallingDamage = 2, headbutt = HeadbuttResult.LaunchOnly,
                        headbuttSelfDamage = 0, catchEffect = CatchEffect.BurnOverTime,
                        isHazard = true, scoreValue = 0, gearValue = 2 };
                case BoxType.Ice:
                    return new BoxTypeData { type = type, displayName = "Ice Box",
                        fallingDamage = 1, headbutt = HeadbuttResult.Break,
                        headbuttSelfDamage = 0, catchEffect = CatchEffect.Slow,
                        isHazard = true, scoreValue = 0, gearValue = 2 };
                case BoxType.Radiation:
                    return new BoxTypeData { type = type, displayName = "Radiation Box",
                        fallingDamage = 2, headbutt = HeadbuttResult.LaunchOnly,
                        headbuttSelfDamage = 0, catchEffect = CatchEffect.DamageAndSlow,
                        isHazard = true, scoreValue = 0, gearValue = 4 };
                case BoxType.Magnetic:
                    return new BoxTypeData { type = type, displayName = "Magnetic Box",
                        fallingDamage = 2, headbutt = HeadbuttResult.LaunchOnly,
                        headbuttSelfDamage = 0, catchEffect = CatchEffect.Disrupt,
                        isHazard = true, scoreValue = 0, gearValue = 3 };
                default:
                    return Get(BoxType.Medium);
            }
        }
    }
}
