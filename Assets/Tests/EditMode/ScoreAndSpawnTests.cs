using BlockFall.Boxes;
using BlockFall.Config;
using BlockFall.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace BlockFall.Tests
{
    /// <summary>Pure score/stage math, spawn-weight table and config
    /// defaults (which must match the shipped tuning exactly).</summary>
    public class ScoreAndSpawnTests
    {
        [Test]
        public void StageMath()
        {
            Assert.AreEqual(1, GameManager.StageForScore(0, 100));
            Assert.AreEqual(1, GameManager.StageForScore(99, 100));
            Assert.AreEqual(2, GameManager.StageForScore(100, 100));
            Assert.AreEqual(3, GameManager.StageForScore(250, 100));
            Assert.AreEqual(0f, GameManager.StageProgressForScore(100, 100), 0.001f);
            Assert.AreEqual(0.5f, GameManager.StageProgressForScore(150, 100), 0.001f);
            // Degenerate config must not divide by zero.
            Assert.AreEqual(1, GameManager.StageForScore(0, 0));
        }

        [Test]
        public void SpawnRollsRespectHazardShare()
        {
            // Roll below hazard share -> hazard table.
            Assert.AreEqual(BoxType.Fire, BlockSpawner.TypeForRolls(0.25f, 0.10f, 0.10f));
            Assert.AreEqual(BoxType.Ice, BlockSpawner.TypeForRolls(0.25f, 0.10f, 0.40f));
            Assert.AreEqual(BoxType.Magnetic, BlockSpawner.TypeForRolls(0.25f, 0.10f, 0.65f));
            Assert.AreEqual(BoxType.HeavyIron, BlockSpawner.TypeForRolls(0.25f, 0.10f, 0.80f));
            Assert.AreEqual(BoxType.Radiation, BlockSpawner.TypeForRolls(0.25f, 0.10f, 0.95f));
            // Roll above hazard share -> safe table, Useful fed most.
            Assert.AreEqual(BoxType.Useful, BlockSpawner.TypeForRolls(0.25f, 0.90f, 0.10f));
            Assert.AreEqual(BoxType.Light, BlockSpawner.TypeForRolls(0.25f, 0.90f, 0.60f));
            Assert.AreEqual(BoxType.Medium, BlockSpawner.TypeForRolls(0.25f, 0.90f, 0.90f));
            // Zero hazard share never spawns a hazard.
            Assert.IsFalse(BoxTypes.Get(
                BlockSpawner.TypeForRolls(0f, 0f, 0.10f)).isHazard);
        }

        [Test]
        public void GameConfigDefaultsMatchShippedTuning()
        {
            GameConfig config = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                Assert.AreEqual(11, config.columns);
                Assert.AreEqual(0.95f, config.columnWidth, 0.001f);
                Assert.AreEqual(0.95f, config.blockHeight, 0.001f);
                Assert.AreEqual(10.45f, config.columns * config.columnWidth, 0.001f,
                    "drop zone must stay 11 x 0.95 = 10.45");
                Assert.AreEqual(7, config.maxRows);
                Assert.AreEqual(7.45f, config.spawnY, 0.001f);
                Assert.AreEqual(2.0f, config.startSpawnInterval, 0.001f);
                Assert.AreEqual(0.85f, config.minSpawnInterval, 0.001f);
                Assert.AreEqual(350, config.scorePerStage);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void BoxDataRoundTripsTheTable()
        {
            BoxData data = ScriptableObject.CreateInstance<BoxData>();
            try
            {
                data.CopyFrom(BoxTypes.Get(BoxType.Radiation));
                BoxTypeData roundTripped = data.ToData();
                Assert.AreEqual(BoxType.Radiation, roundTripped.type);
                Assert.AreEqual(4, roundTripped.gearValue);
                Assert.IsTrue(roundTripped.isHazard);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }
    }
}
