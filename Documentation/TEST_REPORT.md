# Test Report

Date: 2026-10-23 · Unity 6000.6.5f1 (batch mode, macOS arm64, Metal) · active build target Android.
Statuses: **PASSED** = executed and passed, **FAILED** = executed and failed, **NOT RUN** = could not be executed.

## 1.5.1 — Measure-style polish (2026-12-04)

| Check | Status | Notes |
|---|---|---|
| Unity compilation, setup, validator | NOT RUN | run `Builds/ci/run_full_ios.command` |
| EditMode (+ `DiagnosticsSummaryTests` 2, 30 % scale asset test) | NOT RUN | |
| PlayMode (+ `HudFeatureTests` 5; demo tests updated) | NOT RUN | |
| iPhone: photo to Photos, swipe, diagnostics, layout | NOT RUN | `IPHONE_TEST_CHECKLIST.md` |
| 1.5.0 on iPhone (user screenshots) | Observed | app runs, LiDAR scanning shown, circle, placement, outline; layout issues fixed in 1.5.1 |

## 1.5.0 — continuous scanning, Measure-style HUD (2026-12-04)

| Check | Status | Notes |
|---|---|---|
| Unity compilation, setup, validator | NOT RUN | run `Builds/ci/run_full_ios.command` |
| EditMode (`ScanStateMachineTests` rewritten: 9) | NOT RUN | |
| PlayMode (`ScanningTests`: 4; UI-priority test now taps Select) | NOT RUN | |
| Screenshots (opt-in, `-captureScreenshots`) | NOT RUN | |
| iPhone with / without LiDAR | NOT RUN | `IPHONE_TEST_CHECKLIST.md` |

## 1.4.0 — LiDAR scan, hidden scan visuals, start screen, app icon

| Check | Status | Notes |
|---|---|---|
| Unity compilation (2026-12-03, `run_full_ios.command`) | PASSED | setup exit 0 |
| Setup wizard + `ProjectValidator` (new LiDAR/icon/iOS checks) | PASSED | validate exit 0 |
| EditMode (126 incl. 11 `ScanStateMachineTests`) | PASSED | first run 125/126 (Finish accepted during tracking loss), fixed; second run exit 0 |
| PlayMode (31 incl. 3 `ScanningTests`) | PASSED | 29 passed, 2 opt-in skipped |
| Xcode project build | PASSED | 2026-12-03 23:36, second run: all steps exit 0 |
| iPhone with LiDAR / without LiDAR | NOT RUN | `IPHONE_TEST_CHECKLIST.md` |
| App icon artwork rendered at 1024…29 px | PASSED | preview `Documentation/Images/AppIcon_preview.png` (image check only, not on an iPhone home screen) |

## Summary

