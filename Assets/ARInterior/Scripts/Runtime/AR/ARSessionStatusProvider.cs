using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using ARInterior.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARInterior.AR
{
    /// <summary>
    /// Translates the AR session state, the not-tracking reason, the number of detected planes and the verified
    /// depth/occlusion state into the status pill, the scanning guidance and the diagnostics panel. Polls at a low
    /// rate because the not-tracking reason has no change event.
    ///
    /// Occlusion is reported as active only from runtime evidence: occlusion frames with a depth texture keep
    /// arriving, their shader keywords are applied to the camera-background material (which then writes real-world
    /// depth into the depth buffer) and a sparse sample of the depth image contains valid distances.
    /// </summary>
    public sealed class ARSessionStatusProvider : ExperienceStatusProvider
    {
        [SerializeField] ARPlaneManager m_PlaneManager;
        [SerializeField] AROcclusionManager m_OcclusionManager;
        [SerializeField] ARCameraBackground m_CameraBackground;
        [SerializeField, Range(0.05f, 2f)] float m_PollInterval = 0.25f;
        [Tooltip("Seconds between sparse CPU samples of the depth image (validity check only, a few dozen pixels).")]
        [SerializeField, Range(0.25f, 10f)] float m_DepthSampleInterval = 0.5f;
        [SerializeField, Range(3, 16)] int m_DepthSampleGrid = 7;

        const int k_StaleFrames = OcclusionEvaluator.DefaultStaleFrameThreshold;

        ARCameraManager m_CameraManager;
        bool m_OcclusionSubscribed;
        [Tooltip("Push real-world depth back by the background material's margin before depth testing (see shader).")]
        [SerializeField] bool m_UseOcclusionMargin = true;
        [Tooltip("iOS camera-background material (ARKit copy with margin + people mask). Android uses the material " +
                 "assigned on ARCameraBackground (ARCore copy with margin).")]
        [SerializeField] Material m_IOSBackgroundMaterial;
        static readonly int k_MarginScaleId = Shader.PropertyToID("_ARInteriorDepthMarginScale");
        float m_NextPoll;
        float m_NextDepthSample;
        bool m_HasTrackedBefore;
        DepthState m_LastDepth = DepthState.Unknown;
        ARSessionState m_LastLoggedSession = ARSessionState.None;

        // Evidence gathered from AR Foundation events (no per-frame allocations).
        readonly List<string> m_FrameKeywords = new List<string>(4);
        int m_LastDepthFrame = -1;
        int m_DepthFrameCount;
        long m_LastCameraTimestampNs;
        long m_LastSyncDeltaNs;
        bool m_HasSyncDelta;
        float m_ValidDepthFraction = -1f;
        float m_MedianSampleDepth;
        float m_CenterDepth = -1f;
        float m_NearestDepth = -1f;
        Vector2Int m_DepthDimensions;
        string m_DepthFormat = "-";
        bool m_LoggedDepthInfo;
        readonly float[] m_SampleBuffer = new float[256];

        public override bool IsDemo => false;

        public DepthState Depth => m_LastDepth;

        public void Configure(ARPlaneManager planeManager, AROcclusionManager occlusionManager = null,
            ARCameraBackground cameraBackground = null)
        {
            m_PlaneManager = planeManager;
            m_OcclusionManager = occlusionManager;
            m_CameraBackground = cameraBackground;
        }

        public void SetIOSBackgroundMaterial(Material material) => m_IOSBackgroundMaterial = material;

        void Awake()
        {
            if (m_CameraBackground == null && m_OcclusionManager != null)
                m_CameraBackground = m_OcclusionManager.GetComponent<ARCameraBackground>();
            if (m_CameraBackground != null)
            {
                m_CameraManager = m_CameraBackground.GetComponent<ARCameraManager>();
#if UNITY_IOS && !UNITY_EDITOR
                // ARKit: platform-specific copy of the background shader (margin + people mask).
                m_CameraBackground.useCustomMaterial = m_IOSBackgroundMaterial != null;
                m_CameraBackground.customMaterial = m_IOSBackgroundMaterial;
#elif !UNITY_ANDROID && !UNITY_EDITOR
                // The scene's margin material is a copy of ARCore's background shader; other platforms use their own.
                // (Never in the Editor: there the active build target, not the device, defines UNITY_ANDROID/IOS.)
                m_CameraBackground.useCustomMaterial = false;
#endif
            }

            Shader.SetGlobalFloat(k_MarginScaleId, m_UseOcclusionMargin ? 1f : 0f);
        }

        void OnEnable()
        {
            ARSession.stateChanged += OnSessionStateChanged;
            if (m_PlaneManager != null)
                m_PlaneManager.trackablesChanged.AddListener(OnPlanesChanged);
            UpdateOcclusionSubscription();
            if (m_CameraManager != null)
                m_CameraManager.frameReceived += OnCameraFrame;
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
            SetOcclusionSubscription(false);
            if (m_CameraManager != null)
                m_CameraManager.frameReceived -= OnCameraFrame;
        }

        // AR Foundation 6.6 raises a final frameReceived when the occlusion manager is disabled and dereferences its
        // subsystem without a null check, so a listener attached while no occlusion subsystem exists (Editor, devices
        // without ARCore) causes a NullReferenceException. Listen only while a subsystem is running.
        void UpdateOcclusionSubscription() =>
            SetOcclusionSubscription(m_OcclusionManager != null && m_OcclusionManager.subsystem != null);

        void SetOcclusionSubscription(bool subscribe)
        {
            if (m_OcclusionManager == null || subscribe == m_OcclusionSubscribed)
                return;
            if (subscribe)
                m_OcclusionManager.frameReceived += OnOcclusionFrame;
            else
                m_OcclusionManager.frameReceived -= OnOcclusionFrame;
            m_OcclusionSubscribed = subscribe;
        }

        void Update()
        {
            if (Time.unscaledTime >= m_NextDepthSample)
            {
                m_NextDepthSample = Time.unscaledTime + m_DepthSampleInterval;
                SampleDepthImage();
            }

            if (Time.unscaledTime < m_NextPoll)
                return;
            m_NextPoll = Time.unscaledTime + m_PollInterval;
            UpdateOcclusionSubscription();
            Evaluate();
        }

        void OnSessionStateChanged(ARSessionStateChangedEventArgs args) => Evaluate();

        void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args) => Evaluate();

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            if (args.timestampNs.HasValue)
                m_LastCameraTimestampNs = args.timestampNs.Value;
        }

        void OnOcclusionFrame(AROcclusionFrameEventArgs args)
        {
            var hasTexture = args.externalTextures != null && args.externalTextures.Count > 0;
            if (!hasTexture)
                return;

            m_LastDepthFrame = Time.frameCount;
            m_DepthFrameCount++;
            m_FrameKeywords.Clear();
            var enabled = args.shaderKeywords.enabledKeywords;
            if (enabled != null)
            {
                for (var i = 0; i < enabled.Count; i++)
                    m_FrameKeywords.Add(enabled[i]);
            }

            if (args.TryGetTimestamp(out var depthTimestamp) && m_LastCameraTimestampNs != 0)
            {
                m_LastSyncDeltaNs = depthTimestamp - m_LastCameraTimestampNs;
                m_HasSyncDelta = true;
            }
        }

        /// <summary>
        /// Reads a sparse grid of the latest depth image directly from its CPU plane (no conversion) to verify that it
        /// contains valid distances. Runs once per <see cref="m_DepthSampleInterval"/>, not per frame.
        /// </summary>
        void SampleDepthImage()
        {
            if (m_OcclusionManager == null || !m_OcclusionManager.isActiveAndEnabled || m_OcclusionManager.subsystem == null)
                return;
            if (m_LastDepthFrame < 0 || Time.frameCount - m_LastDepthFrame > k_StaleFrames)
                return;
            if (!m_OcclusionManager.TryAcquireEnvironmentDepthCpuImage(out var image))
                return;

            using (image)
            {
                if (!image.valid || image.planeCount < 1)
                    return;
                var format = image.format;
                var bytesPerValue = format == XRCpuImage.Format.DepthFloat32 ? 4 : format == XRCpuImage.Format.DepthUint16 ? 2 : 0;
                m_DepthDimensions = image.dimensions;
                m_DepthFormat = format.ToString();
                if (bytesPerValue == 0)
                {
                    m_ValidDepthFraction = -1f;
                    return;
                }

                var plane = image.GetPlane(0);
                var data = plane.data;
                var grid = Mathf.Clamp(m_DepthSampleGrid, 3, 16);
                int valid = 0, total = 0;
                var centerIndex = grid / 2;
                m_CenterDepth = -1f;
                m_NearestDepth = -1f;
                for (var gy = 0; gy < grid; gy++)
                {
                    var y = (int)((gy + 0.5f) / grid * image.height);
                    for (var gx = 0; gx < grid; gx++)
                    {
                        var x = (int)((gx + 0.5f) / grid * image.width);
                        var offset = y * plane.rowStride + x * plane.pixelStride;
                        if (offset < 0 || offset + bytesPerValue > data.Length)
                            continue;
                        float metres;
                        if (bytesPerValue == 4)
                            metres = BitConverter.Int32BitsToSingle(data[offset] | (data[offset + 1] << 8) |
                                                                    (data[offset + 2] << 16) | (data[offset + 3] << 24));
                        else
                            metres = (data[offset] | (data[offset + 1] << 8)) * 0.001f;
                        total++;
                        if (metres > 0f && !float.IsNaN(metres) && !float.IsInfinity(metres))
                        {
                            m_SampleBuffer[valid++] = metres;
                            if (m_NearestDepth < 0f || metres < m_NearestDepth)
                                m_NearestDepth = metres;
                            if (gx == centerIndex && gy == centerIndex)
                                m_CenterDepth = metres;
                        }
                    }
                }

                m_ValidDepthFraction = total > 0 ? (float)valid / total : -1f;
                if (valid > 0)
                {
                    Array.Sort(m_SampleBuffer, 0, valid);
                    m_MedianSampleDepth = m_SampleBuffer[valid / 2];
                }

                if (!m_LoggedDepthInfo)
                {
                    m_LoggedDepthInfo = true;
                    Debug.Log($"[ARInterior] Depth image {image.width}x{image.height} {format}, valid samples " +
                              $"{m_ValidDepthFraction:P0}, median {m_MedianSampleDepth:F2} m, keywords [{string.Join(",", m_FrameKeywords)}], " +
                              $"depth-camera dt {(m_HasSyncDelta ? (m_LastSyncDeltaNs / 1e6).ToString("F1") + " ms" : "n/a")}", this);
                }
            }
        }

        void Evaluate()
        {
            var state = ARSession.state;
            if (state == ARSessionState.SessionTracking)
                m_HasTrackedBefore = true;
            if (state != m_LastLoggedSession)
            {
                Debug.Log($"[ARInterior] AR session: {m_LastLoggedSession} -> {state} ({ARSession.notTrackingReason})", this);
                m_LastLoggedSession = state;
            }

            // Walls are detected for the scan model, but only horizontal planes make the scene ready for placement.
            var planes = ARPlaneSurfaceProvider.CountHorizontalPlanes(m_PlaneManager);
            var depth = OcclusionEvaluator.Evaluate(CollectOcclusionInputs(), k_StaleFrames);
            if (depth != m_LastDepth)
            {
                // Logged on change only, so occlusion can be diagnosed with `adb logcat -s Unity` without flooding it.
                Debug.Log($"[ARInterior] Occlusion: {m_LastDepth} -> {depth} (frames {m_DepthFrameCount}, valid " +
                          $"{(m_ValidDepthFraction < 0f ? "n/a" : m_ValidDepthFraction.ToString("P0"))})", this);
                m_LastDepth = depth;
            }

            Publish(Describe(state, ARSession.notTrackingReason, planes, m_HasTrackedBefore, depth));
        }

        OcclusionInputs CollectOcclusionInputs()
        {
            var inputs = new OcclusionInputs
            {
                HasManager = m_OcclusionManager != null,
                FramesSinceDepthFrame = m_LastDepthFrame < 0 ? -1 : Time.frameCount - m_LastDepthFrame,
                ValidDepthFraction = m_ValidDepthFraction
            };
            if (!inputs.HasManager)
                return inputs;

            inputs.ManagerEnabled = m_OcclusionManager.isActiveAndEnabled;
            var descriptor = m_OcclusionManager.descriptor;
            inputs.Support = descriptor == null
                ? SupportLevel.Unknown
                : descriptor.environmentDepthImageSupported == Supported.Supported ? SupportLevel.Supported
                : descriptor.environmentDepthImageSupported == Supported.Unsupported ? SupportLevel.Unsupported
                : SupportLevel.Unknown;
            inputs.DepthModeEnabled = m_OcclusionManager.currentEnvironmentDepthMode != EnvironmentDepthMode.Disabled;
            inputs.FrameEnablesKeywords = m_FrameKeywords.Count > 0;

            // ARCameraBackground.material dereferences its camera manager, which is only assigned in its Awake and is
            // meaningless before a camera frame was rendered. backgroundRenderingEnabled covers both conditions.
            var backgroundReady = m_CameraBackground != null && m_CameraBackground.isActiveAndEnabled &&
                                  m_CameraBackground.backgroundRenderingEnabled;
            var material = backgroundReady && m_FrameKeywords.Count > 0 ? m_CameraBackground.material : null;
            var applied = material != null;
            for (var i = 0; applied && i < m_FrameKeywords.Count; i++)
                applied = material.IsKeywordEnabled(m_FrameKeywords[i]);
            inputs.BackgroundAppliesKeywords = applied;
            inputs.BackgroundRendering = backgroundReady &&
                                         m_CameraBackground.currentRenderingMode != XRCameraBackgroundRenderingMode.None;
            return inputs;
        }

        public override void AppendSummary(DiagnosticsSummary summary)
        {
            var state = ARSession.state;
            var reason = ARSession.notTrackingReason;
            summary.Add(DiagnosticsSummary.Tracking, "Session", state.ToString(),
                state == ARSessionState.SessionTracking ? DiagnosticLevel.Good
                : state == ARSessionState.Unsupported ? DiagnosticLevel.Error
                : DiagnosticLevel.Warning);
            var tracking = state != ARSessionState.SessionTracking ? "Not tracking"
                : reason == NotTrackingReason.None ? "Normal"
                : $"Limited ({reason})";
            summary.Add(DiagnosticsSummary.Tracking, "Tracking", tracking,
                tracking == "Normal" ? DiagnosticLevel.Good : DiagnosticLevel.Warning);

            var depth = m_LastDepth;
            summary.Add(DiagnosticsSummary.Occlusion, "Occlusion", DescribeDepth(depth),
                depth == DepthState.Active ? DiagnosticLevel.Good
                : depth == DepthState.Unsupported || depth == DepthState.Off ? DiagnosticLevel.Neutral
                : DiagnosticLevel.Warning);
            if (m_OcclusionManager != null)
            {
                summary.Add(DiagnosticsSummary.Occlusion, "Source",
                    m_OcclusionManager.requestedOcclusionPreferenceMode == OcclusionPreferenceMode.PreferHumanOcclusion
                        ? "People segmentation"
                        : "Environment depth");
                summary.Add(DiagnosticsSummary.Occlusion, "Smoothing",
                    m_OcclusionManager.environmentDepthTemporalSmoothingRequested ? "On" : "Off");
            }

            summary.Add(DiagnosticsSummary.Occlusion, "Margin", m_UseOcclusionMargin ? "On" : "Off");
        }

        public override void AppendDiagnostics(StringBuilder builder)
        {
            builder.Append("Session: ").Append(ARSession.state.ToString()).Append('\n');
            builder.Append("Camera tracking: ")
                .Append(ARSession.state == ARSessionState.SessionTracking && ARSession.notTrackingReason == NotTrackingReason.None
                    ? "Tracking"
                    : m_HasTrackedBefore ? "Tracking Limited" : "Initializing")
                .Append(" (").Append(ARSession.notTrackingReason.ToString()).Append(")\n");
            // Should be 0 for handheld AR; a non-zero value means the virtual camera is shifted from the real one.
            var cameraOffset = m_CameraBackground != null && m_CameraBackground.transform.parent != null
                ? m_CameraBackground.transform.parent.localPosition.y
                : 0f;
            builder.Append("Camera offset: ").Append(cameraOffset.ToString("F2")).Append(" m\n");
            AppendPoseDiagnostics(builder);

            if (m_OcclusionManager == null)
            {
                builder.Append("Depth: no occlusion manager\n");
                return;
            }

            var descriptor = m_OcclusionManager.descriptor;
            builder.Append("Env. depth: ")
                .Append(descriptor == null ? "no subsystem" : descriptor.environmentDepthImageSupported.ToString())
                .Append(" · mode ").Append(m_OcclusionManager.currentEnvironmentDepthMode.ToString())
                .Append(m_OcclusionManager.environmentDepthTemporalSmoothingEnabled ? " (smoothed)" : string.Empty).Append('\n');
            if (descriptor != null && descriptor.humanSegmentationStencilImageSupported != Supported.Unsupported)
                builder.Append("People: stencil ").Append(m_OcclusionManager.currentHumanStencilMode.ToString())
                    .Append(" · depth ").Append(m_OcclusionManager.currentHumanDepthMode.ToString()).Append('\n');
            builder.Append("Source: ").Append(m_OcclusionManager.currentOcclusionPreferenceMode.ToString()).Append('\n');
            builder.Append("Depth texture: ");
            if (m_LastDepthFrame < 0)
                builder.Append("none received");
            else
                builder.Append(m_DepthDimensions.x).Append('x').Append(m_DepthDimensions.y).Append(' ').Append(m_DepthFormat)
                    .Append(" · frames ").Append(m_DepthFrameCount)
                    .Append(" · age ").Append(Time.frameCount - m_LastDepthFrame).Append("f");
            builder.Append('\n');
            builder.Append("Depth values: ");
            if (m_ValidDepthFraction < 0f)
                builder.Append("not sampled");
            else
                builder.Append(Mathf.RoundToInt(m_ValidDepthFraction * 100f)).Append("% valid · median ")
                    .Append(m_MedianSampleDepth.ToString("F2")).Append(" m");
            if (m_HasSyncDelta)
                builder.Append(" · dt ").Append((m_LastSyncDeltaNs / 1e6).ToString("F1")).Append(" ms");
            builder.Append('\n');
            // Point the screen centre at a hand: if this stays at the floor/wall distance, ARCore's depth map does not
            // contain the hand and nothing can be occluded by it.
            builder.Append("Depth at centre: ").Append(m_CenterDepth < 0f ? "invalid" : m_CenterDepth.ToString("F2") + " m")
                .Append(" · nearest ").Append(m_NearestDepth < 0f ? "-" : m_NearestDepth.ToString("F2") + " m").Append('\n');
            var inputs = CollectOcclusionInputs();
            builder.Append("Background: ")
                .Append(m_CameraBackground != null ? m_CameraBackground.currentRenderingMode.ToString() : "missing")
                .Append(inputs.BackgroundAppliesKeywords ? " · depth keyword applied" : " · depth keyword NOT applied").Append('\n');
            builder.Append("Margin: ");
            var backgroundMaterial = m_CameraBackground != null && m_CameraBackground.useCustomMaterial ? m_CameraBackground.customMaterial : null;
            if (backgroundMaterial == null || !backgroundMaterial.HasProperty("_OcclusionMargin"))
                builder.Append("n/a (platform background)");
            else if (!m_UseOcclusionMargin)
                builder.Append("off");
            else
                builder.Append(Mathf.RoundToInt(backgroundMaterial.GetFloat("_OcclusionMargin") * 100f)).Append(" cm + ")
                    .Append(Mathf.RoundToInt(backgroundMaterial.GetFloat("_OcclusionMarginRelative") * 100f)).Append("% of distance");
            builder.Append('\n');
            builder.Append("Occlusion: ").Append(m_LastDepth.ToString());
            var label = OcclusionEvaluator.Label(m_LastDepth);
            if (label.Length > 0)
                builder.Append(" (").Append(label).Append(')');
            builder.Append('\n');
        }

        /// <summary>
        /// Virtual camera orientation and the input controls that drive it. With the phone held upright in portrait the
        /// roll must be ≈ 0°; ±90° means the camera pose is rotated against the screen (grid drawn vertically).
        /// </summary>
        void AppendPoseDiagnostics(StringBuilder builder)
        {
            var cameraTransform = m_CameraBackground != null ? m_CameraBackground.transform : null;
            if (cameraTransform == null)
                return;
            var forward = cameraTransform.forward;
            var pitch = Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            // Roll: angle of the camera's up vector around its forward axis, relative to world up.
            var reference = Vector3.ProjectOnPlane(Vector3.up, forward);
            var roll = reference.sqrMagnitude > 1e-6f
                ? Vector3.SignedAngle(reference.normalized, cameraTransform.up, forward)
                : 0f;
            var corrector = cameraTransform.GetComponent<ARPoseOrientationCorrector>();
            if (corrector != null)
                builder.Append("Pose fix: ").Append(corrector.CorrectionDegrees.ToString("+0;-0;0")).Append("° · ")
                    .Append(corrector.HasMeasured ? "measured" : corrector.GravityAvailable ? "measuring (hold phone upright)" : "no gravity sensor")
                    .Append('\n');
            builder.Append("Pose: pitch ").Append(pitch.ToString("0")).Append("° · roll ").Append(roll.ToString("0"))
                .Append("° · screen ").Append(Screen.orientation.ToString()).Append(' ')
                .Append(Screen.width).Append('x').Append(Screen.height).Append('\n');

            var driver = cameraTransform.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            var action = driver != null ? driver.rotationInput.action : null;
            builder.Append("Pose input: ");
            if (action == null)
            {
                builder.Append("none");
            }
            else
            {
                var controls = action.controls;
                if (controls.Count == 0)
                    builder.Append("no bound control");
                for (var i = 0; i < controls.Count; i++)
                {
                    if (i > 0)
                        builder.Append(", ");
                    builder.Append(controls[i].device.layout).Append('/').Append(controls[i].name);
                }

                builder.Append(action.activeControl != null ? " · active " + action.activeControl.name : string.Empty);
            }

            builder.Append('\n');
        }

        public static string DescribeDepth(DepthState depth) => OcclusionEvaluator.Label(depth);

        bool MarginMaterialActive =>
            m_CameraBackground != null && m_CameraBackground.useCustomMaterial && m_CameraBackground.customMaterial != null &&
            m_CameraBackground.customMaterial.HasProperty("_OcclusionMargin");

        /// <summary>
        /// Switches between environment depth (LiDAR scene depth on iOS, depth-from-motion on Android) and People
        /// Occlusion (ARKit person segmentation: crisp hand/body masks). AR Foundation's background applies one source.
        /// </summary>
        public override bool TryToggleOcclusionSource(out string label)
        {
            label = string.Empty;
            if (m_OcclusionManager == null || m_OcclusionManager.subsystem == null)
                return false;
            var descriptor = m_OcclusionManager.descriptor;
            if (descriptor == null || descriptor.humanSegmentationStencilImageSupported != Supported.Supported)
                return false;
            var preferHuman = m_OcclusionManager.requestedOcclusionPreferenceMode != OcclusionPreferenceMode.PreferHumanOcclusion;
            m_OcclusionManager.requestedOcclusionPreferenceMode = preferHuman
                ? OcclusionPreferenceMode.PreferHumanOcclusion
                : OcclusionPreferenceMode.PreferEnvironmentOcclusion;
            label = preferHuman ? "People" : "Depth";
            Debug.Log($"[ARInterior] Occlusion source: {m_OcclusionManager.requestedOcclusionPreferenceMode}", this);
            return true;
        }

        public override bool TryToggleOcclusionMargin(out bool enabled)
        {
            enabled = false;
            if (!MarginMaterialActive)
                return false;
            m_UseOcclusionMargin = !m_UseOcclusionMargin;
            Shader.SetGlobalFloat(k_MarginScaleId, m_UseOcclusionMargin ? 1f : 0f);
            enabled = m_UseOcclusionMargin;
            Debug.Log($"[ARInterior] Occlusion margin: {enabled}", this);
            return true;
        }

        public override bool TryToggleDepthSmoothing(out bool enabled)
        {
            enabled = false;
            if (m_OcclusionManager == null || m_OcclusionManager.subsystem == null)
                return false;
            var descriptor = m_OcclusionManager.descriptor;
            if (descriptor == null || descriptor.environmentDepthTemporalSmoothingSupported != Supported.Supported)
                return false;
            enabled = !m_OcclusionManager.environmentDepthTemporalSmoothingRequested;
            m_OcclusionManager.environmentDepthTemporalSmoothingRequested = enabled;
            Debug.Log($"[ARInterior] Depth temporal smoothing requested: {enabled}", this);
            return true;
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
                        "This device cannot run AR (ARKit/ARCore). Tap “Demo” to try the furniture tools in a virtual room.",
                        planeCount);
                case ARSessionState.NeedsInstall:
                case ARSessionState.Installing:
                    return new ExperienceStatus(ExperienceState.Installing, "Installing AR services…",
                        "Google Play Services for AR is being installed or updated", planeCount);
                case ARSessionState.Ready:
                case ARSessionState.SessionInitializing:
                    if (hasTrackedBefore)
                        return new ExperienceStatus(ExperienceState.TrackingLimited, "Tracking Limited",
                            DescribeReason(reason, true), planeCount);
                    return new ExperienceStatus(ExperienceState.Scanning, "Initializing tracking…",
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
