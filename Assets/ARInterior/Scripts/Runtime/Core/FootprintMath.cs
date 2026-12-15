using UnityEngine;

namespace ARInterior.Core
{
    /// <summary>
    /// Keeps a whole furniture footprint on one surface. A corner whose support height differs from the support under
    /// the item's centre (it overhangs a table edge, or touches a higher object) pushes the item away from that corner,
    /// so the item slides until all corners stand on the same surface as its centre.
    /// </summary>
    public static class FootprintMath
    {
        /// <summary>
        /// Corners within this height of the centre's support count as standing on the same surface. 10 cm ignores
        /// LiDAR noise, cables, shoes and rugs, but not a real step such as a table top (40–75 cm) or a sofa seat.
        /// </summary>
        public const float SameSurfaceTolerance = 0.10f;

        /// <param name="cornerOffsets">Horizontal offsets (x, z) of the footprint corners from the item centre.</param>
        /// <param name="cornerHeights">Support height under each corner; NaN where no surface was found.</param>
        /// <param name="centerHeight">Support height under the item centre.</param>
        /// <param name="direction">Unit (x, z) direction to slide the item; zero when all corners match.</param>
        /// <returns>True when every corner stands on the centre's surface.</returns>
        public static bool TryGetCorrection(Vector2[] cornerOffsets, float[] cornerHeights, float centerHeight,
            out Vector2 direction)
        {
            direction = Vector2.zero;
            var push = Vector2.zero;
            var allMatch = true;
            for (var i = 0; i < cornerOffsets.Length && i < cornerHeights.Length; i++)
            {
                var h = cornerHeights[i];
                if (!float.IsNaN(h) && Mathf.Abs(h - centerHeight) <= SameSurfaceTolerance)
                    continue;
                allMatch = false;
                push -= cornerOffsets[i];
            }

            if (allMatch)
                return true;
            if (push.sqrMagnitude > 1e-8f)
                direction = push.normalized;
            return false;
        }
    }
}