| Check | Status | Evidence |
|---|---|---|
| Package resolution (AR Foundation 6.6.2, ARCore 6.6.2, URP 17.6.0, Input System 1.20.1 …) | PASSED | `Done resolving packages`, lock file committed |
| Script compilation (all 4 project assemblies) | PASSED | 0 errors, 0 warnings in `Assets/ARInterior` |
| Setup wizard (`RunFullSetupBatch`) incl. re-run for idempotency | PASSED | exit 0, “Validation PASSED”, no duplicates after 2nd run |
| Project validator (catalogue, prefabs, dimensions, pivots, colliders, materials, outline shader/colour, URP feature, XR loader, Android settings, build scenes, null references, button wiring) | PASSED | 0 problems |
| EditMode tests | PASSED | **68 / 68** |
| PlayMode tests | PASSED | **21 / 21** passed, 2 opt-in screenshot tests skipped by design |
| Screenshot capture (opt-in) | PASSED | 2 / 2, images in `Documentation/Screenshots` |
| Android APK build (IL2CPP, ARM64) | PASSED | `Build Finished, Result: Success`; `Builds/Android/ARInteriorDesign.apk`, 35 441 428 bytes, SHA-256 `d8827d9f407f82053907aa592e30fc9e004c16c39b210a70f27345f94d28b9e2` |
| APK inspection (`aapt2`, `apksigner`) | PASSED | package `com.university.arinteriordesign`, minSdk 26, targetSdk 36, `arm64-v8a`, `libUnityARCore.so` present, v2 signature (debug certificate) |
| Source ZIP extracted into a clean folder → open, compile, validate | PASSED | exit 0, “Validation PASSED” (all `.meta` files and references resolve) |
| Install / run on a physical ARCore device | **NOT RUN** | no device connected (`adb devices` empty) |
| Real ARCore plane detection, anchors, tracking loss | **NOT RUN** | requires a device |
| Outline on a mobile GPU (GLES3) | **NOT RUN** | verified only in Editor (Metal) renders |
| Performance / frame rate on device | **NOT RUN** | requires a device |
| v1.1 hand occlusion: setup wizard, validator, EditMode, PlayMode, APK (`Builds/ci/run_pipeline.command`, 2026-11-20) | PASSED | all steps exit 0; EditMode **68 / 68**, PlayMode **21** passed + 2 skipped by design; `MainARScene` has an enabled `AROcclusionManager` (Best, smoothing on); APK 35 442 980 bytes, SHA-256 `5543db73…59317e` |
| v1.1 hand occlusion on a physical phone (2026-11-23, user test of that APK) | **FAILED** | furniture **and** the plane grid were drawn over the hand → no depth reached the depth buffer on that device; the furniture also drifted sideways and disappeared |
| v1.1 fixes: depth state in the status pill, world anchors + re-anchoring on anchor removal, version 1.1.0 — compile, validator, EditMode (+5 new cases), PlayMode, APK | **NOT RUN** | changed after the 2026-11-20 run; re-run the pipeline |
| v1.1 fixes on a physical phone (status shows `Depth on` / `No depth`; furniture stays in place) | **NOT RUN** | requires the user's device |

| v1.1.0 fixes (depth state, world anchors) — setup, validator, EditMode, PlayMode, APK (`run_pipeline.command`, 2026-11-23) | PASSED | logs in `Builds/ci`: 0 compile errors, validation passed, EditMode **73 / 73**, PlayMode **21** + 2 skipped by design, APK 35 446 160 bytes, SHA-256 `0f05f943…72cb6a` (backed up to `Builds/Archive/v1.1.0/`) |
| v1.1.0 on a physical phone | **NOT RUN** | no device results reported for this APK |
| **v1.2.0** — compile, setup, validator, EditMode, PlayMode, APK (`run_pipeline.command`, run 3, 2026-11-25 16:42) | PASSED | 0 compile errors; validation passed; EditMode **103 / 103**; PlayMode **25** passed + 2 skipped by design; `Build Finished, Result: Success`, 0 errors; APK 35 467 972 bytes, SHA-256 `30adc260…755bde1`, arm64-v8a, ARCore libs present, manifest contains version name 1.2.0 |
| **v1.2.0** on Galaxy S25 Ultra (checklist A–H) | **NOT RUN** | see [DEVICE_TEST_CHECKLIST.md](DEVICE_TEST_CHECKLIST.md) |

### v1.2.0 pipeline run 1 (2026-11-25 16:31)

Compile, setup and validator PASSED; EditMode **103 / 103** PASSED; PlayMode **FAILED** 2 / 27 (23 passed,
2 skipped by design), build skipped. Both failures: `NullReferenceException` in `AROcclusionManager.OnDisable →
InvokeFrameReceivedDefault` (AR Foundation dereferences a null subsystem when a `frameReceived` listener exists).
Fix: `ARSessionStatusProvider` subscribes only while an occlusion subsystem exists. All 4 new PlayMode tests passed.

### v1.2.0 pipeline run 2 (2026-11-25 16:39)

PlayMode **FAILED** 3 / 27 (22 passed): `NullReferenceException` in `ARCameraBackground.material`, read by
`ARSessionStatusProvider.OnEnable` before the camera's `Awake` assigned its camera manager. Fix: the material is read
only when `backgroundRenderingEnabled` (camera initialised and a frame received) and depth keywords exist. Run 3 PASSED.

### v1.2.0 first device test (user, Galaxy S25 Ultra, 2026-11-25 17:08)

