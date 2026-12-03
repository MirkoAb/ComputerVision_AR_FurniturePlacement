# Known Limitations and Untested Behaviour

## Untested (status NOT RUN)

1. **No physical ARCore device was available** (`adb devices` listed none). Therefore AR plane detection,
   camera background, anchors (`AttachAnchor`, `TryAddAnchorAsync`, `TryRemoveAnchor`), tracking-loss
   handling with real ARCore states, touch input on a real touchscreen, safe-area layout on notched phones,
   performance/frame rate and the outline on a mobile GPU (OpenGLES3) were **not executed**. The APK builds
   and the code paths are covered by Editor tests with substitutes (physics floor, injected pointers, pure
   state mapping), but that is not device evidence.
2. The outline was visually verified only in Editor renders (Metal). Its shaders compile without errors for
   the project and target only core URP HLSL features, but the GLES3 variant has not been seen on screen.

## Environment deviations

3. **Unity version is not LTS.** CLAUDE.md asks for an LTS release; the only installed editor with Android
   support is **6000.6.5f1** (Unity 6.6, *Supported* stream; current LTS lines are 6000.3.x and 6000.0.x).
   AR Foundation/ARCore 6.6.2 were chosen because they match this editor and compile against URP 17.6.
   Moving to 6000.3 LTS would require AR Foundation/ARCore 6.3.x and re-running the setup wizard and tests.
4. **Project path contains a colon** (`AR:VR_Project`). Unity cannot open such a path; rename the folder or
   open it through a colon-free symbolic link (see README). Batch builds/tests were run through a link.
5. The APK is signed with the **Android debug keystore** (fine for `adb install`, not for Google Play).
   Configure a release keystore in *Player Settings → Publishing Settings* for distribution.

## Behavioural limitations

6. `android.permission.INTERNET` is present in the APK although the app does not use networking. Unity adds
   it automatically (*Internet Access: Auto*) because engine modules required by AR Foundation are linked.
   It is a normal (install-time) permission; removing it would need a custom manifest with `tools:node="remove"`.
7. Placement is limited to **horizontal, upward-facing planes** (floors, table tops); wall-mounted placement is
   not supported.
8. Placed furniture is **not persisted** between sessions.
9. Rotation around X/Z can tilt furniture; surface moves keep the item’s base on the surface height but do not
   resolve interpenetration with the floor or other furniture (no physics collision between items).
10. Two-finger twist always rotates around the vertical (local Y) axis; one-finger rotation uses the selected axis.
11. The outline appends materials to each renderer; it assumes one sub-mesh per renderer. All generated models
    satisfy this and the validator enforces it; imported multi-sub-mesh models would only outline their last sub-mesh.
12. In Move mode the gizmo handles take priority over furniture when a touch starts on a handle.
13. Demo mode on a phone uses a fixed camera (orbit/zoom is mouse-only).
14. The models are procedural (no sculpted detail, no normal maps); thumbnails are CPU-rendered with flat shading.
15. Re-running the setup wizard **rebuilds both scenes**; manual edits to the scenes would be overwritten, and
    scene YAML diffs are large because object IDs are regenerated.
16. Asset/scene EditMode tests require the generated content (already committed); on a fresh checkout without
    it, run *AR Interior → 2. Run Full Setup* first.
17. Screenshot capture tests are opt-in (`-captureScreenshots`) and report as *skipped* otherwise.

## Real-world (hand) occlusion

18. **NOT RUN on a device** — occlusion depends on live ARCore depth; Editor and Demo scene cannot exercise it.
    Unity compilation/tests for this change were not re-run in the session that added it (see TEST_REPORT).
19. Requires a device that supports the ARCore Depth API; elsewhere virtual objects render over the camera as before.
20. Depth-based, not segmentation-based: edges are hard (per-pixel depth test) and follow the resolution/noise of
    ARCore's depth map; fast hand motion can show slight lag or ragged edges. Soft occlusion
    (`ARShaderOcclusion` + `XR_SOFT_OCCLUSION`) would require custom shaders on every material and was not used.
21. Where virtual geometry touches a real surface (furniture feet on the floor, plane grid), depth noise may hide
    or flicker small parts very close to that surface.
