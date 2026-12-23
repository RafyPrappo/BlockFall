using BlockFall.Gameplay;
using NUnit.Framework;

namespace BlockFall.Tests
{
    /// <summary>Pure playfield geometry: the settled drop zone is
    /// 8 columns x 1.2 = 9.6 units wide, centres at -4.2..+4.2.</summary>
    public class GridMathTests
    {
        const int Columns = 8;
        const float ColumnWidth = 1.2f;

        [Test]
        public void DropZoneIsNinePointSixWide()
        {
            float left = GridManager.ColumnX(0, Columns, ColumnWidth);
            float right = GridManager.ColumnX(Columns - 1, Columns, ColumnWidth);
            // Outer edges of the end columns span the full 9.6.
            Assert.AreEqual(9.6f, (right - left) + ColumnWidth, 0.001f);
            Assert.AreEqual(-4.2f, left, 0.001f);
            Assert.AreEqual(4.2f, right, 0.001f);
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
            Assert.AreEqual(0.15f + 0.6f, GridManager.StackY(0, 0.15f, 1.2f), 0.001f);
            Assert.AreEqual(1.2f,
                GridManager.StackY(3, 0.15f, 1.2f) - GridManager.StackY(2, 0.15f, 1.2f),
                0.001f);
            // Top of a full 7-row stack stays under the 8.2 spawn height.
            Assert.Less(GridManager.StackY(6, 0.15f, 1.2f) + 0.6f, 8.2f);
        }
    }
}
