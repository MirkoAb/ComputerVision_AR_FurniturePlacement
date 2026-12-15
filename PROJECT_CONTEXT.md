# PROJECT_CONTEXT — AR Interior Design

> Session bootstrap file. Read this first, then open only the files relevant to the task.
> Update after significant architecture/feature changes. Full details: `Documentation/ARCHITECTURE.md`,
> `Documentation/KNOWN_LIMITATIONS.md`; rules: `CLAUDE.md`.

## 1. Project Overview
Android AR furniture-placement app (university demo). Scan room → detect horizontal planes → place 10 furniture
models (Modern Chair, Dining Table, Sofa, Floor Lamp, Bookshelf, Armchair, Coffee Table, Double Bed, Wardrobe, Potted Plant) → select (outline #FFB000), move (floor drag or
X/Y/Z gizmo), rotate (optional 15° snap), scale (clamped), delete. Editor Demo mode reuses the same interaction code.

## 2. Tech Stack
- Unity **6000.6.5f1** (not LTS), C#, URP 17.6.0, custom URP HLSL shaders.
- AR Foundation 6.6.2, ARCore XR Plugin 6.6.2, XR Management 4.7.0.
- Input System 1.20.1 (EnhancedTouch), uGUI + TextMeshPro 2.6.0, Unity Test Framework 1.8.0.
- **Primary platform (1.3.0): iOS / iPhone with LiDAR** — Apple ARKit XR Plugin 6.6.2, Xcode 26+ required, iOS 16.0+,
  bundle id `com.university.arinteriordesign`, build = Xcode project → signed/installed from Xcode (user step).
- Android (kept): arm64-v8a, minSdk 26, targetSdk 36, same package id, debug keystore.
- Planned before the final: Meta Quest 3/3S (OpenXR + Meta packages), keep AR code platform-neutral.
- Git: see `git log` (v1.1 work after `8805a9f`; checkpoint `e0c6613` = regenerated scenes).

## 3. Architecture
Input pipeline: `TouchInputRouter` (UI raycast at touch-down → UI pointers ignored) → `GestureRecognizer`
(tap/drag/two-finger state machine) → `InteractionController` (mode logic) → `TransformController`
(**only** writer of furniture transforms, owner lock) / `PlacementController` / `SelectionManager` (+ `SelectionOutline`).

Room scan (continuous since 1.5.0): `LiDARSceneScanner` (`SceneScanProvider`, pure `ScanStateMachine` in Core) enables
the scene's disabled `ARMeshManager` (child of XR Origin, ARKit Scene Reconstruction) automatically once a meshing
subsystem exists and keeps it running; no start/finish UI. Chunks: MeshCollider on layer `ScanMesh` (11), MeshRenderer
disabled (diagnostics preview only). Planes: horizontal + vertical, prefab = `ARPlane` only (nothing drawn); readiness and
placement use horizontal-up planes, raycast fallback to the LiDAR mesh. LiDAR detected at runtime, fallback = planes.
HUD (Measure-style): top 36 pt row with text-sized centred pills, permanent centre circle (`PlacementReticle`), bottom
+ (catalogue; picked model appears at the circle) and shutter (`ARPhotoCapture`), contextual edit bar (tap active tool
again = plain select). Min furniture scale `FurnitureScaleLimits.Min` = 30 %.

Abstractions with two implementations each:
- `SurfaceProvider` → `ARPlaneSurfaceProvider` (AR raycast + anchors) | `PhysicsSurfaceProvider` (Demo).
- `ExperienceStatusProvider` → `ARSessionStatusProvider` | `DemoStatusProvider`.

Both scenes share the same `AR Interior App` object; only the providers differ. `ARInteriorHUD` binds buttons at
runtime and reacts to events.
Assemblies: `ARInterior.Runtime`, `ARInterior.Editor`, `ARInterior.Tests.EditMode`, `ARInterior.Tests.PlayMode`.

## 4. Project Structure
- `Assets/ARInterior/Scripts/Runtime/` — `Core` (types, `ManipulationMath`, status, `GuidanceComposer`), `AR`, `Demo`,
  `Furniture` (`FurnitureDefinition` / `FurnitureCatalog` ScriptableObjects, `PlacedFurniture`), `Interaction`,
  `Rendering` (outline, axis gizmo), `UI`.
