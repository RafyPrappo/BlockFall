using System;
using System.Collections.Generic;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Sectors;
using BlockFall.Upgrades;
using NUnit.Framework;
using UnityEngine;

namespace BlockFall.Tests
{
    /// <summary>
    /// Pure-logic invariants for the expansion systems: meta-Gear
    /// conversion, dash multiplier combining, sector catalog shape,
    /// upgrade costs and daily-challenge determinism. No PlayerPrefs
    /// are read or written (owned levels / balances stay untouched),
    /// so these run in EditMode without polluting a real save.
    /// </summary>
    public class ExpansionLogicTests
    {
        // ---- MetaGears.ComputeEarned ----

        [Test]
        public void ComputeEarnedMatchesDocumentedConversion()
        {
            // Run Gears 1:1 + 1 per 50 Score + 2 per stage past 1.
            Assert.AreEqual(0, MetaGears.ComputeEarned(0, 0, 1));
            Assert.AreEqual(30, MetaGears.ComputeEarned(30, 0, 1));
            Assert.AreEqual(10, MetaGears.ComputeEarned(0, 500, 1));
            Assert.AreEqual(10, MetaGears.ComputeEarned(0, 0, 6));
            // The documented typical shift: 30 Gears, 500 Score, stage 6.
            Assert.AreEqual(50, MetaGears.ComputeEarned(30, 500, 6));
            // Score remainder below 50 pays nothing.
            Assert.AreEqual(0, MetaGears.ComputeEarned(0, 49, 1));
        }

        [Test]
        public void ComputeEarnedClampsNegatives()
        {
            Assert.AreEqual(0, MetaGears.ComputeEarned(-10, -500, 0));
            Assert.AreEqual(5, MetaGears.ComputeEarned(5, -100, -3));
        }

        // ---- dash multiplier combine ----

        [Test]
        public void DashMultCombineStacksUpgradeAndEquipment()
        {
            Assert.AreEqual(1f,
                PlayerController.CombineDashCooldownMult(1f, 1f), 0.001f);
            // Oiled Boots max (0.55) x Dash Boots (0.70).
            Assert.AreEqual(0.385f,
                PlayerController.CombineDashCooldownMult(0.55f, 0.70f),
                0.001f);
            // One source only.
            Assert.AreEqual(0.85f,
                PlayerController.CombineDashCooldownMult(0.85f, 1f), 0.001f);
            Assert.AreEqual(0.70f,
                PlayerController.CombineDashCooldownMult(1f, 0.70f), 0.001f);
        }

        [Test]
        public void DashMultCombineClampsCorruptValues()
        {
            // Never zero, never lengthens, product floor is 0.3.
            Assert.AreEqual(0.3f,
                PlayerController.CombineDashCooldownMult(0f, 0f), 0.001f);
            Assert.AreEqual(1f,
                PlayerController.CombineDashCooldownMult(2f, 5f), 0.001f);
            Assert.AreEqual(0.3f,
                PlayerController.CombineDashCooldownMult(0.3f, 0.3f), 0.001f);
        }

        // ---- sector catalog ----

        [Test]
        public void SectorCatalogHasFiveSectorsInOrder()
        {
            Assert.AreEqual(5, SectorCatalog.SectorCount);
            Assert.AreEqual(5, SectorCatalog.All.Count);
            for (int id = 1; id <= SectorCatalog.SectorCount; id++)
            {
                SectorDefinition def = SectorCatalog.Get(id);
                Assert.IsNotNull(def);
                Assert.AreEqual(id, def.sectorId);
                Assert.IsFalse(string.IsNullOrEmpty(def.displayName));
                Assert.Greater(def.goalValue, 0, def.displayName);
                Assert.Greater(def.gearsReward, 0, def.displayName);
                Assert.IsFalse(string.IsNullOrEmpty(def.GoalText));
            }
            // Get clamps instead of throwing.
            Assert.AreEqual(1, SectorCatalog.Get(0).sectorId);
            Assert.AreEqual(5, SectorCatalog.Get(99).sectorId);
        }

        [Test]
        public void EverySectorStaysAtBasePlayfieldWidth()
        {
            // Depth pass: all sectors 11 columns x 0.95 = 10.45.
            foreach (SectorDefinition def in SectorCatalog.All)
                Assert.AreEqual(11, def.playfieldColumns, def.displayName);
        }

        [Test]
        public void SectorGoalsAndRewardsEscalate()
        {
            Assert.AreEqual(SectorGoalKind.Score,
                SectorCatalog.Get(1).goalKind);
            Assert.AreEqual(1050, SectorCatalog.Get(1).goalValue);
            Assert.AreEqual(SectorHazardKind.None,
                SectorCatalog.Get(1).hazard);
            Assert.AreEqual(SectorHazardKind.IceFloor,
                SectorCatalog.Get(2).hazard);
            Assert.AreEqual(SectorHazardKind.Furnace,
                SectorCatalog.Get(3).hazard);
            Assert.AreEqual(SectorHazardKind.Magnetic,
                SectorCatalog.Get(4).hazard);
            Assert.AreEqual(SectorHazardKind.Blackout,
                SectorCatalog.Get(5).hazard);

            int previousReward = 0;
            foreach (SectorDefinition def in SectorCatalog.All)
            {
                Assert.Greater(def.gearsReward, previousReward,
                    def.displayName);
                previousReward = def.gearsReward;
                Assert.That(def.spawnIntervalScale, Is.InRange(0.5f, 1f),
                    def.displayName);
                Assert.That(def.featuredConversion, Is.InRange(0f, 1f),
                    def.displayName);
            }
        }

