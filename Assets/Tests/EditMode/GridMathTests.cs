using BlockFall.Gameplay;
using NUnit.Framework;

namespace BlockFall.Tests
{
    /// <summary>Pure playfield geometry: the settled drop zone is
    /// 11 columns x 0.95 = 10.45 units wide, centres -4.75..+4.75.</summary>
    public class GridMathTests
    {
        const int Columns = 11;
        const float ColumnWidth = 0.95f;

        [Test]
        public void DropZoneIsTenPointFourFiveWide()
        {
            float left = GridManager.ColumnX(0, Columns, ColumnWidth);
            float right = GridManager.ColumnX(Columns - 1, Columns, ColumnWidth);
            // Outer edges of the end columns span the full 10.45.
            Assert.AreEqual(10.45f, (right - left) + ColumnWidth, 0.001f);
            Assert.AreEqual(-4.75f, left, 0.001f);
            Assert.AreEqual(4.75f, right, 0.001f);
        }

        [Test]
        public void ColumnsAreCentredAndEvenlySpaced()
        {
            float sum = 0f;
            for (int c = 0; c < Columns; c++)
            {
                float x = GridManager.ColumnX(c, Columns, ColumnWidth);
                sum += x;
                if (c > 0)
                    Assert.AreEqual(ColumnWidth,
                        x - GridManager.ColumnX(c - 1, Columns, ColumnWidth),
                        0.001f);
            }
            Assert.AreEqual(0f, sum, 0.001f, "columns must centre on x=0");
        }

        [Test]
        public void StackYStartsAboveGroundAndRisesByBlockHeight()
        {
            Assert.AreEqual(0.15f + 0.475f, GridManager.StackY(0, 0.15f, 0.95f), 0.001f);
            Assert.AreEqual(0.95f,
                GridManager.StackY(3, 0.15f, 0.95f) - GridManager.StackY(2, 0.15f, 0.95f),
                0.001f);
            // Top of a full 7-row stack (6.8) stays under spawnY 8.2.
            Assert.Less(GridManager.StackY(6, 0.15f, 0.95f) + 0.475f, 8.2f);
        }
    }
}
