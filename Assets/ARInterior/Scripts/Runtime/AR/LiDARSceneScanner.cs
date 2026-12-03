using System.Text;
using ARInterior.Core;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace ARInterior.AR
{
    /// <summary>
    /// Room scan with ARKit Scene Reconstruction (LiDAR) through AR Foundation's <see cref="ARMeshManager"/>, with a
    /// fallback to plane detection on devices without a meshing subsystem (non-LiDAR iPhones, Android/ARCore).
    ///
    /// Geometry and visualisation are separate: the mesh prefab carries a MeshFilter and a MeshCollider (on the
    /// ScanMesh layer, used for raycasts) and a MeshRenderer that is disabled. Hiding the mesh therefore never stops
    /// geometry generation; a developer preview can be switched on from the diagnostics panel.
    ///
    /// The ARMeshManager stays disabled until the user starts the scan, runs while scanning/processing and is
    /// disabled again when the scan completes: existing meshes and their colliders are kept (frozen), which ends
    /// the continuous meshing cost during long sessions. "Resume" restarts meshing and ARKit continues refining
    /// the same chunks.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LiDARSceneScanner : SceneScanProvider
    {
        [SerializeField] ARMeshManager m_MeshManager;
        [SerializeField] ARPlaneManager m_PlaneManager;
        [SerializeField] AROcclusionManager m_OcclusionManager;
        [Tooltip("Processing ends after the geometry has not changed for this long (seconds).")]
        [SerializeField, Range(0.2f, 3f)] float m_QuietTime = ScanStateMachine.DefaultQuietTime;
        [Tooltip("Processing ends after this long at the latest (seconds); ARKit refines meshes while the phone moves.")]
        [SerializeField, Range(1f, 10f)] float m_MaxProcessingTime = ScanStateMachine.DefaultMaxProcessingTime;
        [Tooltip("Without any mesh after this much tracking time (seconds) the device is treated as non-LiDAR.")]
        [SerializeField, Range(2f, 20f)] float m_FirstMeshTimeout = 6f;
        [SerializeField, Range(0.05f, 1f)] float m_PollInterval = 0.1f;
        [SerializeField] bool m_KeepScreenAwakeWhileScanning = true;

        ScanStateMachine m_Machine;
        ScanCapability m_Capability = ScanCapability.Checking;
        ScanPhase m_PublishedPhase = ScanPhase.Idle;
        ScanCapability m_PublishedCapability = ScanCapability.Checking;
        bool m_HasPublished;
        float m_NextPoll;
        float m_LastGeometryChange;
        float m_TrackingSince = -1f;
        float m_FirstMeshTime = -1f;
        bool m_PreviewVisible;
        bool m_SleepOverridden;
        int m_MeshesAdded, m_MeshesUpdated, m_MeshesRemoved;
        int m_ChangesInWindow;
        float m_WindowStart;
        float m_ChangesPerSecond;

        public override ScanPhase Phase => m_Machine != null ? m_Machine.Phase : ScanPhase.Idle;
        public override ScanCapability Capability => m_Capability;
        public ARMeshManager MeshManager => m_MeshManager;
        public bool HasStarted => m_Machine != null && m_Machine.HasStarted;
        public bool IsMeshing => m_MeshManager != null && m_MeshManager.isActiveAndEnabled &&
                                 m_MeshManager.subsystem != null && m_MeshManager.subsystem.running;
        public bool HasReceivedGeometry => m_FirstMeshTime >= 0f;
        public int MeshCount => m_MeshManager != null ? m_MeshManager.meshes.Count : 0;
        public bool GeometryPreviewVisible => m_PreviewVisible;

        public void Configure(ARMeshManager meshManager, ARPlaneManager planeManager, AROcclusionManager occlusionManager)
        {
            m_MeshManager = meshManager;
            m_PlaneManager = planeManager;
            m_OcclusionManager = occlusionManager;
        }

        void Awake()
        {
            m_Machine = new ScanStateMachine(m_QuietTime, m_MaxProcessingTime);
            if (m_MeshManager == null || m_PlaneManager == null)
                Debug.LogError($"{nameof(LiDARSceneScanner)} on '{name}' needs an ARMeshManager and an ARPlaneManager.", this);
        }

        void OnEnable()
        {
            if (m_MeshManager != null)
                m_MeshManager.meshInfosChanged.AddListener(OnMeshesChanged);
            if (m_PlaneManager != null)
                m_PlaneManager.trackablesChanged.AddListener(OnPlanesChanged);
            ARSession.stateChanged += OnSessionStateChanged;
            m_WindowStart = Time.unscaledTime;
            Poll();
        }

        void OnDisable()
        {
            if (m_MeshManager != null)
                m_MeshManager.meshInfosChanged.RemoveListener(OnMeshesChanged);
            if (m_PlaneManager != null)
                m_PlaneManager.trackablesChanged.RemoveListener(OnPlanesChanged);
            ARSession.stateChanged -= OnSessionStateChanged;
            SetKeepAwake(false);
        }

        void Update()
        {
            var now = Time.unscaledTime;
            if (now - m_WindowStart >= 1f)
            {
                m_ChangesPerSecond = m_ChangesInWindow / (now - m_WindowStart);
                m_ChangesInWindow = 0;
                m_WindowStart = now;
            }

            if (now < m_NextPoll)
                return;
            m_NextPoll = now + m_PollInterval;
            Poll();
        }

        // ------------------------------------------------------------------ commands

        public override void BeginScan()
        {
            if (m_Machine == null || m_Machine.HasStarted)
                return;
            m_Machine.Begin();
            Debug.Log($"[ARInterior] Scan started ({m_Capability}).", this);
            Poll();
        }

        public override bool FinishScan()
        {
            if (m_Machine == null || !m_Machine.RequestFinish(Time.unscaledTime))
                return false;
            Debug.Log($"[ARInterior] Scan finishing: {MeshCount} mesh chunks, {CountTriangles()} triangles.", this);
            Poll();
            return true;
        }

        public override bool ResumeScan()
        {
            if (m_Machine == null || !m_Machine.Resume())
                return false;
            Debug.Log("[ARInterior] Scan resumed.", this);
            Poll();
            return true;
        }

        public override bool TryToggleGeometryPreview(out bool visible)
        {
            visible = m_PreviewVisible;
            if (m_MeshManager == null || m_Capability != ScanCapability.LiDAR)
                return false;
            m_PreviewVisible = !m_PreviewVisible;
            foreach (var meshFilter in m_MeshManager.meshes)
                ApplyPreview(meshFilter);
            visible = m_PreviewVisible;
            return true;
        }

        // ------------------------------------------------------------------ state

        void OnSessionStateChanged(ARSessionStateChangedEventArgs args) => Poll();

        void Poll()
        {
            if (m_Machine == null)
                return;
            var now = Time.unscaledTime;
            var tracking = ReadTracking();
            if (tracking == ScanTracking.Tracking)
            {
                if (m_TrackingSince < 0f)
                    m_TrackingSince = now;
            }
            else if (tracking != ScanTracking.Lost)
            {
                m_TrackingSince = -1f;
            }

            UpdateCapability(now);
            m_Machine.Update(new ScanInputs(tracking, now, m_LastGeometryChange));
            ApplyMeshing();
            SetKeepAwake(m_KeepScreenAwakeWhileScanning && m_Machine.HasStarted && Phase != ScanPhase.Unavailable);
            PublishIfChanged();
        }

        static ScanTracking ReadTracking()
        {
            switch (ARSession.state)
            {
                case ARSessionState.Unsupported:
                    return ScanTracking.Unavailable;
                case ARSessionState.SessionTracking:
                    return ARSession.notTrackingReason == NotTrackingReason.None ? ScanTracking.Tracking : ScanTracking.Lost;
                case ARSessionState.SessionInitializing:
                    // Also reported while ARKit relocalizes after an interruption (app switch, camera blocked).
                    return ScanTracking.Lost;
                default:
                    return ScanTracking.Starting;
            }
        }

        /// <summary>
        /// LiDAR is decided from the running XR loader, never assumed: the meshing subsystem must exist, and the
        /// device must either report scene depth support (LiDAR on ARKit) or actually deliver meshes. A meshing
        /// subsystem that delivers nothing within <see cref="m_FirstMeshTimeout"/> seconds of tracking falls back
        /// to plane detection.
        /// </summary>
        void UpdateCapability(float now)
        {
            var state = ARSession.state;
            if (state == ARSessionState.Unsupported)
            {
                m_Capability = ScanCapability.Unsupported;
                return;
            }

            if (state < ARSessionState.Ready)
                return; // subsystems are not created yet

            if (HasReceivedGeometry)
            {
                m_Capability = ScanCapability.LiDAR;
                return;
            }

            if (!HasMeshSubsystem())
            {
                m_Capability = ScanCapability.PlanesOnly;
                return;
            }

            var depth = SceneDepthSupport();
            if (depth == Supported.Unsupported)
                m_Capability = ScanCapability.PlanesOnly;
            else if (depth == Supported.Supported)
                m_Capability = ScanCapability.LiDAR;
            else if (m_Machine.HasStarted && m_TrackingSince >= 0f && now - m_TrackingSince > m_FirstMeshTimeout)
                m_Capability = ScanCapability.PlanesOnly;
            else
                m_Capability = ScanCapability.Checking;
        }

        static bool HasMeshSubsystem()
        {
            var settings = XRGeneralSettings.Instance;
            var manager = settings != null ? settings.Manager : null;
            var loader = manager != null ? manager.activeLoader : null;
            return loader != null && loader.GetLoadedSubsystem<XRMeshSubsystem>() != null;
        }

        Supported SceneDepthSupport()
        {
            if (m_OcclusionManager == null)
                return Supported.Unknown;
            var descriptor = m_OcclusionManager.descriptor;
            return descriptor == null ? Supported.Unknown : descriptor.environmentDepthImageSupported;
        }

        /// <summary>Meshing runs while a scan collects data (also while tracking is temporarily lost).</summary>
        void ApplyMeshing()
        {
            if (m_MeshManager == null)
                return;
            var collecting = m_Machine.UnderlyingPhase == ScanPhase.Initializing ||
                             m_Machine.UnderlyingPhase == ScanPhase.Scanning ||
                             m_Machine.UnderlyingPhase == ScanPhase.Processing;
            var capable = m_Capability == ScanCapability.LiDAR || m_Capability == ScanCapability.Checking;
            var wanted = collecting && capable && Phase != ScanPhase.Unavailable;
            if (m_MeshManager.enabled == wanted)
                return;
            m_MeshManager.enabled = wanted;
            Debug.Log($"[ARInterior] Scene reconstruction {(wanted ? "started" : "paused")} " +
                      $"(phase {Phase}, {m_Capability}, {MeshCount} chunks).", this);
        }

        void SetKeepAwake(bool keepAwake)
        {
            if (keepAwake == m_SleepOverridden)
                return;
            m_SleepOverridden = keepAwake;
            Screen.sleepTimeout = keepAwake ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
        }

        void PublishIfChanged()
        {
            if (m_HasPublished && m_PublishedPhase == Phase && m_PublishedCapability == m_Capability)
                return;
            if (m_HasPublished && m_PublishedPhase != Phase)
                Debug.Log($"[ARInterior] Scan phase: {m_PublishedPhase} -> {Phase} ({m_Capability})", this);
            m_HasPublished = true;
            m_PublishedPhase = Phase;
            m_PublishedCapability = m_Capability;
            RaiseScanStateChanged();
        }

        // ------------------------------------------------------------------ geometry events

        void OnMeshesChanged(ARMeshInfosChangedEventArgs args)
        {
            var now = Time.unscaledTime;
            var added = args.added.Count;
            var updated = args.updated.Count;
            var removed = args.removed.Count;
            if (added + updated + removed == 0)
                return;

            m_LastGeometryChange = now;
            m_MeshesAdded += added;
            m_MeshesUpdated += updated;
            m_MeshesRemoved += removed;
            m_ChangesInWindow += added + updated + removed;
            for (var i = 0; i < added; i++)
                ApplyPreview(args.added[i].meshFilter);

            if (m_FirstMeshTime < 0f && added + updated > 0)
            {
                m_FirstMeshTime = now;
                Debug.Log("[ARInterior] LiDAR: first scene-reconstruction mesh received.", this);
            }
        }

        void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args)
        {
            if (args.added.Count + args.updated.Count + args.removed.Count > 0)
                m_LastGeometryChange = Time.unscaledTime;
        }

        void ApplyPreview(MeshFilter meshFilter)
        {
            if (meshFilter == null)
                return;
            var meshRenderer = meshFilter.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
                meshRenderer.enabled = m_PreviewVisible;
        }

        int CountTriangles()
        {
            if (m_MeshManager == null)
                return 0;
            long indices = 0;
            foreach (var meshFilter in m_MeshManager.meshes)
            {
                var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
                if (mesh == null)
                    continue;
                for (var s = 0; s < mesh.subMeshCount; s++)
                    indices += mesh.GetIndexCount(s);
            }

            return (int)(indices / 3);
        }

        public override void AppendDiagnostics(StringBuilder builder)
        {
            builder.Append("Scan: ").Append(Phase.ToString()).Append(" · ").Append(m_Capability.ToString())
                .Append(IsMeshing ? " · meshing on" : " · meshing off").Append('\n');
            builder.Append("LiDAR mesh: ").Append(HasMeshSubsystem() ? "subsystem loaded" : "no subsystem")
                .Append(" · depth ").Append(SceneDepthSupport().ToString()).Append('\n');
            builder.Append("Chunks ").Append(MeshCount).Append(" · ").Append((CountTriangles() / 1000f).ToString("0.0"))
                .Append("k tris · +").Append(m_MeshesAdded).Append(" ~").Append(m_MeshesUpdated).Append(" −").Append(m_MeshesRemoved)
                .Append(" · ").Append(m_ChangesPerSecond.ToString("0.0")).Append("/s");
            if (m_LastGeometryChange > 0f)
                builder.Append(" · last ").Append((Time.unscaledTime - m_LastGeometryChange).ToString("0.0")).Append(" s ago");
            builder.Append(m_PreviewVisible ? " · preview on" : string.Empty).Append('\n');
        }
    }
}
