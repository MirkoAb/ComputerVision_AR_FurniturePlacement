using UnityEngine;

namespace ARInterior.Core
{
    /// <summary>Geometry checks for surfaces found on reconstructed (LiDAR) meshes.</summary>
    public static class SurfaceMath
    {
        /// <summary>True when the surface normal is within <paramref name="maxTiltDegrees"/> of world up.</summary>
        public static bool IsUpwardFacing(Vector3 normal, float maxTiltDegrees)
        {
            if (normal.sqrMagnitude < 1e-8f)
                return false;
            return Vector3.Angle(normal, Vector3.up) <= Mathf.Clamp(maxTiltDegrees, 0f, 90f);
        }

        /// <summary>Floor-aligned pose for a placement indicator: up = world up, forward = camera heading.</summary>
        public static Quaternion FloorRotationFacing(Vector3 cameraForward)
        {
            var flat = Vector3.ProjectOnPlane(cameraForward, Vector3.up);
            return flat.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(flat.normalized, Vector3.up);
        }
    }
}
