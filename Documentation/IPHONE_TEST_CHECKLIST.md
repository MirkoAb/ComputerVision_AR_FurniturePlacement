# iPhone Test Checklist — v1.4.0 (LiDAR scan)

Nothing here has been run by Claude. Record **PASSED / FAILED / NOT RUN** and what you saw in `TEST_REPORT.md`.
Test on one iPhone **with** LiDAR (Pro / Pro Max, iPhone 12 Pro or newer) and, if possible, one **without** (e.g. a
non-Pro iPhone). Editor Play mode is not evidence for LiDAR.

## Build and install

1. Close Unity. Run `Builds/ci/run_full_ios.command` (double-click). Check `Builds/ci/status_ios.txt`:
   `validate`, `editmode`, `playmode` must end with `exit=0`, then `XCODE PROJECT: …`.
2. Open `Builds/iOS/Xcode/Unity-iPhone.xcodeproj` → *Signing & Capabilities* → your Team → Run on the iPhone.
3. Optional logs: Xcode console, filter `ARInterior`.

## Tests

| # | Steps | Expected (LiDAR iPhone) | Expected (no LiDAR) |
|---|---|---|---|
| 1 | Look at the home screen | New icon: white cube in blue corner brackets on dark blue; sharp, no black corners | same |
| 2 | Open the app | Start card at the bottom over the live camera; text "LiDAR Scanner found…" | "No LiDAR on this device…" |
| 3 | Check top/bottom on a Dynamic Island / notch model and on a small model if available | Nothing under the island, notch or home indicator; card reachable with one thumb | same |
| 4 | Tap **Start Scanning** | Card fades out; title "Initializing" → "Scanning · LiDAR"; **no grid, no outlines, no mesh** on the camera | title "Scanning" |
| 5 | Diagnostics (**i**) after 20 s of slow walking | `Scan: Scanning · LiDAR · meshing on`; chunks and k tris increasing; `+N ~M` growing; `/s` > 0 | `PlanesOnly · meshing off`, chunks 0 |
| 6 | Diagnostics → **Mesh: hidden** → tap | LiDAR mesh appears (amber grid) aligned with floor, walls, furniture; no offset when walking | message "needs an iPhone with LiDAR" |
| 7 | Walk to a new area with preview on | New chunks appear; existing ones refine | — |
| 8 | Preview off; arm a chair (+) and aim at the floor | Small white ring on the floor at the screen centre, follows smoothly; nothing else drawn | same |
| 9 | Aim at a small table top / floor next to a sofa where no plane exists, tap | Chair is placed (LiDAR mesh hit; diagnostics `Centre hit: LiDAR mesh`) | no placement where no plane |
| 10 | Aim at a wall, tap | No placement on walls (vertical planes detected, not placeable) | same |
| 11 | Tap **Finish** | "Processing" ≤ 4 s → "Scan Complete"; button "Resume"; diagnostics `meshing off`; chunks stay | same flow |
| 12 | After Complete, place and move furniture | Works as before on planes and on the frozen mesh | planes only |
| 13 | Cover the camera 5 s, uncover | "Tracking Lost" → back to previous phase; nothing discarded | same |
| 14 | Home button / app switch for 10 s, return | No crash; "Tracking Lost" then recovers; furniture stays anchored | same |
| 15 | Scan for 10 minutes, then Finish | FPS (diagnostics) stays ~60 while scanning; phone warm but no thermal warning; after Finish CPU load drops | — |
| 16 | Dim the room lights while scanning | Tracking may degrade to "Tracking Lost"; recovers when lit | same |
| 17 | Hand in front of a placed chair | Depth occlusion unchanged from 1.3.0 | — |