Diagnostics: `Env. depth: Supported · mode Best (smoothed)`, `Depth texture: 160x90 DepthUint16 · frames 385 · age 1f`,
`Depth values: 100% valid · median 1,80 m`, `Background: BeforeOpaques · depth keyword applied`,
`Occlusion: Active`, FPS 30. Video: the hand does **not** hide the sofa or plane grid (**FAILED** for tests D/E), but the
sofa's lower edge is cut raggedly by the real floor → real-world depth **is** in the depth buffer and furniture is
depth-tested against it. Conclusion: the rendering chain works; ARCore's (smoothed, depth-from-motion, 160×90) depth
map does not contain the close, moving hand (~25–40 cm). Next: "Depth at centre" readout + smoothing toggle to
confirm on the device; static-object test C.

### v1.2.0 second device test (user videos, 2026-11-25 17:32)

- Test C (real chair in front of the virtual sofa): **PASSED** — the chair hides the sofa correctly; gizmo stays on top by design.
- Test D, smoothing on: **FAILED** — the hand is not in the smoothed depth map.
- Test D, smoothing off: **partial** — the hand occludes (blocky, 160×90), but raw depth noise near the floor punches
  large holes into the sofa.
- User also reports: model jitters/"swims" when the phone moves, and the lower edge flickers.
Action: occlusion margin in the background shader (CHANGELOG), to be re-tested with smoothing on/off.

### 1.3.0 + iOS-style HUD — `run_full_ios.command` (2026-12-03 18:13, build target iOS)

PASSED: setup, validator, EditMode **104 / 104**, PlayMode **26** + 2 skipped by design, Xcode project with ARKit
native library. Fixed on the way: catalogue backdrop wiring (validator), Editor-only background-material reset under
the iOS target, RouterDrag test made layout-aware (the new Move-options panel covered its fixed point on the
640×480 test screen) and gap-free (a frame without the finger cancels a gesture by design).

### 1.3.0 first iPhone run (2026-12-03, via Xcode 27.2)

App installed and launched; status `AR not supported`, diagnostics `Session: Unsupported`, `Env. depth: no subsystem`;
no camera prompt. Root cause: missing `UNITY_XR_ARKIT_LOADER_ENABLED` in batch builds → `libUnityARKit.a` not in the
Xcode project (verified: no ARKit native library under `Builds/iOS/Xcode/Libraries`). Fixed (CHANGELOG 1.3.0); re-run
both pipelines and reinstall.

### v1.2.0 + 5 new models — pipeline (2026-11-26 09:46)

PASSED: setup, validator (10 catalogue entries: dimensions within 4 cm, floor pivot, centred footprint, colliders,
opaque materials), EditMode **103 / 103**, PlayMode **25** + 2 skipped by design, APK 35 758 701 bytes,
SHA-256 `01702d44…4771e5c`. Thumbnails of Armchair, Coffee Table, Double Bed, Wardrobe, Potted Plant inspected visually.
Occlusion margin (built 2026-11-25 17:38 and in this APK): device test **NOT RUN** yet.

### v1.2.0 root-cause analysis (code inspection, 2026-11-25)

**Occlusion.** Verified by reading the installed package sources and the 2026-11-23 build log: ARCore background
shader writes `gl_FragDepth` from `_EnvironmentDepth` when `ARCORE_ENVIRONMENT_DEPTH_ENABLED` is set (4/4 variants
kept in the build), `ARCameraBackground` applies the occlusion frame's textures/keywords, background renders
Before Opaques, renderer feature present once, GLES3 only, depth priming off, all furniture/PlaneGrid/outline shaders
use `ZTest LEqual`, `ARCoreSettings` Depth = Optional, occlusion manager on the AR camera (Best, smoothing).
No defect found in this chain. The 2026-11-20 device failure (furniture **and** plane grid over the hand) means no
depth reached the depth buffer at all — consistent with depth frames not arriving or the keyword not being applied
on that device/session; which of these is true can only be seen on the device. v1.2.0 therefore adds runtime
evidence (diagnostics panel + logcat) instead of speculative shader changes. Status: **root cause unconfirmed**.

**Drift.** Four code defects that move furniture without the user intending it (see CHANGELOG 1.2.0 → Fixed):
unbounded horizon intersection during drags, nearest-plane jumps onto table tops, world-space restore after the
anchor was corrected, and anchor re-creation during tracking loss / no retry after failure. The plane-anchor drift
(1.0.0) was already fixed in 1.1.0 (world anchors). Whether these were *all* causes of the observed drift requires
device tests A, B, F, G, H.

