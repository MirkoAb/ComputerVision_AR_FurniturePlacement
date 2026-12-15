using System;
using System.Collections.Generic;
using System.Text;
using ARInterior.Core;
using ARInterior.Furniture;
using ARInterior.Interaction;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARInterior.AR
{
    /// <summary>
    /// AR-mode surfaces: raycasts against detected horizontal planes (falling back to the hidden LiDAR scene mesh)
    /// and keeps each placed item on exactly one
    /// world anchor. Anchors are created when an item is placed and replaced only when a move finishes, so they
    /// never accumulate. Anchors are only ever created while tracking is stable: if the session removes an anchor
    /// or creation fails, the item keeps its last known pose and is re-anchored once tracking is valid again
    /// (bounded retries with back-off), never from a pose recorded during tracking loss.
    /// </summary>
    public sealed class ARPlaneSurfaceProvider : SurfaceProvider
    {
        [SerializeField] ARRaycastManager m_RaycastManager;
        [SerializeField] ARPlaneManager m_PlaneManager;
        [SerializeField] ARAnchorManager m_AnchorManager;
        [Tooltip("Attach placed furniture to AR anchors for stability. Disable to keep items in session space.")]
        [SerializeField] bool m_UseAnchors = true;
        [Tooltip("Attach anchors to the detected plane. Plane anchors follow every plane refinement and are removed " +
                 "together with merged planes, which makes furniture drift or disappear, so world anchors are the default.")]
        [SerializeField] bool m_AttachAnchorsToPlanes;
        [SerializeField, Range(0.05f, 2f)] float m_PendingCheckInterval = 0.25f;

        [Header("LiDAR scene mesh (used where no plane has been detected)")]
        [SerializeField] Camera m_Camera;
        [Tooltip("Layers of the hidden scene-reconstruction mesh colliders.")]
        [SerializeField] LayerMask m_SceneMeshMask;
        [Tooltip("Mesh faces tilted more than this from horizontal are not placeable (degrees).")]
        [SerializeField, Range(5f, 45f)] float m_MaxSceneMeshTilt = 20f;
        [SerializeField, Range(1f, 15f)] float m_MaxSceneMeshDistance = 8f;

        static readonly List<ARRaycastHit> s_Hits = new List<ARRaycastHit>();
        static readonly List<float> s_HitHeights = new List<float>();
        static readonly List<ARRaycastHit> s_HorizontalHits = new List<ARRaycastHit>();
        static readonly List<PlacedFurniture> s_Scratch = new List<PlacedFurniture>();

        readonly Dictionary<PlacedFurniture, ARAnchor> m_Anchors = new Dictionary<PlacedFurniture, ARAnchor>();
        readonly Dictionary<PlacedFurniture, int> m_RequestVersions = new Dictionary<PlacedFurniture, int>();
        readonly Dictionary<PlacedFurniture, AnchorRetryPolicy> m_Pending = new Dictionary<PlacedFurniture, AnchorRetryPolicy>();
        readonly HashSet<PlacedFurniture> m_InFlight = new HashSet<PlacedFurniture>();
        float m_NextPendingCheck;
        int m_GaveUpCount;

        public override bool HasSurfaces => CountHorizontalPlanes(m_PlaneManager) > 0;

        /// <summary>Planes furniture can stand on (plane detection also reports walls for the scan model).</summary>
        public static int CountHorizontalPlanes(ARPlaneManager planeManager)
        {
            if (planeManager == null)
                return 0;
            var count = 0;
            foreach (var plane in planeManager.trackables)
            {
                if (plane.alignment == PlaneAlignment.HorizontalUp)
                    count++;
            }

            return count;
        }
        public int AnchorCount => m_Anchors.Count;
        public int PendingAnchorCount => m_Pending.Count;

        public void Configure(ARRaycastManager raycastManager, ARPlaneManager planeManager, ARAnchorManager anchorManager)
        {
            m_RaycastManager = raycastManager;
            m_PlaneManager = planeManager;
            m_AnchorManager = anchorManager;
        }

        /// <summary>Enables raycasts against the hidden LiDAR mesh colliders as a fallback to plane hits.</summary>
        public void ConfigureSceneMesh(Camera viewCamera, LayerMask sceneMeshMask)
        {
            m_Camera = viewCamera;
            m_SceneMeshMask = sceneMeshMask;
        }

        /// <summary>Anchors may only be created from poses measured while the device tracks normally.</summary>
        public static bool IsTrackingStable =>
            ARSession.state == ARSessionState.SessionTracking && ARSession.notTrackingReason == NotTrackingReason.None;

        void Awake()
        {
            if (m_RaycastManager == null || m_PlaneManager == null)
                Debug.LogError($"{nameof(ARPlaneSurfaceProvider)} on '{name}' needs an ARRaycastManager and an ARPlaneManager.", this);
        }

        void OnEnable()
        {
            if (m_AnchorManager != null)
                m_AnchorManager.trackablesChanged.AddListener(OnAnchorsChanged);
        }

        void OnDisable()
        {
            if (m_AnchorManager != null)
                m_AnchorManager.trackablesChanged.RemoveListener(OnAnchorsChanged);
        }

        void Update()
        {
            if (m_Pending.Count == 0 || Time.unscaledTime < m_NextPendingCheck)
                return;
            m_NextPendingCheck = Time.unscaledTime + m_PendingCheckInterval;
            if (!CanUseAnchors)
                return;

            var stable = IsTrackingStable;
            var now = Time.unscaledTime;
            s_Scratch.Clear();
            foreach (var pair in m_Pending)
            {
                if (pair.Key == null || pair.Key.IsBeingDestroyed)
                    s_Scratch.Add(pair.Key);
                else if (!m_InFlight.Contains(pair.Key) && pair.Value.ShouldAttempt(now, stable))
                    s_Scratch.Add(pair.Key);
            }

            foreach (var item in s_Scratch)
            {
                if (item == null || item.IsBeingDestroyed)
                {
                    m_Pending.Remove(item);
                    continue;
                }

                RequestWorldAnchor(item);
            }

            s_Scratch.Clear();
        }

        // ARCore can remove an anchor on its own. AR Foundation then destroys the anchor GameObject together with its
        // children, so move the furniture out first (keeping its last known pose) and queue it for re-anchoring.
        void OnAnchorsChanged(ARTrackablesChangedEventArgs<ARAnchor> args)
        {
            if (args.removed.Count == 0 || m_Anchors.Count == 0)
                return;

            s_Scratch.Clear();
            foreach (var removed in args.removed)
            {
                foreach (var pair in m_Anchors)
                {
                    var anchor = pair.Value;
                    if (anchor == removed.Value || (anchor != null && anchor.trackableId == removed.Key))
                        s_Scratch.Add(pair.Key);
                }
            }

            foreach (var item in s_Scratch)
            {
                m_Anchors.Remove(item);
                if (item == null || item.IsBeingDestroyed)
                    continue;
                Debug.LogWarning($"[ARInterior] Anchor of '{item.name}' was removed by the AR session; keeping its last " +
                                 "pose and re-anchoring once tracking is stable.", this);
                DetachAnchor(item);
                QueueAnchor(item);
            }

            s_Scratch.Clear();
        }

        public override bool TryRaycast(Vector2 screenPosition, out SurfaceHit hit) =>
            TryRaycastInternal(screenPosition, null, 0f, out hit);

        public override bool TryRaycast(Vector2 screenPosition, float preferredHeight, float tolerance, out SurfaceHit hit) =>
            TryRaycastInternal(screenPosition, preferredHeight, tolerance, out hit);

        // M1 (default): planes, then the LiDAR mesh. M0 (experiment baseline): planes only.
        bool TryRaycastInternal(Vector2 screenPosition, float? preferredHeight, float tolerance, out SurfaceHit hit) =>
            TryRaycastPlanes(screenPosition, preferredHeight, tolerance, out hit) ||
            (PlacementExperiment.LiDARFallbackEnabled && TryRaycastSceneMesh(screenPosition, out hit));

        /// <summary>
        /// LiDAR fallback: the reconstructed room mesh covers areas where ARKit has not (yet) fitted a plane, e.g.
        /// small table tops or the floor right next to furniture. Only upward-facing faces within reach are accepted.
        /// The mesh is hidden; its MeshColliders exist only for these raycasts.
        /// </summary>
        bool TryRaycastSceneMesh(Vector2 screenPosition, out SurfaceHit hit)
        {
            hit = default;
            if (m_Camera == null || m_SceneMeshMask.value == 0)
                return false;
            var ray = m_Camera.ScreenPointToRay(screenPosition);
            if (!Physics.Raycast(ray, out var physicsHit, m_MaxSceneMeshDistance, m_SceneMeshMask, QueryTriggerInteraction.Ignore))
                return false;
            if (!SurfaceMath.IsUpwardFacing(physicsHit.normal, m_MaxSceneMeshTilt))
                return false;
            hit = new SurfaceHit(new Pose(physicsHit.point, SurfaceMath.FloorRotationFacing(ray.direction)),
                physicsHit.collider, physicsHit.distance);
            return true;
        }

        /// <summary>
        /// Support below a point: the ARKit plane under it if there is one (planes are smooth, so small objects or
        /// LiDAR noise on the floor cannot lift furniture); only where no plane exists, and only in M1, the LiDAR mesh,
        /// whose height is the median of five rays in a 3 cm cross so a single spike or hole in the mesh is ignored.
        /// </summary>
        public override bool TryFindSupport(Vector3 position, float maxRise, float maxDrop, out float height)
        {
            height = 0f;
            var origin = position + Vector3.up * maxRise;
            var length = maxRise + maxDrop;

            if (TryFindPlaneBelow(origin, length, out height))
                return true;
            if (!PlacementExperiment.LiDARFallbackEnabled || m_SceneMeshMask.value == 0)
                return false;
            return TryFindMeshBelow(origin, length, out height);
        }

        bool TryFindPlaneBelow(Vector3 origin, float length, out float height)
        {
            height = 0f;
            var found = false;
            if (m_RaycastManager == null || !m_RaycastManager.isActiveAndEnabled || m_RaycastManager.subsystem == null ||
                !m_RaycastManager.Raycast(new Ray(origin, Vector3.down), s_Hits, TrackableType.PlaneWithinPolygon))
                return false;
            foreach (var candidate in s_Hits)
            {
                if (candidate.distance > length)
                    continue;
                if (candidate.trackable is ARPlane plane && plane.alignment != PlaneAlignment.HorizontalUp)
                    continue;
                var y = candidate.pose.position.y;
                if (!found || y > height) // the first plane below the search start (a table top above the floor)
                {
                    height = y;
                    found = true;
                }
            }
            return found;
        }

        static readonly Vector3[] s_MeshProbeOffsets =
        {
            Vector3.zero, new Vector3(0.03f, 0f, 0f), new Vector3(-0.03f, 0f, 0f), new Vector3(0f, 0f, 0.03f),
            new Vector3(0f, 0f, -0.03f)
        };
        static readonly List<float> s_MeshHeights = new List<float>(5);

        bool TryFindMeshBelow(Vector3 origin, float length, out float height)
        {
            height = 0f;
            s_MeshHeights.Clear();
            foreach (var offset in s_MeshProbeOffsets)
            {
                if (Physics.Raycast(new Ray(origin + offset, Vector3.down), out var meshHit, length, m_SceneMeshMask,
                        QueryTriggerInteraction.Ignore) &&
                    SurfaceMath.IsUpwardFacing(meshHit.normal, m_MaxSceneMeshTilt))
                    s_MeshHeights.Add(meshHit.point.y);
            }
            if (s_MeshHeights.Count < 3)
                return false; // too few valid mesh samples here: treat as no surface
            s_MeshHeights.Sort();
            height = s_MeshHeights[s_MeshHeights.Count / 2];
            return true;
        }

        bool TryRaycastPlanes(Vector2 screenPosition, float? preferredHeight, float tolerance, out SurfaceHit hit)
        {
            hit = default;
            if (m_RaycastManager == null || !m_RaycastManager.isActiveAndEnabled || m_RaycastManager.subsystem == null)
                return false;

            if (!m_RaycastManager.Raycast(screenPosition, s_Hits, TrackableType.PlaneWithinPolygon))
                return false;

            // Furniture stands on floors and table tops only. Hits are sorted by distance.
            s_HorizontalHits.Clear();
            s_HitHeights.Clear();
            foreach (var candidate in s_Hits)
            {
                var plane = candidate.trackable as ARPlane;
                if (plane != null && plane.alignment != PlaneAlignment.HorizontalUp)
                    continue;
                s_HorizontalHits.Add(candidate);
                s_HitHeights.Add(candidate.pose.position.y);
            }

            if (s_HorizontalHits.Count == 0)
                return false;

            var index = preferredHeight.HasValue
                ? ManipulationMath.SelectPreferredHeight(s_HitHeights, preferredHeight.Value, tolerance)
                : 0;
            var chosen = s_HorizontalHits[index];
            hit = new SurfaceHit(chosen.pose, chosen.trackable as ARPlane, chosen.distance);
            s_HorizontalHits.Clear();
            return true;
        }

        public override void AttachToSurface(PlacedFurniture item, Component surface)
        {
            if (item == null || item.IsBeingDestroyed)
                return;

            DetachAnchor(item);
            if (!CanUseAnchors)
                return;

            if (m_AttachAnchorsToPlanes && IsTrackingStable && surface is ARPlane plane && plane.trackingState == TrackingState.Tracking)
            {
                var pose = new Pose(item.transform.position, item.transform.rotation);
                var anchor = m_AnchorManager.AttachAnchor(plane, pose);
                if (anchor != null)
                {
                    Adopt(item, anchor);
                    return;
                }
            }

            QueueAnchor(item);
        }

        public override void AttachInPlace(PlacedFurniture item)
        {
            if (item == null || item.IsBeingDestroyed)
                return;
            DetachAnchor(item);
            if (CanUseAnchors)
                QueueAnchor(item);
        }

        public override void Release(PlacedFurniture item)
        {
            DetachAnchor(item);
            m_RequestVersions.Remove(item);
            m_Pending.Remove(item);
            m_InFlight.Remove(item);
        }

        public override void AppendSummary(DiagnosticsSummary summary)
        {
            int horizontal = 0, vertical = 0;
            if (m_PlaneManager != null)
            {
                foreach (var plane in m_PlaneManager.trackables)
                {
                    if (plane.alignment == PlaneAlignment.HorizontalUp)
                        horizontal++;
                    else if (plane.alignment == PlaneAlignment.Vertical)
                        vertical++;
                }
            }

            summary.Add(DiagnosticsSummary.Tracking, "Planes", $"{horizontal} floor/table · {vertical} wall",
                horizontal > 0 ? DiagnosticLevel.Good : DiagnosticLevel.Warning);
            summary.Add(DiagnosticsSummary.Tracking, "Anchors",
                m_Pending.Count > 0 ? $"{m_Anchors.Count} · {m_Pending.Count} pending" : m_Anchors.Count.ToString(),
                m_GaveUpCount > 0 ? DiagnosticLevel.Warning : DiagnosticLevel.Neutral);
        }

        public override void AppendDiagnostics(StringBuilder builder)
        {
            int tracking = 0, limited = 0, none = 0;
            foreach (var anchor in m_Anchors.Values)
            {
                if (anchor == null)
                    none++;
                else if (anchor.trackingState == TrackingState.Tracking)
                    tracking++;
                else if (anchor.trackingState == TrackingState.Limited)
                    limited++;
                else
                    none++;
            }

            builder.Append("Anchors: ").Append(m_Anchors.Count)
                .Append(" (tracking ").Append(tracking).Append(", limited ").Append(limited).Append(", none ").Append(none)
                .Append(") · pending ").Append(m_Pending.Count);
            if (m_GaveUpCount > 0)
                builder.Append(" · failed ").Append(m_GaveUpCount);
            builder.Append('\n');
            builder.Append("Planes: ").Append(m_PlaneManager != null ? m_PlaneManager.trackables.count : 0)
                .Append(m_PlaneManager != null && m_PlaneManager.enabled ? " (detecting)" : " (detection off)").Append('\n');
            AppendPlaneDetails(builder);
        }

        /// <summary>
        /// Height of every plane relative to the camera (floor ≈ −1.2…−1.6 m when standing, table ≈ −0.5…−0.9 m) and the
        /// plane under the screen centre, to tell a floor plane from a table plane when the grid looks "in the air".
        /// </summary>
        void AppendPlaneDetails(StringBuilder builder)
        {
            var camera = Camera.main;
            if (m_PlaneManager == null || camera == null)
                return;
            var cameraY = camera.transform.position.y;
            var shown = 0;
            foreach (var plane in m_PlaneManager.trackables)
            {
                if (shown == 4)
                {
                    builder.Append("  …\n");
                    break;
                }

                shown++;
                builder.Append("  · ").Append(plane.alignment.ToString())
                    .Append(' ').Append(plane.classifications.ToString())
                    .Append(" h ").Append((plane.center.y - cameraY).ToString("+0.00;-0.00")).Append(" m")
                    .Append(" · ").Append(plane.size.x.ToString("0.0")).Append('×').Append(plane.size.y.ToString("0.0")).Append(" m")
                    .Append(plane.trackingState == TrackingState.Tracking ? string.Empty : " · " + plane.trackingState)
                    .Append('\n');
            }

            if (m_RaycastManager != null && m_RaycastManager.subsystem != null &&
                m_RaycastManager.Raycast(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), s_Hits, TrackableType.PlaneWithinPolygon) &&
                s_Hits.Count > 0)
            {
                var hit = s_Hits[0];
                builder.Append("Centre hit: plane h ").Append((hit.pose.position.y - cameraY).ToString("+0.00;-0.00"))
                    .Append(" m · ").Append(hit.distance.ToString("0.00")).Append(" m away\n");
            }
            else if (TryRaycastSceneMesh(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), out var meshHit))
            {
                builder.Append("Centre hit: LiDAR mesh h ").Append((meshHit.Pose.position.y - cameraY).ToString("+0.00;-0.00"))
                    .Append(" m · ").Append(meshHit.Distance.ToString("0.00")).Append(" m away\n");
            }
            else
            {
                builder.Append("Centre hit: no plane or mesh\n");
            }
        }

        bool CanUseAnchors =>
            m_UseAnchors && m_AnchorManager != null && m_AnchorManager.isActiveAndEnabled &&
            m_AnchorManager.subsystem != null;

        void QueueAnchor(PlacedFurniture item)
        {
            if (!m_Pending.ContainsKey(item))
                m_Pending[item] = default;
            // Request right away when possible; otherwise Update retries once tracking is stable.
            if (IsTrackingStable && !m_InFlight.Contains(item))
                RequestWorldAnchor(item);
        }

        void Adopt(PlacedFurniture item, ARAnchor anchor)
        {
            item.transform.SetParent(anchor.transform, true);
            m_Anchors[item] = anchor;
            m_Pending.Remove(item);
        }

        /// <summary>Moves the item back under the placed-objects root (world pose kept) and removes its anchor, if any.</summary>
        void DetachAnchor(PlacedFurniture item)
        {
            // Invalidate any anchor request that is still in flight for this item.
            m_RequestVersions.TryGetValue(item, out var version);
            m_RequestVersions[item] = version + 1;
            m_InFlight.Remove(item);

            if (item != null)
                ParentToRoot(item);

            if (!m_Anchors.TryGetValue(item, out var anchor))
                return;
            m_Anchors.Remove(item);
            RemoveAnchor(anchor);
        }

        void RemoveAnchor(ARAnchor anchor)
        {
            if (anchor == null)
                return;
            if (CanUseAnchors && m_AnchorManager.TryRemoveAnchor(anchor))
                return;
            Destroy(anchor.gameObject);
        }

        async void RequestWorldAnchor(PlacedFurniture item)
        {
            m_RequestVersions.TryGetValue(item, out var version);
            m_InFlight.Add(item);
            var pose = new Pose(item.transform.position, item.transform.rotation);
            try
            {
                var result = await m_AnchorManager.TryAddAnchorAsync(pose);
                var sameRequest = this != null && item != null &&
                                  m_RequestVersions.TryGetValue(item, out var current) && current == version;
                if (sameRequest)
                    m_InFlight.Remove(item);
                var stillWanted = sameRequest && !item.IsBeingDestroyed && !m_Anchors.ContainsKey(item);

                if (!result.status.IsSuccess() || result.value == null)
                {
                    if (stillWanted)
                        OnAnchorRequestFailed(item, result.status.ToString());
                    return;
                }

                if (!stillWanted)
                {
                    RemoveAnchor(result.value);
                    return;
                }

                Adopt(item, result.value);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                if (this != null && item != null)
                {
                    m_InFlight.Remove(item);
                    OnAnchorRequestFailed(item, exception.GetType().Name);
                }
            }
        }

        void OnAnchorRequestFailed(PlacedFurniture item, string reason)
        {
            if (!m_Pending.TryGetValue(item, out var policy))
                return;
            if (policy.RecordFailure(Time.unscaledTime))
            {
                m_Pending.Remove(item);
                m_GaveUpCount++;
                Debug.LogWarning($"[ARInterior] Could not anchor '{item.name}' after {policy.Attempts} attempts ({reason}); " +
                                 "it stays at its pose in session space.", this);
            }
            else
            {
                m_Pending[item] = policy;
            }
        }

        void OnDestroy()
        {
            m_Anchors.Clear();
            m_RequestVersions.Clear();
            m_Pending.Clear();
            m_InFlight.Clear();
        }
    }
}
