# Architecture

## Overview

```
                ┌───────────────────────────── UI (uGUI) ─────────────────────────────┐
 touch / mouse  │ ARInteriorHUD ── HudButton ×N, CatalogItemView ×5, SafeAreaFitter    │
 ──────────────►│   (buttons call InteractionController / PlacementController)         │
       │        └──────────────────────────────────────────────────────────────────────┘
       │ EventSystem + InputSystemUIInputModule handles UI pointers
       ▼
 TouchInputRouter ── DevicePointerSource (EnhancedTouch, mouse fallback)
       │  UI raycast at touch-down → UI pointers are ignored for their whole lifetime
       ▼
 GestureRecognizer (tap / drag / two-finger, one gesture at a time)
       ▼
 InteractionController (ISceneGestureHandler) ── mode, axis, snap, messages
   ├─ PlacementController ── FurnitureCatalog → Instantiate prefab → SurfaceProvider.AttachToSurface
   ├─ SelectionManager ───── SelectionOutline (materials appended to renderers)
   ├─ TransformController ── the ONLY writer of furniture transforms (owner lock)
   ├─ AxisGizmo/AxisHandle ─ reports which axis was grabbed (never moves objects)
   ├─ SurfaceProvider ────── ARPlaneSurfaceProvider (AR)  |  PhysicsSurfaceProvider (Demo)
   └─ ExperienceStatusProvider ARSessionStatusProvider (AR) |  DemoStatusProvider (Demo)
```

Both scenes contain the same `AR Interior App` object; only the surface provider and status provider differ.
This keeps the Editor demo mode on exactly the same interaction code as the AR mode.

## Assemblies

| Assembly | Contents | References |
|---|---|---|
| `ARInterior.Runtime` | all runtime code | Input System, AR Foundation, AR Subsystems, XR Core Utils, TextMeshPro, uGUI |
| `ARInterior.Editor` | generators, setup wizard, validator, APK builder (Editor only) | Runtime, ARCore (+Editor), XR Management (+Editor), URP, … |
| `ARInterior.Tests.EditMode` | unit + asset/scene validation tests | Runtime, Editor, NUnit |
| `ARInterior.Tests.PlayMode` | end-to-end scene tests | Runtime, NUnit |

## Component responsibilities

### Core (`Scripts/Runtime/Core`)
* **InteractionTypes** — `InteractionMode` (Select/Move/Rotate/Scale), `TransformAxis`, `MoveConstraint`, `ManipulationKind`.
* **ManipulationMath** — pure maths: 15° snapping, scale clamping, drag→angle/scale conversion, ray–axis
  closest point, ray–floor intersection, camera-facing yaw. Unit tested.
* **ExperienceStatus / ExperienceStatusProvider** — immutable status snapshot (state, headline, guidance,
  surface count) and the base class that publishes changes. `AllowsInteraction` is true only for Ready/Demo.
* **GuidanceComposer** — decides the banner text: tracking problems > transient message > placement hint >
  workflow hint per mode.

### AR (`Scripts/Runtime/AR`)
* **ARSessionStatusProvider** — subscribes to `ARSession.stateChanged` and plane changes, polls the
  not-tracking reason every 0.25 s, and explicitly starts `ARSession.CheckAvailability()` so that a missing
  XR subsystem resolves to *Unsupported* instead of staying in *None*. `Describe()` is a pure mapping.
* **ARPlaneSurfaceProvider** — `ARRaycastManager.Raycast(…, PlaneWithinPolygon)` filtered to
  `HorizontalUp` planes; anchors: `ARAnchorManager.AttachAnchor(plane, pose)` after placement or a surface
  move, `TryAddAnchorAsync(pose)` after an axis move. Exactly one anchor per item; the previous anchor is
  removed (`TryRemoveAnchor`) before a new one is created, and in-flight async requests are versioned so a
  late result for a moved/deleted item is discarded.

* **AROcclusionManager** (AR Foundation, on the AR camera) — environment depth `Best` + temporal smoothing,
  `PreferEnvironmentOcclusion`. See *Real-world occlusion* below. No project script; configured by `SceneBuilder`.

### Demo (`Scripts/Runtime/Demo`)
* **PhysicsSurfaceProvider** — `Physics.Raycast` against the *DemoSurface* layer (floor and rug), accepts only
  upward-facing hits.
