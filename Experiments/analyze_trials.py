#!/usr/bin/env python3
"""Summarise placement_trials.csv (M0 = ARKit planes only, M1 = planes + LiDAR mesh).

Usage: python3 Experiments/analyze_trials.py path/to/placement_trials.csv [more.csv ...]
Success = placed within the 10 s timeout. Cancelled trials are ignored.
Prints a Markdown table per room and overall, plus a two-sided Fisher exact test on success.
"""
import csv
import math
import statistics
import sys
from collections import defaultdict


def fisher_two_sided(a, b, c, d):
    """2x2 table [[a, b], [c, d]] -> two-sided p-value (sum of tables no more likely than observed)."""
    n1, n2, k = a + b, c + d, a + c
    def p(x):
        return math.comb(n1, x) * math.comb(n2, k - x) / math.comb(n1 + n2, k)
    observed = p(a)
    lo, hi = max(0, k - n2), min(k, n1)
    return min(1.0, sum(p(x) for x in range(lo, hi + 1) if p(x) <= observed * (1 + 1e-9)))


def summarise(rows):
    placed = [r for r in rows if r["outcome"] == "placed"]
    times = [float(r["seconds"]) for r in placed]
    mesh = sum(1 for r in placed if r["surface"] == "lidar_mesh")
    return {
        "n": len(rows),
        "ok": len(placed),
        "rate": len(placed) / len(rows) if rows else float("nan"),
        "mean": statistics.mean(times) if times else float("nan"),
        "median": statistics.median(times) if times else float("nan"),
        "mesh": mesh,
        "taps": statistics.mean(int(r["no_surface_taps"]) for r in rows) if rows else float("nan"),
    }


def main(paths):
    rows = []
    for path in paths:
        with open(path, newline="", encoding="utf-8") as f:
            rows += [r for r in csv.DictReader(f) if r["outcome"] != "cancelled"]
    if not rows:
        sys.exit("no counted trials")
    groups = defaultdict(list)
    for r in rows:
        groups[(r["room"], r["method"])].append(r)
        groups[("all", r["method"])].append(r)
    print("| Room | Method | Trials | Placed ≤10 s | Success | Mean time (s) | Median (s) | On LiDAR mesh | No-surface taps / trial |")
    print("|---|---|---|---|---|---|---|---|---|")
    for room in sorted({k[0] for k in groups}, key=lambda x: (x == "all", x)):
        for method in ("M0", "M1"):
            g = groups.get((room, method))
            if not g:
                continue
            s = summarise(g)
            print(f"| {room} | {method} | {s['n']} | {s['ok']} | {s['rate']:.0%} | {s['mean']:.2f} | {s['median']:.2f} | {s['mesh']} | {s['taps']:.2f} |")
    m0, m1 = summarise(groups.get(("all", "M0"), [])), summarise(groups.get(("all", "M1"), []))
    if m0["n"] and m1["n"]:
        p = fisher_two_sided(m1["ok"], m1["n"] - m1["ok"], m0["ok"], m0["n"] - m0["ok"])
        print(f"\nFisher exact test, success M1 vs M0: p = {p:.3f} (n = {m1['n']} vs {m0['n']})")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    main(sys.argv[1:])
