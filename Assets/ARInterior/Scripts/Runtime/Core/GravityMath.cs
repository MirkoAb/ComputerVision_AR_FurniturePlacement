using UnityEngine;

namespace ARInterior.Core
{
    /// <summary>
    /// Settling furniture onto the surface below it. An item above its support falls with constant acceleration
    /// (free fall); an item below it (sunk into the floor) rises to the surface at a fixed speed.
    /// </summary>
    public static class GravityMath
    {
        public const float SettledTolerance = 0.005f;

        /// <summary>Advances one frame. Returns true when <paramref name="y"/> has reached <paramref name="targetY"/>.</summary>
        public static bool Step(float currentY, float targetY, ref float velocity, float deltaTime, float gravity,
            float riseSpeed, out float y)
        {
            deltaTime = Mathf.Max(0f, deltaTime);
            if (currentY < targetY)
            {
                y = Mathf.MoveTowards(currentY, targetY, Mathf.Max(0.01f, riseSpeed) * deltaTime);
                velocity = 0f;
            }
            else
            {
                velocity += Mathf.Max(0.1f, gravity) * deltaTime;
                y = Mathf.Max(targetY, currentY - velocity * deltaTime);
            }

            if (Mathf.Abs(y - targetY) > 1e-4f)
                return false;
            y = targetY;
            return true;
        }

        /// <summary>True when an item at <paramref name="currentY"/> already rests on a support at <paramref name="supportY"/>.</summary>
        public static bool IsSettled(float currentY, float supportY) => Mathf.Abs(currentY - supportY) <= SettledTolerance;
    }
}