* **DemoStatusProvider** — constant *Demo* status.
* **DemoCameraController** — right-mouse orbit and scroll zoom (left button is reserved for the tools).

### Furniture (`Scripts/Runtime/Furniture`)
* **FurnitureDefinition** (ScriptableObject) — id, name, description, prefab, thumbnail, dimensions; `IsValid`.
* **FurnitureCatalog** (ScriptableObject) — ordered list; `Validate()` reports empty entries, duplicates, missing prefabs.
* **PlacedFurniture** — prefab root: id, dimensions, selection `BoxCollider`, cached renderers, min/max scale,
  `Destroyed` event, `DestroySelf()` guard used by async code.

### Interaction (`Scripts/Runtime/Interaction`)
* **PointerInput** — `PointerSample`, `IPointerSource`, `DevicePointerSource` (EnhancedTouch; the mouse acts
  as one pointer when no finger is down).
* **TouchInputRouter** — per frame: collect samples, feed the recogniser; `IsOverUI` performs an
  `EventSystem.RaycastAll`. Tests can inject a scripted `IPointerSource`.
* **GestureRecognizer** — state machine Idle → Pending → Dragging / TwoFinger → WaitingForRelease.
  Tap = released within 0.45 s and ≤ ~0.06 inch travel. A second finger ends a drag and starts a pinch;
  after any multi-finger gesture all fingers must lift. Missing pointers are treated as cancelled.
* **InteractionController** — interprets gestures by mode: tap = place (if armed) or select/deselect; drag =
  move/rotate/scale through the TransformController; two fingers = pinch scale + twist yaw. Cancels or commits
  gestures on mode/axis change, deletion, selection change and tracking loss.
* **TransformController** — the single owner lock (`TryBegin/End/Cancel/ForceCancel`). Rejects a second owner,
  non-owner calls and wrong-kind calls, ignores NaN/∞, restores the start pose on cancel.
* **SelectionManager** — current selection, outline on/off, auto-deselect when the item is destroyed.
* **PlacementController** — arm/disarm (toggle), placement on surface hit facing the camera, duplicate guards
  (same frame, 0.3 s cooldown, disarm after place), 25-item limit, removal with anchor release.
* **SurfaceProvider** — abstract surface/anchoring contract shared by AR and demo.

### Rendering (`Scripts/Runtime/Rendering`, `Shaders/`)
* **SelectionOutline** — appends two runtime material instances to each renderer of the selected item and
  restores the original arrays on deselect (no per-frame work).
* **AxisGizmo / AxisHandle** — three arrow handles (trigger capsules on the *Gizmo* layer) that follow the
  selection in Move mode at a constant on-screen size; `TryPickHandle` returns the grabbed axis.

### UI (`Scripts/Runtime/UI`)
* **ARInteriorHUD** — binds every button at runtime and records it in `BoundButtons`; refreshes status pill,
  selection label, tool highlighting, tool options, catalogue armed state and guidance from events.
* **HudButton / CatalogItemView** — visual state of buttons and catalogue cards. **SafeAreaFitter** — notch-safe layout.

