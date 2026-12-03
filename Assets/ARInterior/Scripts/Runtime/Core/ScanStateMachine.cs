using System;

namespace ARInterior.Core
{
    /// <summary>User-facing phase of a room scan (status indicator and scan button).</summary>
    public enum ScanPhase
    {
        /// <summary>AR works, but the user has not started scanning yet (start screen).</summary>
        Idle = 0,
        /// <summary>The device cannot run AR at all.</summary>
        Unavailable = 1,
        /// <summary>Scan started, the AR session has not reached normal tracking yet.</summary>
        Initializing = 2,
        /// <summary>Tracking; planes (and LiDAR geometry where supported) are being collected.</summary>
        Scanning = 3,
        /// <summary>Finish requested; waiting for the last geometry updates to settle.</summary>
        Processing = 4,
        /// <summary>Scan finished; collected geometry is frozen and still used for raycasts.</summary>
        Completed = 5,
        /// <summary>Tracking was lost after it had started; data is kept and the scan continues on recovery.</summary>
        TrackingLost = 6
    }

    /// <summary>What the device can contribute to a scan.</summary>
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
        public ScanInputs(ScanTracking tracking, float now, float lastGeometryChange)
        {
            Tracking = tracking;
            Now = now;
            LastGeometryChange = lastGeometryChange;
        }

        public ScanTracking Tracking { get; }
        public float Now { get; }

        /// <summary>Time of the last plane or mesh add/update/remove (same clock as <see cref="Now"/>).</summary>
        public float LastGeometryChange { get; }
    }

    /// <summary>
    /// Pure scan lifecycle: Idle → Initializing → Scanning → (finish) Processing → Completed ⇄ (resume) Scanning.
    /// Tracking loss is an overlay: the phase reads TrackingLost while tracking is lost and returns to the
    /// underlying phase afterwards, so no collected data is discarded. Processing ends when geometry has been quiet
    /// for <see cref="QuietTime"/> seconds, or after <see cref="MaxProcessingTime"/> at the latest (ARKit keeps
    /// refining meshes while the phone moves, so a hard upper bound is needed).
    /// </summary>
    public sealed class ScanStateMachine
    {
        public const float DefaultQuietTime = 0.75f;
        public const float DefaultMaxProcessingTime = 4f;

        ScanPhase m_Progress = ScanPhase.Idle;
        float m_ProcessingStarted;

        public ScanStateMachine(float quietTime = DefaultQuietTime, float maxProcessingTime = DefaultMaxProcessingTime)
        {
            QuietTime = Math.Max(0f, quietTime);
            MaxProcessingTime = Math.Max(QuietTime, maxProcessingTime);
        }

        public float QuietTime { get; }
        public float MaxProcessingTime { get; }
        public ScanPhase Phase { get; private set; } = ScanPhase.Idle;
        public bool HasStarted => m_Progress != ScanPhase.Idle;

        /// <summary>The scan's own progress, ignoring the tracking-lost overlay.</summary>
        public ScanPhase UnderlyingPhase => m_Progress;

        /// <summary>Starts the scan (start button). Has no effect once started.</summary>
        public void Begin()
        {
            if (m_Progress == ScanPhase.Idle)
                m_Progress = ScanPhase.Initializing;
        }

        /// <summary>Finish button: only valid while scanning with normal tracking (not during tracking loss).</summary>
        public bool RequestFinish(float now)
        {
            if (m_Progress != ScanPhase.Scanning || Phase != ScanPhase.Scanning)
                return false;
            m_Progress = ScanPhase.Processing;
            m_ProcessingStarted = now;
            return true;
        }

        /// <summary>Resume button: continue collecting geometry after a completed scan.</summary>
        public bool Resume()
        {
            if (m_Progress != ScanPhase.Completed)
                return false;
            m_Progress = ScanPhase.Scanning;
            return true;
        }

        /// <summary>Advances the machine. Returns true when <see cref="Phase"/> changed.</summary>
        public bool Update(in ScanInputs inputs)
        {
            var previous = Phase;
            if (inputs.Tracking == ScanTracking.Unavailable)
            {
                Phase = ScanPhase.Unavailable;
                return Phase != previous;
            }

            if (m_Progress == ScanPhase.Initializing && inputs.Tracking == ScanTracking.Tracking)
                m_Progress = ScanPhase.Scanning;
            if (m_Progress == ScanPhase.Processing && inputs.Tracking == ScanTracking.Tracking && IsSettled(inputs))
                m_Progress = ScanPhase.Completed;

            var lost = inputs.Tracking == ScanTracking.Lost &&
                       m_Progress != ScanPhase.Idle && m_Progress != ScanPhase.Initializing;
            Phase = lost ? ScanPhase.TrackingLost : m_Progress;
            return Phase != previous;
        }

        bool IsSettled(in ScanInputs inputs)
        {
            var elapsed = inputs.Now - m_ProcessingStarted;
            if (elapsed >= MaxProcessingTime)
                return true;
            var quietSince = Math.Max(inputs.LastGeometryChange, m_ProcessingStarted);
            return inputs.Now - quietSince >= QuietTime;
        }
    }

    /// <summary>Texts for the scan indicator, start screen and scan button (pure, unit tested).</summary>
    public static class ScanStatusText
    {
        public static string Title(ScanPhase phase, ScanCapability capability)
        {
            switch (phase)
            {
                case ScanPhase.Idle: return "Ready to Scan";
                case ScanPhase.Unavailable: return "AR Unavailable";
                case ScanPhase.Initializing: return "Initializing";
                case ScanPhase.Scanning: return capability == ScanCapability.LiDAR ? "Scanning · LiDAR" : "Scanning";
                case ScanPhase.Processing: return "Processing";
                case ScanPhase.Completed: return "Scan Complete";
                case ScanPhase.TrackingLost: return "Tracking Lost";
                default: return string.Empty;
            }
        }

        /// <summary>Scan button label; null when the button is hidden.</summary>
        public static string ControlLabel(ScanPhase phase)
        {
            switch (phase)
            {
                case ScanPhase.Initializing:
                case ScanPhase.Scanning:
                case ScanPhase.TrackingLost:
                    return "Finish";
                case ScanPhase.Processing:
                    return "Wait…";
                case ScanPhase.Completed:
                    return "Resume";
                default:
                    return null;
            }
        }

        public static bool ControlInteractable(ScanPhase phase) =>
            phase == ScanPhase.Scanning || phase == ScanPhase.Completed;

        public static string StartDescription(ScanCapability capability)
        {
            switch (capability)
            {
                case ScanCapability.LiDAR:
                    return "LiDAR Scanner found. The room is captured as real 3D geometry.";
                case ScanCapability.PlanesOnly:
                    return "No LiDAR on this device. Floors and tables are found with the camera.";
                case ScanCapability.Unsupported:
                    return "This device cannot run AR. Try the furniture tools in the demo room.";
                default:
                    return "Checking this device…";
            }
        }
    }
}
