using UnityEngine;

namespace ARInterior.Core
{
    /// <summary>Pure helpers for detecting a camera pose that is rolled by a multiple of 90° against the screen.</summary>
    public static class OrientationMath
    {
        /// <summary>Roll of <paramref name="rotation"/> around its forward axis relative to world up (degrees, −180…180).</summary>
        public static float Roll(Quaternion rotation)
        {
            var forward = rotation * Vector3.forward;
            var reference = Vector3.ProjectOnPlane(Vector3.up, forward);
            if (reference.sqrMagnitude < 1e-6f)
                return 0f;
            return Vector3.SignedAngle(reference.normalized, rotation * Vector3.up, forward);
        }

        /// <summary>Pitch of the forward axis (degrees, −90 = straight down).</summary>
        public static float Pitch(Quaternion rotation) =>
            Mathf.Asin(Mathf.Clamp((rotation * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>Nearest multiple of 90° (−90, 0, 90, 180).</summary>
        public static float SnapToRightAngle(float degrees)
        {
            var snapped = Mathf.Round(Mathf.DeltaAngle(0f, degrees) / 90f) * 90f;
            return snapped <= -180f ? 180f : snapped;
        }

        /// <summary>
        /// Roll of the device itself from the gravity vector in device coordinates (x right, y up): 0 when the phone
        /// is held upright in portrait. Only meaningful when the phone is not lying flat.
        /// </summary>
        public static bool TryDeviceRollFromGravity(Vector3 gravity, out float roll)
        {
            roll = 0f;
            var inPlane = new Vector2(gravity.x, gravity.y);
            if (inPlane.magnitude < 0.5f * Mathf.Max(gravity.magnitude, 1e-3f))
                return false;
            roll = Mathf.Atan2(gravity.x, -gravity.y) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>
        /// Correction (local roll, degrees) that makes the camera's roll agree with the real device roll. Returns
        /// false when the situation is ambiguous (camera looking almost straight up/down).
        /// </summary>
        public static bool TryComputeCorrection(float rawCameraRoll, float devicePitch, float deviceRoll, out float correction)
        {
            correction = 0f;
            // Only calibrate while the phone is held roughly upright and not pointing straight up/down: then the
            // expected roll is ≈ 0° whatever sign convention the gravity sensor uses, and snapping is unambiguous.
            if (Mathf.Abs(devicePitch) > 65f || Mathf.Abs(deviceRoll) > 20f)
                return false;
            correction = SnapToRightAngle(Mathf.DeltaAngle(rawCameraRoll, deviceRoll));
            return true;
        }
    }
}