- `Assets/ARInterior/Scripts/Editor/Setup/` — `ProjectSetupWizard` (orchestrator, batch entry points), `SceneBuilder`,
  `UIBuilder`, `FurnitureAssetBuilder`, `MaterialLibrary`, `PlatformSetup`, `RenderPipelineSetup`, `ProjectValidator`,
  `AndroidBuilder`.
- `Assets/ARInterior/Scripts/Editor/Modeling/` — procedural meshes (`MeshBuilder`, `FurnitureFactory`), textures, icons, thumbnails.
- `Assets/ARInterior/Scenes/` — `MainARScene`, `DemoScene` (generated). `Prefabs/Furniture/` — 10 prefabs. `Prefabs/AR/` — hidden plane + LiDAR mesh chunk.
  `Tests/` — EditMode, PlayMode.
- `Documentation/` — full doc set. `Builds/Android/`, `Delivery/` — APK (+ source ZIP in `Delivery/`).

## 5. Implemented Features
All required features from `CLAUDE.md` §3: AR session and plane visualisation; raycast placement (one anchor per item,
duplicate guards, 25-item limit); tracking-loss handling and guidance; selection with runtime URP outline;
move (floor / axis / gizmo); rotate (per axis, snap); scale (drag / pinch, min–max, reset); two-finger twist; delete;
mobile HUD with catalogue and status; diagnostics panel (v1.2); safe area; real-world (hand) occlusion via ARCore environment depth (v1.1, device-untested); Demo scene with orbit camera; idempotent setup wizard, validator, APK builder.

## 6. Current State
- 1.4.0 (build 5) 2026-12-03: iOS pipeline PASSED (compile, validator, EditMode, PlayMode, Xcode project); not device-tested.
- 1.5.0 (build 6) 2026-12-04: continuous scan + Measure-style HUD; ran on the user's iPhone (screenshots).
- **1.5.1 (build 7) 2026-12-04: shutter photo → Photos (native plugin), + only (grid/arrow removed), dark catalogue with
  swipe-to-close, grouped diagnostics panel, centred pills, min scale 30 % — pipeline NOT RUN, device NOT RUN.**
Version 1.0.0 (2026-10-23) delivered; 1.1.0 built 2026-11-23 (pipeline PASSED, not device-tested; APK backed up in
`Builds/Archive/v1.1.0/`). **1.2.0 (code 3) built 2026-11-25: pipeline PASSED** (EditMode 103/103, PlayMode 25 + 2 skipped,
APK `Builds/Android/ARInteriorDesign.apk`); device tests pending — `Documentation/DEVICE_TEST_CHECKLIST.md` (Galaxy S25 Ultra).
- 1.2.0: drift fixes (drag distance limit 10 m, same-height surface preference, anchor-relative cancel restore,
  anchors only while tracking stable + retry policy), runtime-verified occlusion state (`OcclusionEvaluator`),
  diagnostics panel ("i" in status pill), +30 EditMode / +4 PlayMode tests.
- Occlusion device failure (1.1 test) root cause **unconfirmed**: rendering chain matches AR Foundation reference;
  use diagnostics on device to find out.
- Pipeline must be started by the user in macOS Terminal; Claude's shell cannot reach Unity.

- **1.6.0 (unreleased, 2026-12-15): CV placement experiment** — `PlacementExperiment` (Core): M0 = ARKit planes only
  (baseline), M1 = planes + LiDAR mesh fallback (default); ⓘ panel buttons `Method: M0/M1` and `Room: 1–3`;
  `PlacementTrialRecorder` logs each trial (pick → placed / 10 s timeout) to `Documents/placement_trials.csv` and shows
  counts in the panel; `Experiments/analyze_trials.py` + `EXPERIMENT_PROTOCOL.md`; `PlacementTrialTests` (EditMode).
  Pipeline NOT RUN, device NOT RUN.

