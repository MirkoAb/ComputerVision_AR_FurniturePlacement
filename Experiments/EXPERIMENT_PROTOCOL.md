# Placement experiment: M0 vs M1

**Question.** Does adding the LiDAR scene mesh as a fallback (M1) make furniture placement succeed more often and faster than ARKit planes alone (M0, baseline)?

| | Method |
|---|---|
| **M0 (baseline)** | AR Foundation raycast against ARKit planes only (`PlaneWithinPolygon`, horizontal-up) |
| **M1 (ours)** | the same plane raycast; if it misses, a raycast against the hidden LiDAR scene mesh (faces ≤ 20° from up, ≤ 8 m) |

Everything else is identical: same app build, iPhone, rooms, model, operator and timeout.

## Metrics (logged automatically)
- **Success**: model placed within **10 s** of picking it in the catalogue.
- **Time to placement** (s) for successful trials.
- **Surface**: `plane` or `lidar_mesh`.
- **No-surface taps**: taps that found no surface during the trial.

## Procedure
1. Open ⓘ Diagnostics. Set **Room: 1/2/3** for the current place and **Method: M0** or **M1**.
2. Fresh start for every trial: close and reopen the app (or wait until the room is unknown to ARKit), stand at the marked start point.
3. Tap **+**, pick the **Modern Chair**, aim at the target surface and tap until it is placed (or 10 s pass).
4. Do 10 trials per method per room; alternate M0 and M1 blocks (M0 ×5, M1 ×5, M0 ×5, M1 ×5) so learning and lighting changes affect both equally.
5. The first 2 trials in each room are practice: change method or room once to discard them, or delete their rows.

Rooms / conditions:
1. Open floor (easy, many features).
2. Small surface next to furniture (e.g. a low table or the floor beside a sofa).
3. Hard: dim light or a plain, low-texture floor.

## Getting the data
Xcode → Window → Devices and Simulators → the iPhone → AR Interior Design → ⋯ → **Download Container** → `AppData/Documents/placement_trials.csv`.
The ⓘ panel also shows live counts (`M0 trials`, `M1 trials`) as a backup.

```bash
python3 Experiments/analyze_trials.py placement_trials.csv
```