## How to reproduce

```bash
P=<colon-free path to the project>
U=/Applications/Unity/Hub/Editor/6000.6.5f1/Unity.app/Contents/MacOS/Unity
$U -batchmode -projectPath $P -buildTarget Android -executeMethod ARInterior.EditorTools.Setup.ProjectSetupWizard.RunFullSetupBatch -logFile setup.log
$U -batchmode -projectPath $P -buildTarget Android -executeMethod ARInterior.EditorTools.Setup.ProjectValidator.ValidateBatch -logFile validate.log
$U -batchmode -projectPath $P -buildTarget Android -runTests -testPlatform EditMode -assemblyNames ARInterior.Tests.EditMode -testResults editmode.xml
$U -batchmode -projectPath $P -buildTarget Android -runTests -testPlatform PlayMode -assemblyNames ARInterior.Tests.PlayMode -testResults playmode.xml
$U -batchmode -projectPath $P -buildTarget Android -executeMethod ARInterior.EditorTools.Setup.AndroidBuilder.BuildApkBatch -logFile build.log
```

Exit codes: wizard/validator 0 = pass, 2 = validation problems; builder 0 = success, 3 = build failed; test runner 0 = all passed, 2 = failures.

## EditMode tests (68) — all PASSED

| Fixture | Cases | What is verified (expected = actual) |
|---|---|---|
| `ManipulationMathTests` | 17 | 15° snapping (7 angles incl. negatives), positive clamped scale incl. NaN and invalid limits, drag→scale (×2 / ×0.5), drag→degrees, twist angle, pinch ratio, ray–axis closest point and parallel rejection, ray–floor intersection, yaw-only camera facing |
| `GestureRecognizerTests` | 11 | single tap; UI-started touch never reaches the scene; duplicate *Began* → one tap; long press is not a tap; drag threshold / update / end; rejected drag ignored until release; cancel → drag cancel; vanished pointer → cancel; second finger ends drag, starts pinch, remaining finger ignored; external cancel stops updates; reset cancels |
| `StatusAndGuidanceTests` | 8 | AR state mapping (unsupported → demo hint, tracking without planes → scanning, planes → ready “Tracking · 2 surfaces”, lost + low light → “Too dark”, installing); guidance priorities |
| `TransformControllerTests` | 9 | owner lock rejects a second owner and non-owner writes; kind-specific operations; continuous and 15°-snapped rotation; local-axis rotation; uniform positive clamped scale; cancel restores pose; reset refused during a gesture; NaN ignored |
| `MeshBuilderTests` | 15 | outward winding and normals for box, rotated box, rounded box, cylinder, frustum, sphere; smoothed normals; UV3 outline channel; rounded box size |
| `ProjectAssetTests` | 8 | catalogue has the 5 required, distinct, resolvable prefabs + thumbnails; validator clean; ≥ 4 components, > 100 triangles, ≥ 2 materials per model; real-world dimensions within 4 cm and pivot on the floor; outline shaders compile + #FFB000 + render order; URP/XR/Android settings; both scenes complete; font has every HUD glyph |

## PlayMode tests (21 + 2 opt-in) — all PASSED

Run in the real `DemoScene`/`MainARScene` (Editor play mode, 640×480 batch screen).

