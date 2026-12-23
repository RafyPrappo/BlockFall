using BlockFall.Boxes;
using BlockFall.Companions;
using BlockFall.Config;
using UnityEngine;

namespace BlockFall.Gameplay
{

    /// <summary>
    /// Spawns weighted-random box types into open columns, delivered
    /// by drone: as soon as the previous box is released (or the run
    /// starts) the next column/type are picked, its row is reserved,
    /// and a delivery drone flies in from far off-screen gripping the
    /// real box (Block Held state) to hover over the target column.
    /// When the spawn timer expires the drone lets go and the box
    /// falls from spawnY exactly as before; the drone flies away and
    /// the next one is already inbound. Spawn pace + hazard share
    /// ramp via GameManager (difficulty); the anti-flood cap and the
    /// arena-pressure easing below are unchanged, so delivery theatre
    /// never changes how often boxes drop — if anti-flood holds the
    /// timer, the drone simply hovers gripping its box until release.
    /// Sizing: spawnY 8.2 sits inside the 10.125-tall camera design
    /// rect (focus y 4.8125, view to y 9.87; drone hull 9.0), so
    /// boxes are visible from release.
    /// </summary>
    public class BlockSpawner : MonoBehaviour
    {
        public GameObject blockPrefab;
        public float spawnInterval = 2f;   // fallback if no GameManager
        public float spawnY = 6.95f;

        [Header("Drone delivery")]
        [Tooltip("Legacy telegraph lead, kept for Inspector compatibility. " +
                 "The delivery drone now departs as soon as the next box " +
                 "is prepared, so this no longer gates anything.")]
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
        Block heldBlock;                   // next box, gripped by its drone
        int heldColumn = -1;
        BoxType heldType;

        void Start()
        {
            GameManager.Ensure();
            DroneController.EnsureFleet();
            timer = 0.8f; // first box comes quickly
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver)) return;
            // Anti-flood: cap concurrent falls; ease off as arena fills.
            // A drone-held box is not falling yet and does not count.
            int falling=0; foreach(Block b in FindObjectsByType<Block>(FindObjectsSortMode.None)) if(!b.isLanded && !b.IsHeld) falling++;
            if (falling >= 3) { timer = Mathf.Max(timer, 0.35f); return; }
            float pressure = GridManager.Instance!=null ? GridManager.Instance.TotalBlocks : 0;
            timer -= Time.deltaTime / (pressure>=36?2.2f:pressure>=28?1.7f:pressure>=20?1.3f:1f);
            if (heldBlock == null) PrepareNext();
            if (timer <= 0f)
            {
                ReleaseHeldBlock();
                timer = gm != null ? gm.CurrentSpawnInterval : spawnInterval;
            }
        }

        /// <summary>Pick the next box, reserve its row, build it Held
        /// and send its delivery drone in from far off-screen. The
        /// lead handed to the drone is the time left on the spawn
        /// timer, so it arrives and settles over the column just
        /// before release (and hovers if anti-flood delays release).
        /// Reserving the row now means the column the drone flies to
        /// is always the column the box drops in.</summary>
        void PrepareNext()
        {
            if (GridManager.Instance == null || blockPrefab == null) return;
            int column = PickRandomOpenColumn();
            if (column < 0) return; // grid full: retry next frame
            heldColumn = column;
            heldType = PickType();
            int row = GridManager.Instance.ReserveNextRow(column);

            // Built at the drone's entry grip point so it never pops
            // in over the column; the drone moves it from here.
            float lead = Mathf.Max(0.35f, timer);
            Vector3 entryPos = new Vector3(
                DroneController.EnsureFleet().PeekEntryX(
                    GridManager.Instance.GetColumnX(column)),
                spawnY, 0f);
            GameObject newBlock = Instantiate(blockPrefab, entryPos,
                                              Quaternion.identity);
            newBlock.name = "Block_" + heldType;
            newBlock.transform.localScale = Vector3.one; // prefab was 0.7-scaled

            // Hide the placeholder cube, build the real look.
            MeshRenderer placeholder = newBlock.GetComponent<MeshRenderer>();
            if (placeholder != null) placeholder.enabled = false;
            BoxCollider col = newBlock.GetComponent<BoxCollider>();
            if (col != null) col.size = Vector3.one * BoxVisualBuilder.DefaultSize;
            BoxVisualBuilder.Build(heldType, newBlock.transform);

            heldBlock = newBlock.GetComponent<Block>();
            heldBlock.InitializeHeld(column, row, heldType);

            CompanionEvents.RaiseBoxSpawnWarning(column,
                GridManager.Instance.GetColumnX(column), heldType, lead);
            DroneController.EnsureFleet().BeginDelivery(heldBlock,
                GridManager.Instance.GetColumnX(column), spawnY, lead);
        }

        /// <summary>Timer expired: the drone lets go over its column
        /// and the held box becomes an ordinary falling box.</summary>
        void ReleaseHeldBlock()
        {
            if (heldBlock == null)
            {
                // Grid was full all interval (or the held box was
                // destroyed): no drop this cycle, as before.
                heldColumn = -1;
                return;
            }
            Block block = heldBlock;
            int column = heldColumn;
            BoxType type = heldType;
            heldBlock = null;
            heldColumn = -1;

            // Exact release point, whatever sway the grip had left.
            block.transform.position = new Vector3(
                GridManager.Instance.GetColumnX(column), spawnY, 0f);
            block.transform.rotation = Quaternion.identity;
            block.gameObject.AddComponent<BoxFallAnimator>();
            block.ReleaseHeld();

            // Drone opens its grip and flies away; sector telegraphs
            // and featured-type conversion listen to the same event.
            DroneController.EnsureFleet().NotifyReleased(block);
            CompanionEvents.RaiseBoxReleased(column,
                GridManager.Instance.GetColumnX(column), type);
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
