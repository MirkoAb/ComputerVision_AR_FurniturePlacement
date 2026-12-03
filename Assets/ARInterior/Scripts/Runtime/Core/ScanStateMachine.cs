namespace ARInterior.Core
{
    /// <summary>User-facing state of the continuous room scan (status capsule).</summary>
    public enum ScanPhase
    {
        /// <summary>The device cannot run AR at all.</summary>
        Unavailable = 0,
        /// <summary>The AR session is starting and has not tracked yet.</summary>
        Initializing = 1,
        /// <summary>Tracking; planes (and LiDAR geometry where supported) are collected continuously.</summary>
        Scanning = 2,
        /// <summary>Tracking was lost after it had worked; collected geometry is kept, scanning continues on recovery.</summary>
        TrackingLost = 3,
        /// <summary>The app is in the background; ARKit pauses the session and resumes it on return.</summary>
        Paused = 4
    }

    /// <summary>What the device can contribute to the scan.</summary>
    public enum ScanCapability
    {
        Checking = 0,
        /// <summary>ARKit Scene Reconstruction (LiDAR mesh) plus plane detection.</summary>
        LiDAR = 1,
        /// <summary>No meshing subsystem: AR Foundation plane detection only (fallback).</summary>
        PlanesOnly = 2,
        Unsupported = 3
    }

    /// <summary>AR tracking as seen by the scan state machine.</summary>
    public enum ScanTracking
    {
        Unavailable = 0,
        Starting = 1,
        Tracking = 2,
        Lost = 3
    }

    /// <summary>Per-update inputs of <see cref="ScanStateMachine"/>.</summary>
    public readonly struct ScanInputs
    {
        public ScanInputs(ScanTracking tracking, bool appPaused = false)
        {
            Tracking = tracking;
            AppPaused = appPaused;
        }

        public ScanTracking Tracking { get; }
        public bool AppPaused { get; }
    }

    /// <summary>
    /// Continuous scan: there is no start, finish or resume. Scanning is simply what happens while the AR session
    /// tracks. The machine only names the current situation: Initializing until tracking has worked once, then
    /// Scanning, with TrackingLost and Paused as temporary states that never discard data. UI actions (menus,
    /// selection, sheets) are not inputs, so they cannot stop the scan.
    /// </summary>
    public sealed class ScanStateMachine
    {
        public ScanPhase Phase { get; private set; } = ScanPhase.Initializing;

        /// <summary>True once tracking has worked at least once in this session.</summary>
        public bool HasTracked { get; private set; }

        /// <summary>Advances the machine. Returns true when <see cref="Phase"/> changed.</summary>
        public bool Update(in ScanInputs inputs)
        {
            var previous = Phase;
            if (inputs.Tracking == ScanTracking.Unavailable)
                Phase = ScanPhase.Unavailable;
            else if (inputs.AppPaused)
                Phase = ScanPhase.Paused;
            else if (inputs.Tracking == ScanTracking.Tracking)
            {
                HasTracked = true;
                Phase = ScanPhase.Scanning;
            }
            else
            {
                Phase = HasTracked ? ScanPhase.TrackingLost : ScanPhase.Initializing;
            }

            return Phase != previous;
        }
    }

    /// <summary>Status texts for the scan capsule (pure, unit tested).</summary>
    public static class ScanStatusText
    {
        public static string Title(ScanPhase phase, ScanCapability capability)
        {
            switch (phase)
            {
                case ScanPhase.Unavailable: return "AR Unavailable";
                case ScanPhase.Initializing: return "Starting AR…";
                case ScanPhase.Scanning: return capability == ScanCapability.LiDAR ? "LiDAR · Scanning" : "Scanning";
                case ScanPhase.TrackingLost: return "Tracking Lost";
                case ScanPhase.Paused: return "Paused";
                default: return string.Empty;
            }
        }
    }
}
