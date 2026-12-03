# Changelog

## 1.5.1 — unreleased (Measure-style polish after the first iPhone test)

### Audit (from the iPhone screenshots)
- The arrow button (`Select Tool`) only called `SetMode(Select)`. Tapping furniture selects it in every mode, so the
  button had no useful effect (none at all without a selection) → replaced by a photo shutter. Leaving
  Move/Rotate/Scale now works by tapping the active tool again.
- The grid button and + both opened the catalogue → grid button removed.
- The status capsule had left-aligned text in a fixed-width pill; the guidance banner had a fixed width.
- Diagnostics was one long log drawn straight over the camera.
- Minimum scale was 50 % (60 % for two models), set per model in `FurnitureFactory`.

### Changed
- Top: status capsule, selection pill and guidance banner are centre-anchored and sized to their text
  (`TextPillFitter`), text centred → symmetric on every iPhone inside the safe area.
- Bottom: + (catalogue) centred, Measure-style shutter on the right. Picking a model places it at the centre circle
  when a surface is there (else it stays armed and the next tap places it).
- Add Furniture sheet: dark, compact (56 pt rows, 40 pt thumbnails, small + glyph, thin separators, accent Done),
  slide-up on open; **swipe down on the drag handle** closes it (`SheetDismissGesture`: ≥ 25 % of the sheet height or a
  fast flick; short swipes spring back; the handle is outside the list's ScrollRect).
- Diagnostics: opaque panel with Done, grouped overview (AR Tracking · LiDAR · Mesh · Occlusion · Scene, coloured
  statuses, `DiagnosticsSummary`), toggles Mesh / Smoothing / Margin / Source, full technical log behind **Details**.
- Minimum furniture scale 30 % for all models (`FurnitureScaleLimits.Min`); maximums unchanged; validator enforces it.

### Added
- `ARPhotoCapture` + `Plugins/iOS/ARInteriorPhotos.mm` + `IOSPhotoLibraryPostprocessor`: the shutter saves the final AR
  frame (camera image + furniture, HUD/circle/outline/gizmo hidden for that frame) to Photos (add-only permission,
  `NSPhotoLibraryAddUsageDescription`, Photos.framework). Editor/other platforms: `persistentDataPath/Photos`.
- Tests: `HudFeatureTests` (5, PlayMode), `DiagnosticsSummaryTests` (2), 30 % scale asset test; updated demo tests.

## 1.5.0 — 2026-12-04 (continuous scanning, Measure-style HUD)

### Changed — scanning is continuous
- No Start / Finish / Resume. `ScanStateMachine` now only names the situation: Initializing → Scanning, with
  TrackingLost and Paused (app in background) as temporary states; UI actions are not inputs.
- `LiDARSceneScanner` enables the `ARMeshManager` automatically as soon as the AR session provides a meshing subsystem
  and keeps it running for the whole session (menus, sheets, selection, tool changes never touch it). Tracking loss and
  app pauses keep all chunks; ARKit pauses/relocalizes the session itself. Meshing stops only if the device delivers no
  mesh (non-LiDAR fallback) or the component is destroyed. A LiDAR device (scene depth supported) never times out.
- `SceneScanProvider` lost its command methods (Begin/Finish/Resume).

### Changed — Measure-style HUD
- Removed: start screen, Finish/Resume button, large glass capsules.
- Top: compact 36 pt row — scene switch (AR: only when AR is unsupported), status capsule ("AR Interior" +
  "LiDAR · Scanning" / "Scanning" / "Tracking Lost" / "Paused"), info button.
- Centre: `PlacementReticle` is now the permanent centre circle — thin ring, constant on-screen size, lies flat on the
  surface under the centre (plane or LiDAR mesh), floats dimmed while searching, accent colour over furniture, drawn
  over the camera image (ZTest Always). Hidden only when AR is unavailable.
- Bottom: catalogue (44 pt) · **+** (64 pt; places the armed item at the circle, otherwise opens the catalogue) ·
  select (44 pt). Contextual edit bar (Move · Rotate · Scale · Delete) and tool options appear only with a selection;
  the object-name pill too.
- Neutral dark translucent fills (no blur), white glyphs, accent #FFB000. New catalogue icon.
- Tests: `ScanStateMachineTests` rewritten (9), `ScanningTests` (4), UI-priority test taps the Select button.
  Screenshot `00_demo_empty_centre_circle.png` added to the opt-in screenshot test.

## 1.4.0 — 2026-12-03 (LiDAR scene reconstruction, scanning without a visible grid)

### Audit findings (before this version)
- LiDAR was used **only for depth occlusion** (`AROcclusionManager`). There was no `ARMeshManager`, so ARKit
  Scene Reconstruction never ran and no room geometry was collected.
- Plane detection was horizontal-only and planes were drawn with `ARPlaneMeshVisualizer` (grid + boundary line).
- The app had no explicit scan lifecycle (start / finish) and no device-capability check for LiDAR.

### Added
- `LiDARSceneScanner` (+ `SceneScanProvider` abstraction, pure `ScanStateMachine`): Idle → Initializing → Scanning →
  Processing → Completed, with Tracking Lost as an overlay that keeps all data. LiDAR is decided at runtime (meshing
  subsystem loaded + scene-depth support or real mesh data), never assumed; otherwise plane detection only.
- `ARMeshManager` ("Scene Reconstruction (LiDAR)") under the XR Origin. Mesh chunks have a MeshCollider on the new
  `ScanMesh` layer (layer 11) and a **disabled** MeshRenderer. Meshing starts with the scan, stops when the scan
  completes (meshes and colliders are kept), resumes on "Resume".
- Placement raycasts fall back to the hidden LiDAR mesh (upward faces ≤ 20°, ≤ 8 m) where no plane exists yet.
- Start screen (AR scene): live camera, bottom card with device capability (LiDAR / camera-only), "Start Scanning"
  and "Try the Demo Room". Scan button top-left (Finish / Resume), scan phase shown in the status capsule title.
- `PlacementReticle`: small ring under the screen centre, only while an item is armed — the only scan visual left.
- Diagnostics: scan phase, capability, meshing state, chunks/triangles, update rate, centre hit on the LiDAR mesh,
  and a "Mesh: hidden/shown" developer preview toggle.
- New app icon (`Assets/ARInterior/Art/AppIcon/AppIcon.png`, 1024 px, opaque) assigned to all iOS icon slots.
- Tests: `ScanStateMachineTests` (EditMode, 11), `ScanningTests` (PlayMode, 3).

### Changed
- Plane detection: horizontal + vertical. Only horizontal-up planes count as "surfaces" for readiness/placement.
- AR plane prefab is `ARPlane` only (no renderer, no line): planes are tracked but never drawn.
- The plane grid material now only serves the LiDAR mesh preview; the plane boundary material is no longer built.
- iOS player settings pinned: IL2CPP, ARM64, Metal; home indicator auto-hides. Version 1.4.0 (build 5).
- Screen stays awake while a scan is running.

## 1.3.0 — unreleased (iPhone becomes the primary platform)

### Changed — iOS-style HUD (Apple Human Interface Guidelines)
- The HUD was redesigned to follow Apple's HIG instead of the previous dark Android-style panels: light glass-style
  capsules over the camera, system blue tint, a status capsule with the "AR Interior Design" title, an object-name
  pill (like AR Quick Look), an edit-menu style tool bar (Move · Rotate · Scale), Select and Delete capsules and a
  large white **+** button (like the Measure app).
- The furniture catalogue moved from the always-visible bottom bar into an **"Add Furniture" sheet** (grabber,
  "Done", inset-grouped list with thumbnail, name, dimensions and a blue add glyph). Tapping a model arms it and
  closes the sheet. New HUD references: `m_CatalogSheet`, `m_OpenCatalogButton`, `m_CloseCatalogButton`.
- Tool options are iOS segmented controls (grey track, white selected segment).
- New generated sprites: `UI_Capsule.png` (9-slice pill) and `Icon_Plus.png`. Guidance now says
  "Tap + to open the furniture catalogue". Re-run *AR Interior → 2. Run Full Setup* to rebuild both scenes.

### Added
- **iOS / ARKit** (primary platform; Android/ARCore kept): Apple ARKit XR Plugin **6.6.2** (matches AR Foundation 6.6.2;
  needs **Xcode 26+**), ARKit loader for iOS in XR Plug-in Management, iOS player settings (same bundle id, iOS 16.0+,
  camera usage text, automatic signing). `IOSBuilder` (menu *AR Interior → 5. Build iOS Xcode project*) and
  `Builds/ci/run_pipeline_ios.command` build `Builds/iOS/Xcode/Unity-iPhone.xcodeproj`; Xcode signs and installs.
- **LiDAR + People Occlusion**: environment depth stays on Best (LiDAR scene depth on Pro iPhones); ARKit person
  segmentation stencil + depth requested on Best. Diagnostics panel: People stencil/depth state, current source and
  a **"Source: Depth / People"** button (AR Foundation's background applies one source at a time).
- Validator: ARKit loader for iOS, camera usage text, matching bundle id. Tests: iOS configuration, People requests,
  source button wiring.

### Fixed
- **iPhone showed "AR not supported", no camera permission prompt** (first device run, 2026-12-03). The ARKit package
  adds the iOS define `UNITY_XR_ARKIT_LOADER_ENABLED` only in the interactive Editor (its `LoaderEnabledCheck` returns
  early in batch mode); without it the ARKit build processor never ran and `libUnityARKit.a` was left out of the Xcode
  project, so no ARKit subsystems existed on the device. `PlatformSetup` now sets the define; the validator requires it;
  `IOSBuilder` fails if the native ARKit library is missing from the Xcode project.

- **iPhone: plane grid shown in stripes / floor looked "vertical"** (device run 2, 2026-12-03). With LiDAR depth and
  the stock ARKit background (no margin) the measured floor z-fought with the plane grid and the base of furniture.
  New `ARInterior/ARKitBackgroundOcclusionMargin` (copy of ARKit's background shader): LiDAR depth + 5 cm + 8 % margin,
  and in the Depth source the ARKit **people mask is combined** with LiDAR (hands use person depth without margin,
  sharp edges). Assigned at runtime on iOS by `ARSessionStatusProvider`; "Margin" toggle now works on iPhone too.

- **iPhone: planes "in the air", furniture in the wrong place** (device run 3). `XROrigin` kept its default Camera Y
  Offset of 1.1176 m, which it applies when the platform reports the Device/Unbounded tracking origin — ARKit does,
  ARCore did not. The virtual camera was 1.12 m above the real one. `SceneBuilder` now sets the offset to 0
  (handheld AR); validator + PlayMode test enforce it; diagnostics show "Camera offset".

- **iOS-style HUD looked "oval"/blobby, labels cut ("Selec", "Delet")**: the 9-slice multipliers assumed 256 sprite
  PPU, but the UI sprites are imported at 100 PPU, so corner borders were 2.56× too large, overlapped and Unity
  squashed them. Capsules now get border = height/2, rounded panels radius-exact; Select/Delete capsules are wider
  with an auto-sizing 15 pt label.

- **iPhone: plane grid drawn vertically, content sliding when the phone turns** (device diagnostics 2026-12-03:
  camera roll −91…−94° with the phone upright; ARKit planes themselves correct: HorizontalUp, floor −0.9 m,
  table −0.45 m). The ARKit device rotation arrived in the sensor's landscape orientation. New
  `ARPoseOrientationCorrector` on the AR camera drives the rotation from the TrackedPoseDriver's action and applies
  a 0/90/180/270° roll correction measured against the gravity sensor while the phone is upright (0° on ARCore);
  the TrackedPoseDriver keeps the position. Diagnostics "Pose fix", validator check, `OrientationMathTests`.

### Changed
- Version 1.3.0, Android version code / iOS build number 4.
- "Margin" button reports that the margin is Android-only (the margin shader is a copy of ARCore's background).

## 1.2.0 — 2026-11-25 (stability, occlusion diagnostics, spatial tracking)

### Fixed
- **Furniture flew away while dragging.** A surface drag fell back to intersecting a horizontal plane at the item's
  height with no distance limit; near the horizon that point lies tens of metres away, and raycasts could also hit far
  planes. Drag points are now limited to `m_MaxDragDistance` (10 m) from the camera (`ManipulationMath.TryIntersectHorizontalPlane`
  with a limit, `IsWithinReach`).
- **Floor furniture jumped onto table tops (and back) while dragging** when the finger crossed a table: the nearest
  plane hit was always used. Drags now prefer the surface at the item's current height (±0.12 m) when several lie under
  the finger (`SurfaceProvider.TryRaycast(…, preferredHeight, tolerance, …)`, `ManipulationMath.SelectPreferredHeight`).
  Taps still place on any detected horizontal surface.
- **Jump on gesture cancel / tracking loss.** Cancelling a gesture (e.g. tracking became limited mid-drag) restored the
  *world* pose captured at gesture start, while the item's anchor may have been corrected by ARCore in between.
  `TransformController` now restores the start pose relative to the parent (anchor) when the parent is unchanged.
- **Anchors recreated from stale poses.** After the session removed an anchor (or anchor creation failed) the item was
  re-anchored immediately, even while tracking was lost, and a failed request left it in session space forever.
  `ARPlaneSurfaceProvider` now keeps the last known pose, queues the item and creates the anchor only while
  `SessionTracking` with no not-tracking reason, with back-off and at most 5 attempts (`AnchorRetryPolicy`).

### Added
- Runtime-verified occlusion state (`OcclusionEvaluator`): **Occlusion Active** only when depth frames keep arriving,
  their shader keyword is applied to the camera-background material, the background renders, and a sparse 7×7 sample
  of the depth image (1 Hz, read directly from the CPU plane, no conversion) contains valid distances. Otherwise
  **Depth Available**, **Depth initializing** or **Depth Unavailable** (unsupported / off / frames stopped).
  Status pill: `N surfaces · Occlusion Active`; headline `Tracking Limited` on tracking loss.
- Diagnostics panel (“i” button in the status pill): AR session state, camera tracking state and reason, planes,
  anchors (tracking/limited/none, pending, failed), environment-depth support and mode, depth texture size/format,
  frame count and age, valid-depth percentage and median distance, depth↔camera timestamp delta, background
  rendering mode and keyword state, occlusion state, placed items, FPS (smoothed frame time).
- Low-volume logcat lines (`adb logcat -s Unity`, prefix `[ARInterior]`): session-state and occlusion-state changes,
  one depth-image summary, anchor removal / give-up warnings.
- Tests: `OcclusionAndTrackingStateTests`, `SpatialStabilityTests` (EditMode); horizon drag, multi-item stability,
  diagnostics toggle (Demo PlayMode); occlusion configuration + “never Active without depth” (MainARScene PlayMode).
- `Documentation/DEVICE_TEST_CHECKLIST.md` (Galaxy S25 Ultra, tests A–H).

- **Five new furniture models** (catalogue now 10): Armchair (0.80 × 0.85 × 0.82 m), Coffee Table
  (1.10 × 0.42 × 0.60 m), Double Bed (1.65 × 1.00 × 2.10 m), Wardrobe (1.00 × 2.00 × 0.60 m), Potted Plant
  (0.50 × 1.20 × 0.50 m). Procedural, multi-part (5–7 components each), floor pivot, own mesh file, thumbnail,
  prefab and catalogue entry, generated by the setup wizard. Nine new materials (grey fabrics, bedding, light oak,
  terracotta, soil, two leaf greens).
- **Occlusion margin** (fixes "holes" and the ragged edge where furniture touches the floor): the AR camera background
  now uses `ARInterior/ARCoreBackgroundOcclusionMargin`, a copy of ARCore's background shader that pushes real-world
  depth back by 5 cm + 8 % of the distance before the depth test. A real surface must be clearly in front of furniture
  to hide it; hands and objects well in front still occlude. Global switch `_ARInteriorDepthMarginScale` (on by
  default), "Margin: on/off" button in diagnostics, validator check. ARCore only; other platforms keep their own
  background material.
- Diagnostics: depth at the screen centre and nearest sampled depth (point the centre at a hand to see whether
  ARCore's depth map contains it); "Smoothing: on/off" button to A/B test temporal smoothing at runtime.
  Depth sampled every 0.5 s.

### Changed
- Version 1.2.0, Android bundle version code 3. Previous APK backed up to `Builds/Archive/v1.1.0/`.
- `ARSessionStatusProvider.Configure` also takes the `ARCameraBackground` (wired by `SceneBuilder`).
- `DepthState` moved to `ARInterior.Core` with new values `Available` and `Stale`.

### Not changed (investigated)
- Rendering path for occlusion: `ARBackgroundRendererFeature` (Before Opaques, ARCore `ZTest Always`/`ZWrite On`,
  depth written via `gl_FragDepth`), GLES3 only, MSAA 4×, depth priming off, all furniture/PlaneGrid/outline shaders
  `ZTest LEqual`, depth-keyword variants not stripped (build log: 4/4 variants). This matches AR Foundation's
  reference setup; no code defect was found, so it was not modified. See TEST_REPORT for the open question.

## 1.1.0 — 2026-11-23

### Added
- Real-world (hand) occlusion via ARCore environment depth: `AROcclusionManager` on the AR camera
  (Best, temporal smoothing, prefer environment occlusion), configured by `SceneBuilder`. Applies to every
  depth-tested object; no per-model setup.
- `ProjectValidator`: MainARScene must have one enabled `AROcclusionManager` next to `ARCameraBackground`;
  furniture materials must be opaque/alpha-tested so they can be occluded.
- Depth state in the AR status pill (`N surfaces · Depth on / Depth… / No depth / Depth off`), computed by
  `ARSessionStatusProvider` from the `AROcclusionManager` and logged to logcat on every change (`[ARInterior] Environment depth`).
- Version 1.1.0 (bundle version code 2), so the new APK can be told apart from 1.0.0.

### Fixed
- Placed furniture disappeared or drifted: it was parented to a plane-attached anchor, which follows every
  plane refinement and is removed (with its children) when ARCore merges planes. `ARPlaneSurfaceProvider`
  now uses world anchors by default (`m_AttachAnchorsToPlanes` keeps the old behaviour as an option) and,
  when the session removes an anchor, moves the item out first and re-anchors it in place.

## 1.0.0 — 2026-10-23

### Added
- Unity 6000.6.5f1 project with AR Foundation 6.6.2, Google ARCore XR Plugin 6.6.2, XR Plug-in Management 4.7.0,
  URP 17.6.0, Input System 1.20.1, uGUI/TextMeshPro 2.6.0 and Unity Test Framework 1.8.0 (minimal manifest).
- Runtime systems: touch router + gesture recogniser, interaction controller, transform owner lock,
  selection manager, URP selection outline (#FFB000), X/Y/Z move gizmo, placement controller with duplicate
  guards, AR plane surface provider with one anchor per item, AR session status/guidance, demo-mode surface,
  status and orbit camera, mobile HUD.
- Five procedural furniture models (Modern Chair, Dining Table, Sofa, Floor Lamp, Bookshelf) with separate
  mesh files, generated PNG textures, URP materials, prefabs, catalogue entries and CPU-rendered thumbnails.
- URP shaders: SelectionOutline, SelectionStencilMask, UnlitColor (gizmo, plane boundary), PlaneGrid.
- Idempotent Editor setup wizard (textures, materials, models, prefabs, catalogue, URP + AR background
  feature, XR/ARCore, Android player settings, MainARScene, DemoScene, build scenes), project validator and
  APK builder with batch-mode entry points.
- 68 EditMode and 21 PlayMode tests, opt-in screenshot capture, documentation set.

### Fixed during development
- AR availability check when no XR subsystem exists (previously stuck in “Checking AR support…”).
- Catalogue reference lost after `EditorSceneManager.NewScene` during scene generation.
- Pinch emitted an update in its start frame.
- Inverted triangle winding in the box/rounded-box generator and icon triangle fill.
- Obsolete Unity 6.6 API usage; read-only URP property assignment.
- Android build intermediates excluded from version control.