| Test | Expected | Actual |
|---|---|---|
| `Scene_StartsReady_WithEveryControlConnected` | Demo status, Select mode, all ≥ 20 buttons bound at runtime, 5 catalogue items | as expected |
| `Placement_PutsArmedItemOnTheFloorAndSelectsIt` | item at tap point on the rug (y = 0.008), selected, disarmed, facing camera | as expected |
| `Placement_RepeatedTapsDoNotDuplicate` | same-frame and within-cooldown taps ignored; tap after 0.35 s places | 1 → 1 → 2 items |
| `Placement_OutsideTheRoom_ExplainsWhy` | no item, feedback message | as expected |
| `Selection_ShowsYellowOrangeOutlineAndDeselectRestoresMaterials` | outline + mask materials on every renderer, colour #FFB000, shader supported; deselect restores arrays; reselect works | as expected |
| `Move_SurfaceDragFollowsTheFloor` | gizmo visible, item follows floor with grab offset (±3 cm), lock released | as expected |
| `Move_AxisYLiftsWithoutSideways` | +0.5 m height, x/z unchanged | as expected |
| `Move_GrabbingAGizmoHandleUsesThatAxis` | X handle picked, movement only along local X | as expected |
| `Rotate_SnapsToFifteenDegrees` | 36° drag → 30° | as expected |
| `Rotate_WithoutSnapIsContinuous` | 18° drag → 18° | as expected |
| `Scale_IsUniformAndClampedToLimits` | clamps to max 1.3 / min 0.5, uniform, reset → 1 | as expected |
| `TwoFingerPinch_ScalesSelectedItem` | 1.5× finger distance → scale 1.5 | as expected |
| `TwoFingerTwist_RotatesAroundVerticalAxis` | 30° twist → 30° yaw, no tilt, no scale change | as expected |
| `Delete_RemovesItemAndClearsSelection` | selection/outline/gizmo cleared, object destroyed, second delete safe | as expected |
| `TransformLock_BlocksASecondHandler` | drag refused while another owner holds the lock | as expected |
| `ModeChange_DuringDrag_EndsTheGestureCleanly` | lock released, stale updates rejected, no unintended scale | as expected |
| `UiTouch_HasPriorityOverTheScene` | tap on *Move Tool* through the real router places nothing; tap on open floor places 1 | as expected |
| `RouterDrag_MovesSelectedItemThroughRealInputPath` | scripted pointer drag via TouchInputRouter moves item +0.6 m | as expected |
| `HudButtons_DriveTheTools` | every tool, axis chip, snap toggle, catalogue card toggle and delete button performs its action | as expected |
| `SwitchButton_LoadsTheARScene` | MainARScene becomes active | as expected |
| `MainARScene_WithoutARSupport_BlocksInteractionGracefully` | status *Unsupported* (not stuck in *Checking*), Demo button highlighted, taps/drags refused | as expected |
| `DocumentationScreenshots.*` (opt-in) | 6 PNGs rendered through URP incl. HUD | rendered; skipped in normal runs |

## Visual verification (Editor render, not device)

`Documentation/Screenshots/` — 01 select mode, 02 move mode with outline and X/Y/Z arrows, 03 rotate mode
(sofa outline, axis Y, snap on), 04 scale mode, 05 catalogue armed, 06 AR scene without AR support.
Observed: continuous #FFB000 silhouette outline without interior lines; gizmo drawn on top; HUD texts,
icons and thumbnails render; active tool and options highlighted.

## Defects found and fixed

| # | Found by | Defect | Fix |
|---|---|---|---|
| 1 | first compile | `UniversalRenderPipelineAsset.supportsMainLightShadows` is read-only in URP 17.6 | removed the assignment (default already on) |
| 2 | compiler warnings | obsolete `AssetDatabase.ImportPackage`, `FindObjectsByType(…, SortMode)`, `FindFirstObjectByType` | switched to `AssetPackage.Package.Import`, `FindObjectsByType(FindObjectsInactive)`, `FindAnyObjectByType` |
| 3 | validator | `PlacementController.m_Catalog` empty in both scenes: `NewScene` unloaded the saved catalogue asset | reload the catalogue by path after creating the scene |
| 4 | test design trace | an extra pinch update was sent in the frame the pinch started (sample-order dependent) | recogniser skips the update in the start frame |
| 5 | PlayMode test | without an XR subsystem `ARSession` never checks availability → status stuck at “Checking AR support…” | status provider calls `ARSession.CheckAvailability()`; now resolves to *Unsupported* + Demo hint |
| 6 | code review | triangle winding of boxes and icon triangle SDF sign were inverted | corrected; covered by `MeshBuilderTests` |
| 7 | test environment | 2 PlayMode tests tapped “floor” points that the catalogue panel covers on the 640×480 batch screen (UI correctly blocked them) | tests now pick points in the open screen area; UI-priority behaviour itself was correct |
| 8 | repository hygiene | Android CMake intermediates (`.utmp/`) were committed | ignored and untracked |
