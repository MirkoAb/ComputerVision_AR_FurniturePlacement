using System.Collections;
using ARInterior.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARInterior.AR
{
    /// <summary>State of ARCore environment depth, which drives real-world (hand) occlusion.</summary>
    public enum DepthState
    {
        /// <summary>No occlusion manager or the depth subsystem is not running yet; not shown.</summary>
        Unknown = 0,
        /// <summary>The occlusion manager is disabled.</summary>
        Off = 1,
        /// <summary>The device has no ARCore Depth API: virtual objects are always drawn over real ones.</summary>
        Unsupported = 2,
        /// <summary>Depth is requested but no depth image has arrived yet (move the phone to initialise it).</summary>
        Starting = 3,
        /// <summary>Depth images arrive and occlusion is active.</summary>
        Active = 4
    }

    /// <summary>
    /// Translates the AR session state, the not-tracking reason and the number of detected planes into
    /// the status pill text and scanning guidance. Polls at a low rate because the not-tracking reason
    /// has no change event.
    /// </summary>
    public sealed class ARSessionStatusProvider : ExperienceStatusProvider
    {
        [SerializeField] ARPlaneManager m_PlaneManager;
        [SerializeField] AROcclusionManager m_OcclusionManager;
        [SerializeField, Range(0.05f, 2f)] float m_PollInterval = 0.25f;

        float m_NextPoll;
        bool m_HasTrackedBefore;
        DepthState m_LastDepth = DepthState.Unknown;

        public override bool IsDemo => false;

        public DepthState Depth => m_LastDepth;

        public void Configure(ARPlaneManager planeManager, AROcclusionManager occlusionManager = null)
        {
            m_PlaneManager = planeManager;
            m_OcclusionManager = occlusionManager;
        }

        void OnEnable()
        {
            ARSession.stateChanged += OnSessionStateChanged;
            if (m_PlaneManager != null)
                m_PlaneManager.trackablesChanged.AddListener(OnPlanesChanged);
            Evaluate();
        }

        IEnumerator Start()
        {
            // ARSession only checks availability when an XR subsystem exists. Without one (Editor, devices
            // without ARCore) the state would stay None forever, so trigger the check explicitly; it resolves
            // to Unsupported and the HUD can offer the demo scene.
            if (ARSession.state == ARSessionState.None)
                yield return ARSession.CheckAvailability();
            Evaluate();
        }

        void OnDisable()
        {
            ARSession.stateChanged -= OnSessionStateChanged;
            if (m_PlaneManager != null)
                m_PlaneManager.trackablesChanged.RemoveListener(OnPlanesChanged);
        }

        void Update()
        {
            if (Time.unscaledTime < m_NextPoll)
                return;
            m_NextPoll = Time.unscaledTime + m_PollInterval;
            Evaluate();
        }

        void OnSessionStateChanged(ARSessionStateChangedEventArgs args) => Evaluate();

        void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args) => Evaluate();

        void Evaluate()
        {
            var state = ARSession.state;
            if (state == ARSessionState.SessionTracking)
                m_HasTrackedBefore = true;
            var planes = m_PlaneManager != null ? m_PlaneManager.trackables.count : 0;
            var depth = EvaluateDepth();
            if (depth != m_LastDepth)
            {
                // Logged so occlusion can be diagnosed on a device with `adb logcat -s Unity`.
                Debug.Log($"[ARInterior] Environment depth: {m_LastDepth} -> {depth}", this);
                m_LastDepth = depth;
            }
            Publish(Describe(state, ARSession.notTrackingReason, planes, m_HasTrackedBefore, depth));
        }

        DepthState EvaluateDepth()
        {
            if (m_OcclusionManager == null)
                return DepthState.Unknown;
            if (!m_OcclusionManager.isActiveAndEnabled)
                return DepthState.Off;
            var descriptor = m_OcclusionManager.descriptor;
            if (descriptor == null)
                return DepthState.Unknown;
            if (descriptor.environmentDepthImageSupported == Supported.Unsupported)
                return DepthState.Unsupported;
            if (m_OcclusionManager.currentEnvironmentDepthMode == EnvironmentDepthMode.Disabled)
                return DepthState.Starting;
            return m_OcclusionManager.TryGetEnvironmentDepthTexture(out var texture) && texture != null
                ? DepthState.Active
                : DepthState.Starting;
        }

        public static string DescribeDepth(DepthState depth)
        {
            switch (depth)
            {
                case DepthState.Active: return "Depth on";
                case DepthState.Starting: return "Depth…";
                case DepthState.Unsupported: return "No depth";
                case DepthState.Off: return "Depth off";
                default: return string.Empty;
            }
        }

        /// <summary>Pure mapping from AR Foundation state to user-facing status (unit tested).</summary>
        public static ExperienceStatus Describe(ARSessionState state, NotTrackingReason reason, int planeCount,
            bool hasTrackedBefore, DepthState depth = DepthState.Unknown)
        {
            switch (state)
            {
                case ARSessionState.None:
                case ARSessionState.CheckingAvailability:
                    return new ExperienceStatus(ExperienceState.Initializing, "Checking AR support…",
                        "Starting the camera, please wait", planeCount);
                case ARSessionState.Unsupported:
                    return new ExperienceStatus(ExperienceState.Unsupported, "AR not supported",
                        "This device cannot run ARCore. Tap “Demo” to try the furniture tools in a virtual room.",
                        planeCount);
                case ARSessionState.NeedsInstall:
                case ARSessionState.Installing:
                    return new ExperienceStatus(ExperienceState.Installing, "Installing AR services…",
                        "Google Play Services for AR is being installed or updated", planeCount);
                case ARSessionState.Ready:
                case ARSessionState.SessionInitializing:
                    if (hasTrackedBefore)
                        return new ExperienceStatus(ExperienceState.TrackingLimited, "Tracking lost",
                            DescribeReason(reason, true), planeCount);
                    return new ExperienceStatus(ExperienceState.Scanning, "Initialising tracking…",
                        DescribeReason(reason, false), planeCount);
                case ARSessionState.SessionTracking:
                    if (planeCount == 0)
                        return new ExperienceStatus(ExperienceState.Scanning, "Scanning for surfaces",
                            "Point the camera at the floor and move the phone slowly from side to side",
                            planeCount);
                    var surfaces = planeCount == 1 ? "1 surface" : $"{planeCount} surfaces";
                    // The headline pill is narrow: with a depth state the "Tracking" prefix (already shown by
                    // the green dot) gives way to the depth label.
                    var headline = depth == DepthState.Unknown
                        ? $"Tracking · {surfaces}"
                        : $"{surfaces} · {DescribeDepth(depth)}";
                    return new ExperienceStatus(ExperienceState.Ready, headline, string.Empty, planeCount);
                default:
                    return new ExperienceStatus(ExperienceState.Initializing, "Starting AR…", string.Empty, planeCount);
            }
        }

        static string DescribeReason(NotTrackingReason reason, bool lost)
        {
            switch (reason)
            {
                case NotTrackingReason.InsufficientLight:
                    return "Too dark — turn on more lights";
                case NotTrackingReason.InsufficientFeatures:
                    return "Point at textured surfaces such as a rug, a table or a patterned floor";
                case NotTrackingReason.ExcessiveMotion:
                    return "Moving too fast — move the phone more slowly";
                case NotTrackingReason.Relocalizing:
                    return "Restoring tracking — point back at the area you scanned";
                case NotTrackingReason.CameraUnavailable:
                    return "Camera unavailable — close other apps that use the camera";
                case NotTrackingReason.Unsupported:
                    return "Tracking is not supported on this device";
                default:
                    return lost
                        ? "Hold still and point back at the scanned area; your furniture is kept"
                        : "Move your phone slowly to scan the room";
            }
        }
    }
}
