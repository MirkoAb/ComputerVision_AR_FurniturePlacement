namespace ARInterior.Core
{
    /// <summary>Runtime state of real-world (depth) occlusion, as verified on the running device.</summary>
    public enum DepthState
    {
        /// <summary>No occlusion manager, or the subsystem has not reported yet; not shown.</summary>
        Unknown = 0,
        /// <summary>The occlusion manager is disabled.</summary>
        Off = 1,
        /// <summary>The device/session has no environment depth: virtual objects are always drawn over real ones.</summary>
        Unsupported = 2,
        /// <summary>Depth is requested but no depth frame has arrived yet (move the phone to initialise it).</summary>
        Starting = 3,
        /// <summary>Depth frames arrive and the camera background renders them into the depth buffer.</summary>
        Active = 4,
        /// <summary>Depth frames arrive, but the background has not (yet) applied them, or they contain no valid values.</summary>
        Available = 5,
        /// <summary>Depth frames arrived before but have stopped (session interruption, tracking loss).</summary>
        Stale = 6
    }

    public enum SupportLevel
    {
        Unknown = 0,
        Supported = 1,
        Unsupported = 2
    }

    /// <summary>Platform-neutral facts collected from the AR occlusion and camera-background components.</summary>
    public struct OcclusionInputs
    {
        public bool HasManager;
        public bool ManagerEnabled;
        public SupportLevel Support;
        /// <summary>The subsystem reports an environment-depth mode other than Disabled.</summary>
        public bool DepthModeEnabled;
        /// <summary>Rendered frames since the last occlusion frame carrying a depth texture; -1 = never.</summary>
        public int FramesSinceDepthFrame;
        /// <summary>The last occlusion frame enabled at least one shader keyword (the platform's depth-occlusion keyword).</summary>
        public bool FrameEnablesKeywords;
        /// <summary>Every keyword enabled by the last occlusion frame is enabled on the camera-background material.</summary>
        public bool BackgroundAppliesKeywords;
        /// <summary>The camera background is being rendered (renderer feature present, rendering mode valid).</summary>
        public bool BackgroundRendering;
        /// <summary>Fraction of sampled depth pixels with a valid (&gt; 0) distance; -1 = not measured yet.</summary>
        public float ValidDepthFraction;
    }

    /// <summary>
    /// Decides the occlusion state from runtime evidence only. "Active" requires depth frames that are fresh,
    /// contain valid values and are applied by the camera background; a configured Depth API alone is not enough.
    /// </summary>
    public static class OcclusionEvaluator
    {
        public const int DefaultStaleFrameThreshold = 90;

        public static DepthState Evaluate(in OcclusionInputs inputs, int staleFrameThreshold = DefaultStaleFrameThreshold)
        {
            if (!inputs.HasManager)
                return DepthState.Unknown;
            if (!inputs.ManagerEnabled)
                return DepthState.Off;
            if (inputs.Support == SupportLevel.Unsupported)
                return DepthState.Unsupported;
            if (inputs.FramesSinceDepthFrame < 0)
                return inputs.Support == SupportLevel.Unknown && !inputs.DepthModeEnabled
                    ? DepthState.Unknown
                    : DepthState.Starting;
            if (inputs.FramesSinceDepthFrame > staleFrameThreshold)
                return DepthState.Stale;
            if (!inputs.FrameEnablesKeywords || !inputs.BackgroundAppliesKeywords || !inputs.BackgroundRendering)
                return DepthState.Available;
            if (inputs.ValidDepthFraction == 0f)
                return DepthState.Available;
            return DepthState.Active;
        }

        /// <summary>Short label for the status pill (spec statuses: Occlusion Active / Depth Available / Depth Unavailable).</summary>
        public static string Label(DepthState depth)
        {
            switch (depth)
            {
                case DepthState.Active: return "Occlusion Active";
                case DepthState.Available: return "Depth Available";
                case DepthState.Starting: return "Depth initializing";
                case DepthState.Unsupported:
                case DepthState.Off:
                case DepthState.Stale: return "Depth Unavailable";
                default: return string.Empty;
            }
        }

        /// <summary>True when real objects can hide virtual furniture right now.</summary>
        public static bool OccludesVirtualContent(DepthState depth) => depth == DepthState.Active;
    }
}
