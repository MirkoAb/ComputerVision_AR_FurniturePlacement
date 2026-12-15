using ARInterior.Core;
using NUnit.Framework;

namespace ARInterior.Tests
{
    /// <summary>Furniture released in the air falls onto the surface; furniture below the floor rises onto it.</summary>
    public class GravityMathTests
    {
        [Test]
        public void ItemAboveSurface_FallsWithAcceleration_AndLandsExactly()
        {
            float y = 1f, v = 0f;
            var steps = 0;
            var previousDrop = 0f;
            while (!GravityMath.Step(y, 0f, ref v, 1f / 60f, 9.81f, 1.5f, out var next))
            {
                var drop = y - next;
                Assert.Greater(drop, previousDrop - 1e-6f, "falling speeds up");
                previousDrop = drop;
                y = next;
                Assert.Less(++steps, 120, "1 m free fall takes about 0.45 s");
            }
            Assert.Greater(steps, 20);
        }

        [Test]
        public void ItemBelowSurface_RisesOntoIt()
        {
            float v = 0f;
            Assert.IsFalse(GravityMath.Step(-0.10f, 0f, ref v, 0.02f, 9.81f, 1.5f, out var y));
            Assert.AreEqual(-0.07f, y, 1e-4f);
            Assert.IsTrue(GravityMath.Step(-0.01f, 0f, ref v, 0.02f, 9.81f, 1.5f, out y));
            Assert.AreEqual(0f, y);
        }

        [Test]
        public void SettledWithinHalfACentimetre()
        {
            Assert.IsTrue(GravityMath.IsSettled(0.003f, 0f));
            Assert.IsFalse(GravityMath.IsSettled(0.02f, 0f));
        }
    }
}
