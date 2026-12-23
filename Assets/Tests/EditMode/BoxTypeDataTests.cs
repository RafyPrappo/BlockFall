using System;
using BlockFall.Boxes;
using NUnit.Framework;

namespace BlockFall.Tests
{
    /// <summary>Sanity checks on the BoxTypes tuning table: every type
    /// is defined, hazards recycle for gears, Useful feeds score, and
    /// nothing deals negative damage or pays negative rewards.</summary>
    public class BoxTypeDataTests
    {
        [Test]
        public void EveryBoxTypeHasData()
        {
            foreach (BoxType type in Enum.GetValues(typeof(BoxType)))
            {
                BoxTypeData d = BoxTypes.Get(type);
                Assert.AreEqual(type, d.type, type + " data type mismatch");
                Assert.IsFalse(string.IsNullOrEmpty(d.displayName),
                    type + " needs a display name");
            }
        }

        [Test]
        public void HazardsRecycleForGearsAndUsefulScores()
        {
            foreach (BoxType type in Enum.GetValues(typeof(BoxType)))
            {
                BoxTypeData d = BoxTypes.Get(type);
                if (d.isHazard)
                    Assert.Greater(d.gearValue, 0,
                        type + " is a hazard but pays no gears");
            }
            BoxTypeData useful = BoxTypes.Get(BoxType.Useful);
            Assert.IsFalse(useful.isHazard);
            Assert.Greater(useful.scoreValue, 0);
            Assert.AreEqual(0, useful.fallingDamage,
                "the score box must never hurt the player");
        }

        [Test]
        public void NoNegativeTuning()
        {
            foreach (BoxType type in Enum.GetValues(typeof(BoxType)))
            {
                BoxTypeData d = BoxTypes.Get(type);
                Assert.GreaterOrEqual(d.fallingDamage, 0, type.ToString());
                Assert.GreaterOrEqual(d.headbuttSelfDamage, 0, type.ToString());
                Assert.GreaterOrEqual(d.scoreValue, 0, type.ToString());
                Assert.GreaterOrEqual(d.gearValue, 0, type.ToString());
            }
        }

        [Test]
        public void HeavyIronIsTheMostDangerousBox()
        {
            int heavy = BoxTypes.Get(BoxType.HeavyIron).fallingDamage;
            foreach (BoxType type in Enum.GetValues(typeof(BoxType)))
                Assert.GreaterOrEqual(heavy, BoxTypes.Get(type).fallingDamage,
                    type + " out-damages Heavy Iron");
            Assert.AreEqual(HeadbuttResult.LaunchAndHurt,
                BoxTypes.Get(BoxType.HeavyIron).headbutt);
        }
    }
}
