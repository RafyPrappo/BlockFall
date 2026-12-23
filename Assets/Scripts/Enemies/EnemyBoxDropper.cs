using BlockFall.Boxes;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Enemies
{
    /// <summary>
    /// How enemy machines put real boxes into the grid.
    ///
    /// Integration point: BlockSpawner.SpawnBlock is private and there is
    /// no public "spawn this type in that column" API, so this replicates
    /// the spawner's exact spawn sequence (instantiate its public
    /// blockPrefab, hide the placeholder cube, size the collider, build
    /// the BoxVisualBuilder look, attach BoxFallAnimator, reserve the row
    /// and Initialize). If BlockSpawner later grows a public SpawnBoxAt,
    /// swap the body of DropBox for that call and delete the replica.
    ///
    /// Deliberately does NOT raise CompanionEvents.OnBoxReleased: the
    /// friendly ceiling drone telegraphs only the spawner's own boxes,
    /// and enemy drops carry their own telegraphs. If no spawner/prefab
    /// exists in the scene, a bare equivalent block is built instead so
    /// enemies still work in a test scene.
    /// </summary>
    public static class EnemyBoxDropper
    {
        static BlockSpawner spawner;

        static BlockSpawner Spawner
        {
            get
            {
                if (spawner == null)
                    spawner = Object.FindAnyObjectByType<BlockSpawner>();
                return spawner;
            }
        }

        /// <summary>Column the player is standing in (nearest centre).</summary>
        public static int PlayerColumn()
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return -1;
            return grid.NearestColumn(EnemyContext.PlayerPos.x);
        }

        /// <summary>Random column with room, optionally avoiding one.
        /// -1 when the whole grid is full.</summary>
        public static int RandomOpenColumn(int avoidColumn = -1)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return -1;
            int start = Random.Range(0, grid.columns);
            for (int i = 0; i < grid.columns; i++)
            {
                int c = (start + i) % grid.columns;
                if (c == avoidColumn) continue;
                if (!grid.IsColumnFull(c)) return c;
            }
            // Everything but the avoided column is full: take it if open.
            if (avoidColumn >= 0 && avoidColumn < grid.columns
                && !grid.IsColumnFull(avoidColumn))
                return avoidColumn;
            return -1;
        }

        /// <summary>Nearest open column to the wanted one (sniper/boss
        /// retarget when the aimed column filled up). -1 if all full.</summary>
        public static int NearestOpenColumn(int wanted)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return -1;
            wanted = Mathf.Clamp(wanted, 0, grid.columns - 1);
            for (int d = 0; d < grid.columns; d++)
            {
                int lo = wanted - d, hi = wanted + d;
                if (lo >= 0 && !grid.IsColumnFull(lo)) return lo;
                if (hi < grid.columns && !grid.IsColumnFull(hi)) return hi;
            }
            return -1;
        }

        /// <summary>
        /// Drop a real falling box of the given type into a column from
        /// height fromY. Returns the Block, or null when the column (or
        /// grid) has no room — callers decide whether to retarget.
        /// </summary>
        public static Block DropBox(BoxType type, int column, float fromY)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null || column < 0 || column >= grid.columns)
                return null;
            if (grid.IsColumnFull(column)) return null;

            int row = grid.ReserveNextRow(column);
            float targetY = grid.GetStackY(row);
            Vector3 spawnPos = new Vector3(grid.GetColumnX(column), fromY, 0f);

            GameObject go;
            BlockSpawner sp = Spawner;
            if (sp != null && sp.blockPrefab != null)
            {
                go = Object.Instantiate(sp.blockPrefab, spawnPos,
                                        Quaternion.identity);
                go.transform.localScale = Vector3.one; // prefab was 0.7-scaled
                MeshRenderer placeholder = go.GetComponent<MeshRenderer>();
                if (placeholder != null) placeholder.enabled = false;
                BoxCollider col = go.GetComponent<BoxCollider>();
                if (col != null) col.size = Vector3.one * BoxVisualBuilder.DefaultSize;
            }
            else
            {
                // No spawner in scene: bare block with the same contract
                // (trigger collider so Block's contact logic fires).
                go = new GameObject();
                go.transform.position = spawnPos;
                BoxCollider col = go.AddComponent<BoxCollider>();
                col.isTrigger = true;
                col.size = Vector3.one * BoxVisualBuilder.DefaultSize;
                go.AddComponent<Block>();
            }
            go.name = "Block_" + type;
            BoxVisualBuilder.Build(type, go.transform);
            if (go.GetComponent<BoxFallAnimator>() == null)
                go.AddComponent<BoxFallAnimator>();

            Block block = go.GetComponent<Block>();
            if (block == null) block = go.AddComponent<Block>();
            block.Initialize(column, row, targetY, type);
            return block;
        }
    }
}