22. The move gizmo is drawn with `ZTest Always` and is therefore not occluded (deliberate tool overlay).

## v1.2.0 notes

23. Occlusion on the user's phone failed in 1.1 testing; the cause is **not confirmed** (no rendering defect found in
    code). Use the diagnostics panel / `DEVICE_TEST_CHECKLIST.md` to identify it on the device.
24. ARCore depth on phones without a ToF sensor is computed from motion: fast hands (test E) and very close hands
    (< ~20–30 cm) may not be occluded or may lag; pixels without valid depth never occlude (by design of the shader).
25. During a floor drag, items stay on surfaces at their current height (±0.12 m). To move furniture onto a table,
    place it there with a tap or use the Y axis handle.
26. Drag targets farther than 10 m from the camera are ignored.
27. If ARCore cannot create an anchor after 5 attempts, the item stays at its pose in session space (logged, and
    counted as `failed` in diagnostics).
28. The diagnostics FPS value is a smoothed frame-time estimate, not a profiler measurement.
29. Anchor creation/removal and tracking-loss recovery are not covered by automated tests (no XR simulation in the
    test setup); only the pure policy and the no-anchor fallback are tested.

30. Device test 2026-11-25: occlusion pipeline confirmed working (floor cuts the sofa base), but a hand close to the
    phone is not in ARCore's depth map and therefore does not occlude. Galaxy S25 Ultra has no ToF sensor; ARCore depth
    is most reliable at 0.5–5 m and for static surfaces. The ragged contact edge between furniture and floor is the
    same depth noise (160×90 depth, upscaled).

31. Hand occlusion needs raw (unsmoothed) depth on this phone, and is blocky (160×90 depth upscaled, no edge
    smoothing). The occlusion margin means a real object must be ~5 cm + 8 % of its distance in front of furniture
    before it hides it (e.g. ~15 cm at 1.2 m); objects closer to the furniture than that do not occlude.
32. `ARCoreBackgroundOcclusionMargin.shader` is a copy of the ARCore XR Plugin 6.6.2 background shader; re-copy it
    when upgrading the ARCore package.

## iOS (1.3.0)

33. Not built or tested on an iPhone yet (needs iOS Build Support, Xcode 26+, a device).
34. Source "Depth" on iPhone combines LiDAR (with margin) and the people mask; "People" uses only the people mask
    (other real objects then do not occlude).
35. Both background shaders (ARCore, ARKit) are copies of the package shaders; re-copy them on package upgrades.
36. Free Apple ID signing: the installed app stops launching after 7 days and must be re-installed from Xcode.

## Unresolved defects

None known at delivery time. Defects found and fixed during development are listed in
[TEST_REPORT.md](TEST_REPORT.md#defects-found-and-fixed).

## Continuous LiDAR scan + Measure-style HUD (1.5.0) — NOT RUN on a device

- Not tested on an iPhone by Claude. 1.4.0 passed the Unity pipeline (compile, validator, tests, Xcode project);
  1.5.0 must be re-run with `Builds/ci/run_full_ios.command`, then `Documentation/IPHONE_TEST_CHECKLIST.md`.
- LiDAR detection relies on the ARKit meshing subsystem plus scene-depth support or real mesh data.
- Meshing runs for the whole session on LiDAR devices (continuous by design): CPU/GPU/thermal load over long sessions
  must be measured on the device; the app does not read the thermal state (no native plugin).
- The scan mesh is used for placement raycasts and the centre circle only (no occlusion by the mesh, no physics,
  no export or persistence). Mesh classification is not enabled.
- In AR the demo switch appears only when AR is unsupported; on a working device the demo room is not offered.
- The centre circle is drawn on top of everything (ZTest Always), also over furniture it points at.

## 1.5.1 notes — NOT RUN on a device

- Photo saving to Photos is implemented natively but untested on an iPhone; the first save shows the iOS permission
  prompt. In Editor batch mode the end-of-frame capture may not be delivered (the test then reports Ignored).
- The photo is the rendered screen (camera + furniture + depth occlusion) at screen resolution, not a full-resolution
  camera still.
- The sheet closes by swipe only from the drag handle; the list itself scrolls normally.
