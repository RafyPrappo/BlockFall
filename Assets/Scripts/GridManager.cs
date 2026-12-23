using BlockFall.Equipment;
using UnityEngine;

namespace BlockFall.Gameplay
{

    public class GridManager : MonoBehaviour
    {
        public static GridManager Instance;

        [Header("Grid Settings")]
        public int columns = 11;         // drop zone: 11 x 0.95 = 10.45 units wide
        public int maxRows = 7;          // stack top 6.8, clear under spawnY 8.2
        public float columnWidth = 0.95f;
        public float groundY = 0.15f;    // top face of the ground slab
        public float blockHeight = 0.95f; // block visual 0.88, small gap

        private int[] columnHeights;
        private Block[,] grid;

        private void Awake()
        {
            Instance = this;
            // Sector playfield width (default 11 = 10.45 units). Set via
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
        /// Drop zone is 11 columns x 0.95 = 10.45 units: centres -4.75..+4.75.</summary>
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

        public int TotalBlocks { get { int n=0; foreach(int h in columnHeights) n+=h; return n; } }
        public int MaxColumnHeight { get { int m=0; foreach(int h in columnHeights) m=Mathf.Max(m,h); return m; } }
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

        /// <summary>Full row = combo clear: removes that row, columns collapse.</summary>
        public void CheckFullRows(){ for(int r=0;r<maxRows;r++){ bool full=true; for(int c=0;c<columns;c++) if(grid[c,r]==null||!grid[c,r].isLanded) full=false; if(full){ System.Collections.Generic.List<Block> row=new System.Collections.Generic.List<Block>(); for(int c=0;c<columns;c++) row.Add(grid[c,r]); foreach(Block b in row) if(b!=null) b.BreakBlock(true); return; } } }
        // ---------- gameplay extensions (catch / headbutt / push) ----------

        public Block GetBlock(int column, int row)
        {
            if (column < 0 || column >= columns || row < 0 || row >= maxRows) return null;
            return grid[column, row];
        }

        /// <summary>Rows of actually-landed stack in a column (the
        /// reserved falling/held row on top does not count). Climbing
        /// grips this, so a box still inbound on the drone or falling
        /// above the stack never extends the climbable face.</summary>
        public int GetLandedHeight(int column)
        {
            if (column < 0 || column >= columns) return 0;
            int height = 0;
            for (int row = 0; row < maxRows; row++)
            {
                Block block = grid[column, row];
                if (block != null && block.isLanded) height = row + 1;
            }
            return height;
        }

        /// <summary>Topmost landed block in a column, or null. This is
        /// the block Catch lifts from a climb hang / stack top.</summary>
        public Block GetTopLandedBlock(int column)
        {
            int height = GetLandedHeight(column);
            return height > 0 ? grid[column, height - 1] : null;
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
