namespace ARInterior.Core
{
    /// <summary>
    /// When to (re)create an AR anchor for an item that has none: only while tracking is stable (never from
    /// poses recorded during tracking loss), with exponential back-off and a bounded number of attempts.
    /// </summary>
    public struct AnchorRetryPolicy
    {
        public const int DefaultMaxAttempts = 5;
        public const float DefaultBaseDelay = 0.5f;

        public int Attempts { get; private set; }
        public float NextAttemptTime { get; private set; }
        public bool GaveUp { get; private set; }

        public bool ShouldAttempt(float now, bool trackingStable) =>
            !GaveUp && trackingStable && now >= NextAttemptTime;

        /// <summary>Records a failed attempt; returns true when the policy has given up.</summary>
        public bool RecordFailure(float now, int maxAttempts = DefaultMaxAttempts, float baseDelay = DefaultBaseDelay)
        {
            Attempts++;
            if (Attempts >= maxAttempts)
            {
                GaveUp = true;
                return true;
            }

            // 0.5, 1, 2, 4 s …
            var delay = baseDelay;
            for (var i = 1; i < Attempts; i++)
                delay *= 2f;
            NextAttemptTime = now + delay;
            return false;
        }

        public void Reset()
        {
            Attempts = 0;
            NextAttemptTime = 0f;
            GaveUp = false;
        }
    }
}
