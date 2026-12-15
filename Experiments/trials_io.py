"""Read placement_trials.csv files into one trial per app session.

The protocol restarts the app before every trial, and the in-app trial index restarts at 1 with each launch, so a
row with index 1 starts a new session. Within a session the trial runs from the first pick of the model until it is
placed or times out. Builds before 15 Dec 2026 17:45 restarted the timer when the model was picked again while no
surface had been found (logged as a 'cancelled' row followed by a new row); those parts are added back together here.
Rows after the session's outcome (extra furniture placed in the same session) are ignored.
"""
import csv

MODEL = "Modern Chair"


def load_rows(paths):
    rows = []
    for path in paths:
        with open(path, newline="", encoding="utf-8") as f:
            rows += list(csv.DictReader(f))
    return rows


def sessions(rows):
    out = []
    for r in rows:
        if r["index"] == "1" or not out:
            out.append([])
        out[-1].append(r)
    return out


def trials(rows, since=None, until=None):
    """One dict per session: method, room, outcome (placed/timeout), seconds, surface, no_surface_taps, utc."""
    result = []
    for s in sessions(rows):
        if since and s[0]["utc"] < since or until and s[0]["utc"] > until:
            continue
        elapsed, taps, outcome = 0.0, 0, None
        for r in s:
            if r["model"] != MODEL:
                continue
            taps += int(r["no_surface_taps"])
            if r["outcome"] == "cancelled":
                elapsed += float(r["seconds"])
                continue
            seconds = elapsed + float(r["seconds"])
            if r["outcome"] == "placed" and seconds <= 10.0:
                outcome = dict(outcome="placed", seconds=seconds, surface=r["surface"])
            else:
                outcome = dict(outcome="timeout", seconds=10.0, surface="none")
            break
        if outcome is None:
            continue  # session never reached a result (only cancelled rows)
        result.append(dict(method=s[0]["method"], room=s[0]["room"], utc=s[0]["utc"],
                           no_surface_taps=str(taps), **{k: str(v) for k, v in outcome.items()}))
    return result


def counted(paths, windows_file):
    """Trials inside the counted windows listed in windows_file (JSON with a "windows" list of [since, until])."""
    import json
    with open(windows_file, encoding="utf-8") as f:
        windows = json.load(f)["windows"]
    rows = load_rows(paths)
    return [t for since, until in windows for t in trials(rows, since=since, until=until)]
