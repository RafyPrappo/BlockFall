using BlockFall.Boxes;
using BlockFall.Companions;
using BlockFall.Config;
using UnityEngine;

namespace BlockFall.Gameplay
{

    /// <summary>
    /// Spawns weighted-random box types into open columns, with the
    /// BoxVisualBuilder look + BoxFallAnimator telegraph attached.
    /// Spawn pace + hazard share ramp via GameManager (difficulty).
    /// Sizing: spawnY 8.2 sits inside the 9.6-tall camera design rect
    /// (focus y 4.8), so falling boxes are visible from release.
    /// </summary>
    public class BlockSpawner : MonoBehaviour
    {
        public GameObject blockPrefab;
        public float spawnInterval = 2f;   // fallback if no GameManager
        public float spawnY = 8.2f;

        [Header("Drone telegraph")]
        [Tooltip("Seconds before release that the next column/type are picked " +
                 "and announced via CompanionEvents so the drone can fly there.")]
        public float warningLeadTime = 0.85f;

        [Header("Config (optional)")]
        [Tooltip("If assigned, spawnY/spawnInterval are read from this asset " +
                 "in Awake. If empty, the values above are used unchanged.")]
        public GameConfig config;

        void Awake()
        {
            if (config != null) config.ApplyTo(this);
        }

        float timer;
        int pendingColumn = -1;            // pre-picked for the drone warning
        BoxType pendingType;
        bool warned;

        void Start()
        {
            GameManager.Ensure();
            timer = 0.8f; // first box comes quickly
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver)) return;
            // Anti-flood: cap concurrent falls; ease off as arena fills.
            int falling=0; foreach(Block b in FindObjectsByType<Block>(FindObjectsSortMode.None)) if(!b.isLanded) falling++;
            if (falling >= 3) { timer = Mathf.Max(timer, 0.35f); return; }
            float pressure = GridManager.Instance!=null ? GridManager.Instance.TotalBlocks : 0;
            timer -= Time.deltaTime / (pressure>=36?2.2f:pressure>=28?1.7f:pressure>=20?1.3f:1f);
            if (!warned && timer <= warningLeadTime) PrepareNext();
            if (timer <= 0f)
            {
                SpawnBlock();
                timer = gm != null ? gm.CurrentSpawnInterval : spawnInterval;
                warned = false;
                pendingColumn = -1;
            }
        }

        /// <summary>Pick the next box early and announce it so the drone can
        /// carry the visual to the column before release. Visual only: the
        /// row is still reserved at spawn time in SpawnBlock.</summary>
        void PrepareNext()
        {
            if (GridManager.Instance == null || blockPrefab == null) return;
            int column = PickRandomOpenColumn();
            if (column < 0) return; // grid full: retry next frame / at spawn
            pendingColumn = column;
            pendingType = PickType();
            warned = true;
            CompanionEvents.RaiseBoxSpawnWarning(pendingColumn,
                GridManager.Instance.GetColumnX(pendingColumn), pendingType,
                Mathf.Max(0.05f, timer));
        }

        void SpawnBlock()
        {
            if (GridManager.Instance == null || blockPrefab == null) return;
            // Use the pre-picked column/type the drone telegraphed, unless the
            // column filled up during the lead time (then re-pick silently).
            int column = pendingColumn >= 0
                         && !GridManager.Instance.IsColumnFull(pendingColumn)
                ? pendingColumn
                : PickRandomOpenColumn();
            if (column < 0)
            {
                // Grid completely full: still tell the drone to drop its visual.
                if (pendingColumn >= 0)
                    CompanionEvents.RaiseBoxReleased(pendingColumn,
                        GridManager.Instance.GetColumnX(pendingColumn), pendingType);
                return;
            }

            int row = GridManager.Instance.ReserveNextRow(column);
            float targetY = GridManager.Instance.GetStackY(row);
            BoxType type = pendingColumn >= 0 ? pendingType : PickType();

            Vector3 spawnPos = new Vector3(
                GridManager.Instance.GetColumnX(column), spawnY, 0f);
            GameObject newBlock = Instantiate(blockPrefab, spawnPos, Quaternion.identity);
            newBlock.name = "Block_" + type;
            newBlock.transform.localScale = Vector3.one; // prefab was 0.7-scaled

            // Hide the placeholder cube, build the real look.
            MeshRenderer placeholder = newBlock.GetComponent<MeshRenderer>();
            if (placeholder != null) placeholder.enabled = false;
            BoxCollider col = newBlock.GetComponent<BoxCollider>();
            if (col != null) col.size = new Vector3(1.14f, 1.14f, 1.14f);
            BoxVisualBuilder.Build(type, newBlock.transform);
            newBlock.AddComponent<BoxFallAnimator>();

            Block blockScript = newBlock.GetComponent<Block>();
            blockScript.Initialize(column, row, targetY, type);

            // Drone drops its carried visual; the real block is now falling.
            CompanionEvents.RaiseBoxReleased(column, spawnPos.x, type);
        }

        BoxType PickType()
        {
            GameManager gm = GameManager.Instance;
            float hazardShare = gm != null ? gm.HazardWeight : 0.25f;
            return TypeForRolls(hazardShare, Random.value, Random.value);
        }

        /// <summary>
        /// Pure spawn-weight table (EditMode-testable): given the hazard
        /// share and two 0..1 rolls, which box type spawns. Thresholds are
        /// the shipped tuning — Fire/Ice common hazards, Radiation rare,
        /// Useful fed often so the score loop never starves.
        /// </summary>
        public static BoxType TypeForRolls(float hazardShare, float hazardRoll, float typeRoll)
        {
            if (hazardRoll < hazardShare)
            {
                if (typeRoll < 0.28f) return BoxType.Fire;
                if (typeRoll < 0.56f) return BoxType.Ice;
                if (typeRoll < 0.74f) return BoxType.Magnetic;
                if (typeRoll < 0.90f) return BoxType.HeavyIron;
                return BoxType.Radiation;
            }
            if (typeRoll < 0.48f) return BoxType.Useful;
            if (typeRoll < 0.74f) return BoxType.Light;
            return BoxType.Medium;
        }

        int PickRandomOpenColumn()
        {
            int cols = GridManager.Instance.columns;
            int start = Random.Range(0, cols);
            for (int i = 0; i < cols; i++)
            {
                int candidate = (start + i) % cols;
                if (!GridManager.Instance.IsColumnFull(candidate))
                    return candidate;
            }
            return -1;
        }
    }
}
