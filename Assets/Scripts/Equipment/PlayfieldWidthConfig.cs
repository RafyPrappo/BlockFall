using System;
using System.Reflection;
using BlockFall.Environment;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Equipment
{
    /// <summary>
    /// Playfield width for sectors that want a wider (or narrower) drop
    /// zone than the settled base: 11 columns x 0.95 = 10.45 units,
    /// column centres at -4.75..+4.75, camera design rect 20.8 x 11.7.
    /// (Depth pass: boxes shrank from 1.14 to 0.88 against the ~2.9
    /// Sorter, so columns went 8 x 1.2 -> 11 x 0.95 — smaller boxes,
    /// more of them, slightly wider and airier drop zone. Spacious-
    /// framing pass: grid untouched, camera zoomed out 16.85 x 9.6 ->
    /// 20.8 x 11.7 so the drop zone is ~half the screen width and the
    /// aprons/racking/skyline breathe, Metal Slug-style. HUD is
    /// screen-space overlay, so its size/readability is unchanged.)
    ///
    /// SectorSession applies the width BEFORE loading GameScene
    /// (SectorDefinition.playfieldColumns for sector runs, base 11 for
    /// Endless/Daily), because GridManager.Awake reads Columns from
    /// here to size its arrays; calling SetWidth mid-run only
    /// re-frames the camera and clamps, it cannot resize a live grid.
    /// EquipmentEffects re-applies camera framing on scene load.
    /// Every shipped sector is 11 columns for now.
    ///
    /// Wider than 11 columns also needs the delivery zones /
    /// companions (fixed at x = +/-6.6 / +/-6.85) moved outward, or
    /// the outer columns will overlap them — see docs/EXPANSION.md.
    /// </summary>
    public static class PlayfieldWidthConfig
    {
        public const int BaseColumns = 11;
        public const float ColumnWidth = 0.95f;
        public const int MinColumns = 8;
        public const int MaxColumns = 13;

        static int columns = BaseColumns;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            columns = BaseColumns;
            Changed = null;
        }

        public static int Columns { get { return columns; } }
        /// <summary>Full drop-zone width in world units (base 10.45).</summary>
        public static float Width { get { return columns * ColumnWidth; } }
        public static float HalfWidth { get { return Width * 0.5f; } }
        /// <summary>Player x clamp: drop zone plus the delivery aprons.
        /// Base: 5.225 + 2.6 = 7.825.</summary>
        public static float PlayerClampX { get { return HalfWidth + 2.6f; } }
        /// <summary>Camera design width: playfield plus wide aprons of
        /// breathing space. Base: 10.45 + 10.35 = 20.8 (screen half-
        /// width 10.4 vs player clamp 7.825).</summary>
        public static float DesignWidth { get { return Width + 10.35f; } }
        /// <summary>Camera design height (20.8 x 11.7 = exact 16:9;
        /// view y -0.5..11.2 at FocusY).</summary>
        public const float DesignHeight = 11.7f;
        public const float FocusY = 5.35f;

        public static event Action Changed;

        /// <summary>Set the column count for the next scene load (and
        /// re-frame the camera now if one is live). Clamped 8..13.</summary>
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
            CameraFitter fitter = UnityEngine.Object.FindAnyObjectByType<CameraFitter>();
            if (fitter == null) return;
            // Width AND height/focus: the scene-serialized fitter values
            // predate the spacious framing, so runtime framing must not
            // depend on re-running BlockFall > Apply Everything.
            fitter.designWidth = DesignWidth;
            fitter.designHeight = DesignHeight;
            fitter.focusPoint = new Vector2(0f, FocusY);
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
