using ARInterior.Core;
using NUnit.Framework;
using UnityEngine;

namespace ARInterior.Tests
{
    /// <summary>A chair with one leg over a table edge slides back until all legs stand on the table.</summary>
    public class FootprintMathTests
    {
        static readonly Vector2[] Square =
        {
            new Vector2(-0.2f, -0.2f), new Vector2(0.2f, -0.2f), new Vector2(-0.2f, 0.2f), new Vector2(0.2f, 0.2f)
        };

        [Test]
        public void AllCornersOnTheSameSurface_NeedNoCorrection()
        {
            Assert.IsTrue(FootprintMath.TryGetCorrection(Square, new[] { 0.75f, 0.76f, 0.74f, 0.75f }, 0.75f, out var d));
            Assert.AreEqual(Vector2.zero, d);
        }

        [Test]
        public void SmallBumpsUnderACorner_AreIgnored()
        {
            // A shoe or LiDAR noise 6 cm high under one leg is not a different surface.
            Assert.IsTrue(FootprintMath.TryGetCorrection(Square, new[] { 0f, 0.06f, -0.02f, 0.01f }, 0f, out _));
        }

        [Test]
        public void CornerOverTheTableEdge_PushesTheItemBackOntoTheTable()
        {
            // +x/+z corner hangs over the floor (0 m) while the centre is on the table (0.75 m).
            Assert.IsFalse(FootprintMath.TryGetCorrection(Square, new[] { 0.75f, 0.75f, 0.75f, 0f }, 0.75f, out var d));
            Assert.Less(d.x, 0f);
            Assert.Less(d.y, 0f);
            Assert.AreEqual(1f, d.magnitude, 1e-4f);
        }

        [Test]
        public void CornerWithoutAnySurface_AlsoPushesInwards()
        {
            Assert.IsFalse(FootprintMath.TryGetCorrection(Square, new[] { float.NaN, 0f, float.NaN, 0f }, 0f, out var d));
            Assert.Greater(d.x, 0.99f, "the two -x corners have no floor: slide towards +x");
        }
    }
}
