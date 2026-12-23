using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Config
{
    /// <summary>
    /// Designer-tunable game tuning as a ScriptableObject asset
    /// (Assets/_Project/Config/GameConfig.asset, created by
    /// BlockFall > Apply Everything if missing).
    ///
    /// Defaults are IDENTICAL to the values previously hard-coded in
    /// GameManager / BlockSpawner / GridManager, and every consumer
    /// treats the asset as optional: if no config is assigned, the
    /// component's own Inspector/default values are used unchanged.
    /// So assigning the shipped asset changes nothing until someone
    /// deliberately tunes it.
    ///
    /// Playfield geometry note: columns x columnWidth = 8 x 1.2 = 9.6
    /// units is the settled drop-zone width — do not change one
    /// without the other (camera design rect is 16 x 9.6).
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "BlockFall/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [Header("Difficulty ramp (GameManager)")]
        public float startSpawnInterval = 2.0f;
        public float minSpawnInterval = 0.85f;
        public float rampSeconds = 180f;
        [Range(0f, 1f)] public float hazardWeightStart = 0.25f;
        [Range(0f, 1f)] public float hazardWeightEnd = 0.45f;

        [Header("Stage (GameManager)")]
        public int scorePerStage = 100;

        [Header("Spawner (BlockSpawner)")]
        public float spawnY = 8.2f;
        public float spawnInterval = 2f; // fallback if no GameManager

        [Header("Playfield (GridManager) — drop zone 8 x 1.2 = 9.6")]
        public int columns = 8;
        public int maxRows = 7;
        public float columnWidth = 1.2f;
        public float groundY = 0.15f;
        public float blockHeight = 1.2f;

        public void ApplyTo(GameManager gm)
        {
            if (gm == null) return;
            gm.startSpawnInterval = startSpawnInterval;
            gm.minSpawnInterval = minSpawnInterval;
            gm.rampSeconds = rampSeconds;
            gm.hazardWeightStart = hazardWeightStart;
            gm.hazardWeightEnd = hazardWeightEnd;
            gm.scorePerStage = scorePerStage;
        }

        public void ApplyTo(BlockSpawner spawner)
        {
            if (spawner == null) return;
            spawner.spawnY = spawnY;
            spawner.spawnInterval = spawnInterval;
        }

        public void ApplyTo(GridManager grid)
        {
            if (grid == null) return;
            grid.columns = columns;
            grid.maxRows = maxRows;
            grid.columnWidth = columnWidth;
            grid.groundY = groundY;
            grid.blockHeight = blockHeight;
        }
    }
}
