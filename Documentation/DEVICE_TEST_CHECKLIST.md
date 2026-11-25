# Device Test Checklist — v1.2.0 (Samsung Galaxy S25 Ultra)

These tests need a physical phone. Nothing here has been run by Claude; record **PASSED / FAILED / NOT RUN** and
what you saw in `TEST_REPORT.md`. Galaxy S25 Ultra is listed by Google as supporting the ARCore Depth API.

## Install

1. Phone: Settings → About phone → Software information → tap *Build number* 7× → Developer options → *USB debugging* on.
2. Mac: `adb install -r Builds/Android/ARInteriorDesign.apk` (or copy the APK to the phone and open it; allow
   “Install unknown apps” for your file manager). `-r` keeps app data; uninstall first if the signature differs.
3. Optional logs while testing: `adb logcat -s Unity | grep ARInterior`.
4. Settings → Apps → *AR Interior Design* → should show version **1.2.0**.

## Before the tests

- Good light, textured floor, start ~1.5 m from the floor area.
- Open the app → wait for `N surfaces · …` in the status pill → tap **i** to open diagnostics. Note:
  `Env. depth`, `Depth texture`, `Depth values`, `Background … depth keyword applied`, `Occlusion`.

## Tests

| # | Steps | Expected | Record |
|---|---|---|---|
| 0 | Open diagnostics after 10 s of scanning | `Occlusion: Active (Occlusion Active)`; depth texture e.g. 160×90 DepthUint16/DepthFloat32, frames increasing, age a few frames; valid > 50 %; `depth keyword applied` | write all 6 depth lines |
| A | Place a chair, walk a full circle around it (2–3 m radius) | Chair stays on the same floor spot; no slide, no rotation, no scale change | max visible offset (cm) |
| B | Point the camera away (ceiling/another room) for 10 s, return | Chair is where it was; pill may show `Tracking Limited`, then recovers; `Anchors: … tracking` | |
| C | Put a box/bag between camera and chair (0.5–1.5 m from phone) | The real object hides the chair where it is closer; chair reappears when the object is removed | |
| D | Move a hand slowly in front of the chair (30–60 cm from phone) | Hand covers the chair and the plane grid; edges may be rough | |
| E | Move the hand quickly | Occlusion may lag or leave gaps (depth-from-motion); no crash | describe lag |
| F | Place 4–5 items across the room, walk around for 1 min | All keep their positions relative to each other and the room | |
| G | Cover the camera with a hand for 5 s (or move very fast), then uncover | Pill `Tracking Limited` → recovers; no item jumps; `pending 0` afterwards | |
| H | Select → Move (drag across floor, including past a table and toward the far wall/horizon), Rotate, Scale, then wait 30 s | Item follows finger on the same surface, never flies off; rotation/scale kept; no drift afterwards | |

## If occlusion does not work (test 0/C/D fail)

Report the diagnostics lines; they distinguish the causes:

| Diagnostics show | Meaning |
|---|---|
| `Env. depth: Unsupported` | device/ARCore reports no Depth API → update *Google Play Services for AR* and retry |
| `Depth texture: none received` with mode `Best` | depth subsystem runs but produces no frames (move the phone; check logcat) |
| frames arrive, `depth keyword NOT applied` | rendering integration problem (camera background) — send the logcat |
| keyword applied, `Depth values: 0% valid` | depth images are empty (too close / featureless scene) |
| `Occlusion Active` but hand still not hidden | depth reaches the shader but not the depth test → send a screenshot + logcat |