- **1.6.1 (unreleased, 2026-12-15): gravity** — after any gesture ends, `InteractionController.TryStartSettling` finds the
  support below the item (`SurfaceProvider.TryFindSupport`: highest horizontal-up ARKit plane, and in M1 the LiDAR mesh,
  searched from 0.25 m above to 3 m below) and lets it fall (9.81 m/s²) or rise (1.5 m/s) onto it, then re-anchors.
  Fixes furniture hanging in the air / sinking after moves. `GravityMath` + tests. Pipeline NOT RUN, device NOT RUN.

- **1.6.2 (15 Dec, device-run): experiment done.** HUD keeps Method/Room in PlayerPrefs (device only) and a re-pick does
  not restart a running trial. 60 counted trials (3 conditions, windows in `Experiments/data/counted_windows.json`;
  `trials_io.py` merges split trials per app session): M0 29/29, M1 31/31 placed, median 1.0 vs 1.1 s, mesh fallback
  used 0/31 — no difference (ARKit planes already LiDAR-assisted, "Instant AR"). Paper/poster v2 in `Claude outputs/`.
  Pipeline after the HUD edits: user ran it before the trials (not re-checked by Claude).

## 7. Known Issues
- On-device: app runs (planes, placement, UI seen on the user's phone); occlusion failed in 1.1 test; 1.2.0 untested.
- Project moved to `~/University_Projects/AR_Vr_project/AR_VR_Project` (colon removed from path); README/KNOWN_LIMITATIONS still mention the old colon path.
- Unity version is not LTS (deviation from `CLAUDE.md`).
- Horizontal-up planes only; no persistence; no item–item collision; X/Z rotation can tilt items.
- Outline assumes one sub-mesh per renderer (enforced by validator).
- Demo orbit/zoom is mouse-only. INTERNET permission auto-added by Unity. Debug keystore only.
- Occlusion is depth-based (hard edges, depth noise near surfaces, Depth-API devices only); gizmo is not occluded.
- Floor drags stay at the item's height (±0.12 m); move onto tables via tap placement or Y handle.
- `InteractionController.cs` is the largest file (~570 lines) — split if it grows further.

## 8. Development Guidelines
- **Scenes and UI are generated**: re-running the wizard rebuilds both scenes. Add scene objects/UI via
  `SceneBuilder` / `UIBuilder`, never by hand-editing scenes. Prefab GUIDs stay stable.
- All furniture transform changes go through `TransformController` (`TryBegin/End/Cancel`).
- New AR/Demo behaviour: extend `SurfaceProvider` / `ExperienceStatusProvider` in both implementations.
- New furniture: `FurnitureFactory` + `FurnitureAssetBuilder`; one sub-mesh per renderer; metres, floor pivot.
- Occlusion is global (camera `AROcclusionManager` + depth buffer): new models need no setup, but their materials
  must write/test depth (opaque or alpha-clip; validator enforces). Do not add `ZTest Always` to furniture materials.
- Every UI control must be wired to real functionality (HUD records `BoundButtons`; tests check it).
- Pure logic → `Core` + EditMode tests; scene flows → PlayMode tests.
- After changes: wizard → `ProjectValidator` → EditMode + PlayMode tests; report PASSED / FAILED / NOT RUN honestly.
- Update `CHANGELOG.md`, `TEST_REPORT.md`, `KNOWN_LIMITATIONS.md`, `ARCHITECTURE.md` when relevant;
  Git checkpoint before risky changes.
- No new dependencies or Android permissions without need; no TODOs, empty catches or fake implementations.

## 9. Next Steps
- 1.5.0: run `Builds/ci/run_full_ios.command` + screenshot capture, then the iPhone checklist (LiDAR and non-LiDAR).
- 1.3.0 iOS: user installs iOS Build Support + Xcode 26, runs `run_pipeline.command` then `run_pipeline_ios.command`,
  opens the Xcode project, sets the team, runs on the iPhone; test LiDAR vs People source with the diagnostics panel.
- After the ARKit package is resolved: consider a combined ARKit background shader (People mask + LiDAR depth +
  margin) — needs the ARKit shader source from `Library/PackageCache`.
- Meta Quest support before the final.
- Android device checks for 1.2.0 margin/smoothing are still open.
