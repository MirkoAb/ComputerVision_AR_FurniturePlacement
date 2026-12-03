using ARInterior.Core;
using NUnit.Framework;
using UnityEngine;

namespace ARInterior.Tests
{
    /// <summary>Detection of a camera pose rolled by 90° against the screen (ARKit landscape pose on a portrait app).</summary>
    public class OrientationMathTests
    {
        [TestCase(-94f, -90f)]
        [TestCase(-91f, -90f)]
        [TestCase(3f, 0f)]
        [TestCase(88f, 90f)]
        [TestCase(179f, 180f)]
        [TestCase(-179f, 180f)]
        public void SnapToRightAngle(float input, float expected) =>
            Assert.AreEqual(expected, OrientationMath.SnapToRightAngle(input), 1e-4f);

        [Test]
        public void Roll_OfARolledCamera_IsMeasured()
        {
            var lookingDown = Quaternion.Euler(30f, 20f, 0f);
            Assert.AreEqual(0f, OrientationMath.Roll(lookingDown), 0.5f);
            var rolled = lookingDown * Quaternion.AngleAxis(-91f, Vector3.forward);
            Assert.AreEqual(-91f, OrientationMath.Roll(rolled), 0.5f);
        }

        [Test]
        public void Correction_FromTheDeviceReport_RestoresUprightRoll()
        {
            // Values from the iPhone diagnostics: pitch −24°, roll −94° while the phone was upright.
            var raw = Quaternion.Euler(24f, 0f, 0f) * Quaternion.AngleAxis(-94f, Vector3.forward);
            Assert.IsTrue(OrientationMath.TryComputeCorrection(OrientationMath.Roll(raw), OrientationMath.Pitch(raw), 2f, out var correction));
            Assert.AreEqual(90f, correction);
            var fixedRotation = raw * Quaternion.AngleAxis(correction, Vector3.forward);
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, OrientationMath.Roll(fixedRotation)), 5f);
        }

        [Test]
        public void Correction_IsZero_WhenThePlatformIsAlreadyCorrect()
        {
            var raw = Quaternion.Euler(35f, 120f, 0f);
            Assert.IsTrue(OrientationMath.TryComputeCorrection(OrientationMath.Roll(raw), OrientationMath.Pitch(raw), -5f, out var correction));
            Assert.AreEqual(0f, correction);
        }

        [Test]
        public void Correction_IsNotMeasured_WhenAmbiguous()
        {
            Assert.IsFalse(OrientationMath.TryComputeCorrection(-90f, -80f, 0f, out _), "Phone pointing straight down");
            Assert.IsFalse(OrientationMath.TryComputeCorrection(-90f, -20f, 45f, out _), "Phone tilted sideways");
        }

        [Test]
        public void DeviceRollFromGravity_UprightPortraitIsZero()
        {
            Assert.IsTrue(OrientationMath.TryDeviceRollFromGravity(new Vector3(0f, -1f, 0f), out var roll));
            Assert.AreEqual(0f, roll, 1e-3f);
            Assert.IsFalse(OrientationMath.TryDeviceRollFromGravity(new Vector3(0f, 0f, -1f), out _), "Lying flat");
        }
    }
}
