using BlockFall.Equipment;
using UnityEngine;

namespace BlockFall.Gameplay
{

    public class GridManager : MonoBehaviour
    {
        public static GridManager Instance;

        [Header("Grid Settings")]
        public int columns = 8;          // drop zone: 8 x 1.2 = 9.6 units wide
        public int maxRows = 7;          // stack top ~8.4, under spawnY 8.2 centre
        public float columnWidth = 1.2f;
        public float groundY = 0.15f;    // top face of the ground slab
        public float blockHeight = 1.2f; // block visual 1.14, small gap

        private int[] columnHeights;
        private Block[,] grid;

        private void Awake()
        {
            Instance = this;
            // Sector playfield width (default 8 = 9.6 units). Set via
            // PlayfieldWidthConfig.SetWidth before the scene loads.
            columns = PlayfieldWidthConfig.Columns;
            columnHeights = new int[columns];
            grid = new Block[columns, maxRows];
        }

        public float GetColumnX(int column)
        {
            return ColumnX(column, columns, columnWidth);
        }

        public float GetStackY(int stackHeight)
        {
            return StackY(stackHeight, groundY, blockHeight);
        }

        /// <summary>Pure column-centre math (EditMode-testable, no scene).
        /// Drop zone is 8 columns x 1.2 = 9.6 units: centres at -4.2..+4.2.</summary>
        public static float ColumnX(int column, int columns, float columnWidth)
        {
            float totalWidth = (columns - 1) * columnWidth;
            float startX = -totalWidth / 2f;
            return startX + column * columnWidth;
        }

        /// <summary>Pure stack-centre height for a row (EditMode-testable).</summary>
        public static float StackY(int stackHeight, float groundY, float blockHeight)
        {
            return groundY + (stackHeight * blockHeight) + (blockHeight / 2f);
        }

        public int GetColumnHeight(int column)
        {
            return columnHeights[column];
        }

        public bool IsColumnFull(int column)
        {
            return columnHeights[column] >= maxRows;
        }

        public int ReserveNextRow(int column)
        {
            int row = columnHeights[column];
            columnHeights[column]++;
            return row;
        }

        public void RegisterBlock(int column, int row, Block block)
        {
            if (column < 0 || column >= columns || row < 0 || row >= maxRows) return;
            grid[column, row] = block;
        }

        // ---------- gameplay extensions (catch / headbutt / push) ----------

        public Block GetBlock(int column, int row)
        {
            if (column < 0 || column >= columns || row < 0 || row >= maxRows) return null;
            return grid[column, row];
        }

        public int NearestColumn(float worldX)
        {
            int best = -1; float bestDist = float.MaxValue;
            for (int c = 0; c < columns; c++)
            {
                float d = Mathf.Abs(GetColumnX(c) - worldX);
                if (d < bestDist) { bestDist = d; best = c; }
            }
            return best;
        }

        /// <summary>
        /// Remove a block from the grid (caught / broken / launched) and let
        /// everything reserved above it in the column drop one row.
        /// </summary>
        public void RemoveBlockAndCollapse(Block block)
        {
            if (block == null) return;
            int col = block.column, row = block.row;
            if (col < 0 || col >= columns || row < 0 || row >= maxRows) return;
            if (grid[col, row] == block) grid[col, row] = null;
            for (int r = row + 1; r < columnHeights[col] && r < maxRows; r++)
            {
                Block above = grid[col, r];
                grid[col, r - 1] = above;
                grid[col, r] = null;
                if (above != null) above.OnRowShifted(r - 1, GetStackY(r - 1));
            }
            columnHeights[col] = Mathf.Max(0, columnHeights[col] - 1);
        }

        /// <summary>Move a landed top block to another column (push).</summary>
        public bool MoveBlock(Block block, int targetColumn)
        {
            if (block == null || targetColumn < 0 || targetColumn >= columns) return false;
            if (IsColumnFull(targetColumn)) return false;
            int oldCol = block.column, oldRow = block.row;
            if (oldCol < 0 || oldCol >= columns || oldRow < 0 || oldRow >= maxRows) return false;
            if (grid[oldCol, oldRow] == block) grid[oldCol, oldRow] = null;
            columnHeights[oldCol] = Mathf.Max(0, columnHeights[oldCol] - 1);
            int newRow = ReserveNextRow(targetColumn);
            grid[targetColumn, newRow] = block;
            block.OnPushed(targetColumn, newRow, GetColumnX(targetColumn), GetStackY(newRow));
            return true;
        }
    }
}
