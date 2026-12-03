# iPhone Test Checklist — v1.5.0 (continuous LiDAR scan, Measure-style HUD)

Nothing here has been run by Claude. Record **PASSED / FAILED / NOT RUN** and what you saw in `TEST_REPORT.md`.
Test on an iPhone **with** LiDAR (Pro / Pro Max, 12 Pro or newer) and, if possible, one **without**.
Editor Play mode is not evidence for LiDAR.

## Build and install

1. Close Unity. Run `Builds/ci/run_full_ios.command`. `Builds/ci/status_ios.txt` must end with `XCODE PROJECT: …`.
2. Open `Builds/iOS/Xcode/Unity-iPhone.xcodeproj` → Signing & Capabilities → Team → Run on the iPhone.
3. Optional logs: Xcode console, filter `ARInterior`.

## Tests

| # | Steps | Expected (LiDAR) | Expected (no LiDAR) |
|---|---|---|---|
| 1 | Home screen | New icon (white cube in blue corner brackets) | same |
| 2 | Open the app | Camera starts immediately, **no start screen, no Start button**; status "Starting AR…" → "LiDAR · Scanning" | → "Scanning" |
| 3 | Look at the screen | Thin white circle in the centre; no grid, mesh, outlines; compact top row and bottom bar (catalogue · + · select) | same |
| 4 | Aim at the floor / a table | Circle lies flat on the surface (ellipse in perspective), bright; in the air → small dimmed circle | same (planes only) |
| 5 | ⓘ after 20 s of slow walking | `Scan: Scanning · LiDAR · meshing on`; chunks and k tris increasing; `/s` > 0 | `PlanesOnly · meshing off` |
| 6 | ⓘ → Mesh: hidden → tap | Amber LiDAR mesh appears aligned with the room; turn it off again | "needs an iPhone with LiDAR" |
| 7 | With ⓘ open: open the catalogue, pick a model, close, select/deselect, switch Move/Rotate/Scale for 30 s while moving | Chunk counter keeps growing the whole time; `meshing on` never changes | — |
| 8 | Catalogue → pick a chair; aim the circle at the floor; tap **+** | + turns amber when armed; chair appears at the circle; edit bar (Move · Rotate · Scale · Delete) appears | same |
| 9 | Aim at a small table top / floor next to a sofa where no plane exists; tap + | Placed on the LiDAR mesh (`Centre hit: LiDAR mesh`) | no placement there |
| 10 | Aim at a placed chair (nothing armed) | Circle turns amber; tap selects it | same |
| 11 | Deselect (tap empty floor) | Edit bar and name pill disappear | same |
| 12 | Cover the camera 5 s | "Tracking Lost" → "LiDAR · Scanning"; chunk count unchanged or growing, never reset | same |
| 13 | Home → wait 10 s → reopen | "Paused"/"Tracking Lost" → scanning resumes by itself; furniture stays; chunks kept | same |
| 14 | Notch / Dynamic Island / small iPhone | Top row below the island; bottom bar above the home indicator; reachable one-handed | same |
| 15 | Scan for 10 min | FPS ~60 in ⓘ; phone warm, no thermal warning | — |
| 16 | Dim the lights | Tracking may degrade, recovers when lit; no crash | same |