        // ---- upgrade catalog costs ----

        [Test]
        public void UpgradeIdsAreUniqueAndCostsWellFormed()
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (UpgradeDef def in UpgradeCatalog.All)
            {
                Assert.IsTrue(seen.Add(def.id), "duplicate id " + def.id);
                Assert.AreSame(def, UpgradeCatalog.GetDef(def.id));
                Assert.AreEqual(3, def.MaxLevel, def.id);
                Assert.AreEqual(def.costs.Length, def.effectText.Length,
                    def.id);
                for (int i = 0; i < def.costs.Length; i++)
                {
                    Assert.Greater(def.costs[i], 0, def.id);
                    Assert.IsFalse(string.IsNullOrEmpty(def.effectText[i]),
                        def.id);
                    if (i > 0)
                        Assert.Greater(def.costs[i], def.costs[i - 1],
                            def.id + " costs must ascend");
                }
            }
            Assert.IsNull(UpgradeCatalog.GetDef("no_such_upgrade"));
        }

        [Test]
        public void UpgradeCostTotalsMatchBalanceTarget()
        {
            // Spot-check the dash/double-jump ladders the wiring reads.
            CollectionAssert.AreEqual(new[] { 40, 90, 180 },
                UpgradeCatalog.GetDef(UpgradeCatalog.DashCooldown).costs);
            CollectionAssert.AreEqual(new[] { 150, 260, 420 },
                UpgradeCatalog.GetDef(UpgradeCatalog.DoubleJump).costs);

            // Maxing everything is a long-term sink (~50 Gears/run).
            int total = 0;
            foreach (UpgradeDef def in UpgradeCatalog.All)
                foreach (int cost in def.costs) total += cost;
            Assert.AreEqual(3880, total);
        }

        // ---- stack climb geometry ----

        [Test]
        public void ClimbHangAndStandHeights()
        {
            // 3-high stack: top surface 0.15 + 3*0.95 = 3.00.
            Assert.AreEqual(3.55f,
                PlayerController.ClimbHangCenterY(3.00f), 0.001f);
            // Standing on it: centre one capsule half-height (1.0) up.
            Assert.AreEqual(4.00f,
                PlayerController.ClimbStandCenterY(3.00f, 1f), 0.001f);
            // Hang is below stand height, so Catch reach (1.75) covers
            // the topmost block centre (2.525) from the hang (dy ~1.03).
            Assert.Less(PlayerController.ClimbHangCenterY(3.00f),
                        PlayerController.ClimbStandCenterY(3.00f, 1f));
        }

        // ---- delivery drone flight ----

        [Test]
        public void DroneEntersFromFarNearestSide()
        {
            // Right-hand columns are served from far right, left from
            // far left; both entries are off the 16-wide camera rect.
            Assert.AreEqual(10.2f,
                DroneController.EntryXForTarget(4.2f, false), 0.001f);
            Assert.AreEqual(-10.2f,
                DroneController.EntryXForTarget(-4.2f, true), 0.001f);
            Assert.Greater(Mathf.Abs(
                DroneController.EntryXForTarget(4.2f, false)), 8f);
            // Centre columns alternate entry sides.
            Assert.AreEqual(10.2f,
                DroneController.EntryXForTarget(0f, true), 0.001f);
            Assert.AreEqual(-10.2f,
                DroneController.EntryXForTarget(0f, false), 0.001f);
        }

        [Test]
        public void DeliveryEaseSettlesAtColumn()
        {
            Assert.AreEqual(0f, DroneController.DeliveryEase(0f), 0.001f);
            Assert.AreEqual(1f, DroneController.DeliveryEase(1f), 0.001f);
            Assert.AreEqual(0.5f, DroneController.DeliveryEase(0.5f), 0.001f);
            // Clamped and monotonic: no overshoot past the column.
            Assert.AreEqual(1f, DroneController.DeliveryEase(2f), 0.001f);
            float prev = 0f;
            for (float t = 0f; t <= 1.001f; t += 0.1f)
            {
                float e = DroneController.DeliveryEase(t);
                Assert.GreaterOrEqual(e, prev);
                prev = e;
            }
        }

        // ---- daily challenge ----

        [Test]
        public void DailyChallengeIsDeterministicPerDate()
        {
            DateTime date = new DateTime(2026, 12, 23);
            DailyChallenge a = DailyChallenge.ForDate(date);
            DailyChallenge b = DailyChallenge.ForDate(date);
            Assert.AreEqual("2026-12-23", a.DateKey);
            Assert.AreEqual(a.Name, b.Name);
            Assert.AreEqual(a.ScoreGoal, b.ScoreGoal);
            Assert.AreEqual(a.FeaturedType, b.FeaturedType);
            Assert.That(a.ScoreGoal, Is.InRange(350, 550));
            Assert.AreEqual(25, a.GearsReward);
            Assert.That(a.FeaturedConversion, Is.InRange(0f, 1f));
        }
    }
}
