using System;
using System.Reflection;
using BlockFall.Environment;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Equipment
{
    /// <summary>
    /// Playfield width for sectors that want a wider (or narrower) drop
    /// zone than the settled base: 8 columns x 1.2 = 9.6 units, column
    /// centres at -4.2..+4.2, camera design rect 16 wide.
    ///
    /// This branch has no SectorDefinition (sectors stream), so the
    /// coordinator hook is: add a playfieldColumns field to
    /// SectorDefinition and call PlayfieldWidthConfig.SetWidth(columns)
    /// BEFORE loading the game scene for that sector (and SetWidth(8)
    /// for base sectors). GridManager.Awake reads Columns from here, so
    /// the grid arrays are sized correctly; calling SetWidth mid-run
    /// only re-frames the camera and clamps, it cannot resize a live
    /// grid. EquipmentEffects re-applies camera framing on scene load.
    ///
    /// Wider than 8 columns also needs the coordinator to move the
    /// delivery zones / companions (base x = +/-6.3 / +/-6.55) outward,
    /// or the outer columns will overlap them.
    /// </summary>
    public static class PlayfieldWidthConfig
    {
        public const int BaseColumns = 8;
        public const float ColumnWidth = 1.2f;
        public const int MinColumns = 6;
        public const int MaxColumns = 12;

        static int columns = BaseColumns;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            columns = BaseColumns;
            Changed = null;
        }

        public static int Columns { get { return columns; } }
        /// <summary>Full drop-zone width in world units (base 9.6).</summary>
        public static float Width { get { return columns * ColumnWidth; } }
        public static float HalfWidth { get { return Width * 0.5f; } }
        /// <summary>Player x clamp: drop zone plus the delivery aprons.
        /// Base: 4.8 + 2.6 = 7.4, matching the original hard clamp.</summary>
        public static float PlayerClampX { get { return HalfWidth + 2.6f; } }
        /// <summary>Camera design width that keeps the whole playfield
        /// plus aprons visible. Base: 9.6 + 6.4 = 16, as shipped.</summary>
        public static float DesignWidth { get { return Width + 6.4f; } }

        public static event Action Changed;

        /// <summary>Set the column count for the next scene load (and
        /// re-frame the camera now if one is live). Clamped 6..12.</summary>
        public static void SetWidth(int newColumns)
        {
            columns = Mathf.Clamp(newColumns, MinColumns, MaxColumns);
            ApplyCameraFraming();
            Action handler = Changed;
            if (handler != null) handler();
        }

        public static void ResetToBase() { SetWidth(BaseColumns); }

        public static float ColumnX(int column)
        {
            return GridManager.ColumnX(column, columns, ColumnWidth);
        }

        /// <summary>
        /// Point the scene CameraFitter at the current design width and
        /// force it to re-apply (its Apply is private and normally only
        /// runs on Awake/resize, hence the reflection call; if that ever
        /// fails the next window resize still picks the width up).
        /// </summary>
        public static void ApplyCameraFraming()
        {
            CameraFitter fitter = UnityEngine.Object.FindFirstObjectByType<CameraFitter>();
            if (fitter == null) return;
            fitter.designWidth = DesignWidth;
            try
            {
                MethodInfo apply = typeof(CameraFitter).GetMethod("Apply",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (apply != null) apply.Invoke(fitter, null);
            }
            catch (Exception)
            {
                // Framing refresh is best-effort; designWidth is set.
            }
        }
    }
}
