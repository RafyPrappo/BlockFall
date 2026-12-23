using UnityEngine;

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

    float timer;

    void Start()
    {
        GameManager.Ensure();
        timer = 0.8f; // first box comes quickly
    }

    void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm != null && (gm.IsPaused || gm.IsGameOver)) return;
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            SpawnBlock();
            timer = gm != null ? gm.CurrentSpawnInterval : spawnInterval;
        }
    }

    void SpawnBlock()
    {
        if (GridManager.Instance == null || blockPrefab == null) return;
        int column = PickRandomOpenColumn();
        if (column < 0) return;

        int row = GridManager.Instance.ReserveNextRow(column);
        float targetY = GridManager.Instance.GetStackY(row);
        BoxType type = PickType();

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
    }

    BoxType PickType()
    {
        GameManager gm = GameManager.Instance;
        float hazardShare = gm != null ? gm.HazardWeight : 0.25f;
        if (Random.value < hazardShare)
        {
            // Hazards: Fire/Ice common, Radiation rare, Heavy/Magnetic mid.
            float r = Random.value;
            if (r < 0.28f) return BoxType.Fire;
            if (r < 0.56f) return BoxType.Ice;
            if (r < 0.74f) return BoxType.Magnetic;
            if (r < 0.90f) return BoxType.HeavyIron;
            return BoxType.Radiation;
        }
        float u = Random.value;
        if (u < 0.48f) return BoxType.Useful;  // the score loop needs feeding
        if (u < 0.74f) return BoxType.Light;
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