### Editor tooling (`Scripts/Editor`)
* **Modeling/** `MeshBuilder`, `FurnitureFactory` (the 5 models), `ProceduralTextures`, `IconPainter`, `ThumbnailRasterizer`.
* **Setup/** `ProjectSetupWizard` (orchestration, batch entry points), `MaterialLibrary`, `FurnitureAssetBuilder`,
  `RenderPipelineSetup`, `PlatformSetup`, `UIBuilder`, `SceneBuilder`, `ProjectValidator`, `AndroidBuilder`,
  `AssetUtility`, `SerializedFields`, `SetupPaths`.

## Data flow examples

**Placement:** catalogue card → `PlacementController.Arm(def)` → banner “Tap a highlighted surface…” → tap →
`GestureRecognizer` (tap) → `InteractionController.OnTap` → `PlacementController.TryPlace` → `SurfaceProvider.TryRaycast`
→ `Instantiate(prefab, hit, yaw facing camera)` → `AttachToSurface` (AR anchor) → `SelectionManager.Select` → outline.

**Move drag:** touch-down (not on UI) → drag threshold → `OnDragBegin` (gizmo handle? → axis; else touched
furniture becomes selection) → `TransformController.TryBegin(owner = InteractionController)` → per-frame
`OnDragUpdate` → surface raycast + grab offset (or ray–axis closest point) → `SetPosition` → finger up →
`End` → re-anchor once.

## Touch handling rules

1. A pointer whose touch-down hits any raycast-target UI graphic is ignored by the scene until it lifts.
2. Only one scene gesture exists at a time; the transform lock additionally guarantees that no other handler
   can change the same Transform while a gesture runs.
3. Tap vs drag is decided by travel (DPI-based) and duration; duplicate `Began` events are merged.
4. Mode changes commit the current gesture; deletion, selection changes and tracking loss cancel it.
5. Application pause and component disable reset the recogniser (active drag is cancelled).

## Placement and anchors

* Planes: horizontal only (`PlaneDetectionMode.Horizontal`, hits filtered to `HorizontalUp`).
* Items face the camera on placement (yaw only) and sit with their floor pivot on the hit point.
* One anchor per item. Anchors are replaced only when a move ends — never per frame.
* While tracking is lost, nothing can be placed or manipulated; anchored items keep their pose.
* World anchors only (v1.1+). `ARPlaneSurfaceProvider` creates anchors only while the session is `SessionTracking`
  with no not-tracking reason. An item whose anchor the session removed, or whose request failed, keeps its last
  pose under *Placed Furniture* and is queued; `AnchorRetryPolicy` retries with back-off (0.5, 1, 2, 4 s, max 5).
* Writers of a furniture transform: `TransformController` (pose/scale during gestures, owner lock) and
  `ARPlaneSurfaceProvider` (parent only, world pose kept). Nothing updates furniture from camera movement.
* Cancelled gestures restore the start pose relative to the parent anchor (anchor corrections are kept).
* Surface drags: points farther than 10 m from the camera are rejected; when several surfaces lie under the finger,
  the one at the item's current height (±0.12 m) is used.

## Selection outline (URP, runtime)

Two passes appended as extra materials (each furniture renderer has exactly one sub-mesh, enforced by the validator):

1. `ARInterior/SelectionStencilMask` — queue Geometry+50, `ColorMask 0`, `ZTest Always`, writes stencil bit 7
   over the object’s whole silhouette.
2. `ARInterior/SelectionOutline` — queue Transparent+50, inverted hull (`Cull Front`) extruded in clip space by
   a constant pixel width (5 px), using smoothed normals baked into UV3 (falls back to vertex normals), drawn
   only where the stencil bit is **not** set and with `ZTest LEqual`, colour **#FFB000**.

Result: a clean outer silhouette line of constant width, without interior part lines, occluded correctly
by other objects. It is pure URP HLSL (no Editor-only API) and is included in the Android build because the
materials are referenced by the scenes. Verified in rendered screenshots (Editor, Metal) and by tests.

## Real-world occlusion (hands, people, real objects)

* ARCore has no hand/human segmentation in AR Foundation (that is ARKit-only), so occlusion uses the
  **ARCore Depth API** (environment depth).
* `AROcclusionManager` sits on the same camera as `ARCameraBackground`. When depth is available, ARCore's
  background shader (`ARCORE_ENVIRONMENT_DEPTH_ENABLED`) writes the real-world depth of every camera pixel into
  the depth buffer before opaques. Any virtual geometry that is farther than the real surface fails the depth test,
  so a hand in front of furniture hides exactly the covered part.
* **Universal by design:** occlusion is a camera/depth-buffer property, not a per-object one. Every renderer with a
  depth-testing material (all URP opaque/alpha-clip materials) is occluded automatically — no component, layer or
  registration per model. `ProjectValidator` requires furniture materials to be in the opaque/alpha-test queues
  (≤ 2500) so new models cannot silently opt out.
* The selection outline (`ZTest LEqual`) is occluded together with its object; the move gizmo (`ZTest Always`)
  intentionally stays visible as a tool overlay.
* Devices without Depth API support (`ARCoreSettings.depth = Optional`): the manager's requests are ignored and
  rendering is unchanged.
* **Runtime verification (v1.2.0).** `ARSessionStatusProvider` gathers evidence — occlusion frames with a depth texture
  (count, age), their shader keywords, whether the camera-background material has those keywords enabled, the
  background rendering mode, and a 1 Hz sparse sample (7×7 pixels) of the CPU depth image for valid distances — and
  `OcclusionEvaluator` (pure, unit tested) maps it to Active / Available / Starting / Stale / Unsupported / Off.
  The pill and the diagnostics panel show the result; state changes are logged once.

## Transform tools

| Tool | Gesture | Implementation |
|---|---|---|
| Move · Floor | 1-finger drag | Surface raycast under the finger + grab offset; falls back to a horizontal plane at the item’s base so drags never stall at plane edges |
| Move · X/Y/Z | 1-finger drag with chip selected, or drag a gizmo arrow | Closest point between the touch ray and the item’s local axis; screen-projection fallback when the axis is parallel to the view; travel clamped to ±3 m |
| Rotate | 1-finger drag (horizontal for Y/Z, vertical for X) | 360° per screen width around the selected local axis; optional 15° snapping of the accumulated angle |
| Scale | vertical drag / pinch | uniform, ×2 per half screen height; clamped to `[MinScale, MaxScale]` of the item; Reset size → 100 % |
| Rotate (2 fingers) | twist | yaw around local Y |

## Setup wizard (idempotency)

`ProjectSetupWizard.RunFullSetup` writes PNGs only when bytes change, updates materials/meshes/ScriptableObjects
in place (sub-mesh assets are matched by name so prefab references survive), overwrites prefabs at the same
path (GUIDs stay stable) and rebuilds both scenes from an empty scene. The URP renderer feature is added only
if missing (validator requires exactly one). Re-running the wizard produced no duplicates (verified).

## Room scan and LiDAR (continuous since 1.5.0)

Geometry generation and visualisation are separate:

| Data | Produced by | Kept as | Visible |
|---|---|---|---|
| Planes (horizontal + vertical) | `ARPlaneManager` | `ARPlane` trackables (pose, boundary, alignment, classification) | never (prefab has no renderer) |
| LiDAR room mesh | `ARMeshManager` (ARKit Scene Reconstruction) | MeshFilter + MeshCollider per chunk, layer `ScanMesh` | only via the diagnostics preview |
| Centre circle | `PlacementReticle` | — | always while AR runs (thin ring) |

Separation of concerns:
- **AR session lifecycle** — `ARSession` (AR Foundation) and `ARSessionStatusProvider` (status, depth, guidance).
- **Continuous geometry collection** — `LiDARSceneScanner`: capability check, `ARMeshManager` on/off by device
  capability only, mesh statistics, keep-awake. `ScanStateMachine` (pure): Initializing → Scanning, TrackingLost and
  Paused are temporary; inputs are tracking + app pause only.
- **UI** — `ARInteriorHUD` reads `SceneScanProvider.Phase/Capability` and never commands the scan.
- **Object interaction** — `InteractionController`, `PlacementController`, `TransformController` (unchanged).

Capability check: Unsupported session → Unsupported; no `XRMeshSubsystem` in the active loader → PlanesOnly; scene depth
supported (LiDAR on ARKit) or any mesh received → LiDAR; depth unsupported → PlanesOnly; unknown and no mesh within
6 s of tracking → PlanesOnly. Raycasts: AR planes first, then the hidden LiDAR mesh (upward faces ≤ 20°, ≤ 8 m).
Readiness counts horizontal-up planes only.

HUD layout (Measure as UX reference): top row 36 pt (switch only when relevant · status capsule · info), centre
circle in 3D, bottom bar 44/64/44 pt (catalogue · + · select), contextual edit bar and options above it.

## HUD features (1.5.1)

- `TextPillFitter` — sizes centre-anchored pills to their text (status, selection, guidance).
- `SheetDismissGesture` — on the catalogue's drag handle: follows the finger downwards, closes past 25 % of the sheet
  height or on a fast flick, springs back otherwise; `Dismissed` → `ARInteriorHUD.CloseCatalog`. Opening slides up.
- `ARPhotoCapture` (namespace `ARInterior.Capture`) — shutter: deselect (outline/gizmo off), suppress the centre circle,
  disable the HUD canvas, wait one frame, `ScreenCapture.CaptureScreenshotAsTexture()` at end of frame, restore, JPEG
  → iOS plugin `ARInterior_SavePhotoToLibrary` (PHPhotoLibrary, add-only) → `UnitySendMessage` result → HUD message.
- `DiagnosticsSummary` (Core) — providers implement `AppendSummary` (status: session, tracking, occlusion; scanner:
  LiDAR, reconstruction, geometry, mesh; surfaces: planes, anchors); `AppendDiagnostics` text stays as the details log.
- Furniture scale range: `FurnitureScaleLimits.Min` = 0.3 for every model; `TransformController` clamps to it.
