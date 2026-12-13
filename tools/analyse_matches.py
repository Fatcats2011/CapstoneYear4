"""Compares how people and bots drive, from the files MatchRecorder writes.

    python tools/analyse_matches.py                      every match in the game's folder
    python tools/analyse_matches.py path\\to\\folder      or another folder (or one file)

Each driver kind gets a column: people against the three bot personalities cannot be told apart by seat alone, so people
are "person" and every bot seat is "bot". Numbers are per minute of driving so matches of any length compare.
"""
import csv
import glob
import math
import os
import sys
from collections import defaultdict

DEFAULT = os.path.expandvars(r"%USERPROFILE%\AppData\LocalLow\*\*\matches")
COUNTER_STEER = 0.2  # stick against the drift's side by more than this counts as counter-steering
OFF_CENTRE = 0.1  # the stick has chosen a side beyond this
DRIFT_MIN, DRIFT_MAX = 0.3, 1.4  # how much the stick leans into the drift, worst to best (the scooter's drift turn limits)
TIER_POINTS = (30, 60, 90)  # charge for tier 1, 2 and 3
TURN_BANDS = [("straight", 0, 15), ("gentle", 15, 45), ("sharp", 45, 1000)]  # degrees per second of heading change


def files(where):
    if os.path.isfile(where):
        return [where]
    found = []
    for folder in glob.glob(where):
        found += glob.glob(os.path.join(folder, "match-*.csv"))
    return sorted(found)


def last_dt(prev, t):
    return 0 < t - prev["t"] < 1


def new_totals():
    return defaultdict(float)


def read(path, totals):
    """Adds a match to each driver kind's totals. Returns its mode, and each seat's kind and final score"""
    mode = "?"
    golden = False
    last = {}
    first = {}
    kinds = {}
    scores = {}
    drift = {}  # per seat: the drift in progress (side, charge points), which a 19-column row has to estimate
    fps = None
    with open(path, newline="", encoding="utf-8") as f:
        for row in csv.reader(f):
            if not row:
                continue
            if row[0] == "match":
                mode = row[1]
                golden = len(row) > 4 and row[4] == "golden"
            elif row[0] == "e" and row[3].lstrip("-").isdigit() and int(row[3]) in kinds:
                totals[kinds[int(row[3])]][row[2]] += 1
            elif row[0] == "f" and len(row) > 1:
                fps = float(row[1])
            elif row[0] == "s":
                t, seat = float(row[1]), int(row[2])
                kind = "bot" if row[3] == "1" else "person"
                kinds[seat] = kind
                x, z = float(row[4]), float(row[6])
                speed = math.hypot(float(row[7]), float(row[8]))
                heading = float(row[9])
                scores[seat] = int(row[16])
                t_ = totals[kind]
                first.setdefault(seat, t)
                prev = last.get(seat)
                if prev:
                    dt = t - prev["t"]
                    if 0 < dt < 1:
                        t_["seconds"] += dt
                        t_["metres"] += math.hypot(x - prev["x"], z - prev["z"])
                        t_["speed_time"] += speed * dt
                        t_["full_throttle"] += dt if float(row[11]) > 0.9 else 0
                        t_["braking"] += dt if float(row[12]) > 0.1 else 0
                        t_["drifting"] += dt if row[14] == "1" else 0
                        t_["still"] += dt if speed < 2 else 0
                        turn = abs((heading - prev["heading"] + 180) % 360 - 180) / dt
                        for name, low, high in TURN_BANDS:
                            if low <= turn < high:
                                t_[name + "_time"] += dt
                                t_[name + "_speed"] += speed * dt
                    if row[13] == "1" and not prev["boost"]:
                        t_["boosts"] += 1
                    if prev["drifting"]:
                        t_["drift_seconds"] += dt
                        if prev["stick"] * prev["side"] < -COUNTER_STEER:
                            t_["counter_steering"] += dt
                        if row[14] != "1" and prev["tier"] > 0:
                            t_["drift_boosts"] += 1
                stick = float(row[10])
                drifting = row[14] == "1"
                state = drift.setdefault(seat, {"side": 0, "points": 0.0})
                if len(row) >= 24:  # the recorder's own count of the drift
                    side, tier = int(row[19]), int(row[21])
                else:  # estimated: the side is the first off-centre stick, the charge builds with how far the stick leans into it
                    if not drifting:
                        state["side"], state["points"] = 0, 0.0
                    else:
                        if state["side"] == 0 and abs(stick) > OFF_CENTRE:
                            state["side"] = 1 if stick > 0 else -1
                        if prev and last_dt(prev, t) and state["side"] != 0:
                            strength = DRIFT_MIN + (DRIFT_MAX - DRIFT_MIN) * (state["side"] * stick + 1) / 2
                            state["points"] += (1.2 + 40 * strength) * (t - prev["t"])
                    side = state["side"]
                    tier = sum(state["points"] > limit for limit in TIER_POINTS)
                last[seat] = {"t": t, "x": x, "z": z, "heading": heading, "boost": row[13] == "1", "drifting": drifting, "stick": stick, "side": side, "tier": tier}
    # Scores carry on through the golden round, so its file would count the main round's twice
    for seat, score in scores.items():
        if not golden:
            totals[kinds[seat]]["score"] += score
            totals[kinds[seat]]["seats"] += 1
            totals[kinds[seat]]["main_seconds"] += last[seat]["t"] - first[seat]
    return mode, {seat: (kinds[seat], score) for seat, score in scores.items()}, fps


# The user's own driving (20 matches, Nov 14-25), and what bots should reach: docs/superpowers/specs/2026-12-01-bot-driving-and-presence-design.md
# (name, value from the totals, format, the user's number, the target as text and a test of it, or None)
USER = [
    ("deliveries per minute", lambda t, m: t["delivered"] / m, "%.2f", 1.51, ">= 1.0", lambda v: v >= 1.0),
    ("falls per minute", lambda t, m: t["fell"] / m, "%.2f", 0.29, "<= 0.4", lambda v: v <= 0.4),
    ("speed, gentle (m/s)", lambda t, m: t["gentle_speed"] / max(t["gentle_time"], 1e-6), "%.1f", 27.3, "within 20%", lambda v: abs(v - 27.3) <= 0.2 * 27.3),
    ("speed, sharp (m/s)", lambda t, m: t["sharp_speed"] / max(t["sharp_time"], 1e-6), "%.1f", 24.9, "within 20%", lambda v: abs(v - 24.9) <= 0.2 * 24.9),
    ("% braking", lambda t, m: 100.0 * t["braking"] / max(t["seconds"], 1e-6), "%.0f", 1, "<= 4", lambda v: v <= 4),
    ("% drifting", lambda t, m: 100.0 * t["drifting"] / max(t["seconds"], 1e-6), "%.0f", 15, ">= 8", lambda v: v >= 8),
    ("boosts per minute", lambda t, m: t["boosts"] / m, "%.1f", 2.0, "<= 3.5", lambda v: v <= 3.5),
    ("% full throttle", lambda t, m: 100.0 * t["full_throttle"] / max(t["seconds"], 1e-6), "%.0f", 78, "", None),
]


def bots_only(totals):
    bot = totals.get("bot")
    if bot is None:
        print("No bot-driven seats in these matches")
        return
    minutes = max(bot["seconds"] / 60.0, 1e-6)
    print()
    print("%-24s%10s%10s%14s  %s" % ("bots only", "bots", "user", "target", ""))
    for name, value, form, user, target, test in USER:
        v = value(bot, minutes)
        verdict = "" if test is None else ("ok" if test(v) else "MISS")
        print("%-24s%10s%10s%14s  %s" % (name, form % v, form % user, target, verdict))
    print("%.1f minutes driven by bots" % minutes)


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    only = "--bots-only" in sys.argv[1:]
    where = args[0] if args else DEFAULT
    paths = files(where)
    if not paths:
        print("No matches in " + where)
        return
    totals = defaultdict(new_totals)
    for path in paths:
        mode, seats, fps = read(path, totals)
        print(os.path.basename(path), mode, ", ".join("seat %d %s $%d" % (s, k, v) for s, (k, v) in sorted(seats.items())),
              "" if fps is None else "(%.0f fps)" % fps)

    if only:
        bots_only(totals)
        return
    kinds = sorted(totals)
    print()
    print("%-28s" % "" + "".join("%12s" % k for k in kinds))

    def line(name, value, form="%.1f"):
        print("%-28s" % name + "".join("%12s" % (form % value(totals[k])) for k in kinds))

    minutes = lambda t: max(t["seconds"] / 60.0, 1e-6)
    share = lambda key: (lambda t: 100.0 * t[key] / max(t["seconds"], 1e-6))
    line("minutes driven", minutes)
    line("score per seat", lambda t: t["score"] / max(t["seats"], 1), "%.0f")
    line("score per minute", lambda t: t["score"] / max(t["main_seconds"] / 60.0, 1e-6), "%.0f")
    line("deliveries per minute", lambda t: t["delivered"] / minutes(t), "%.2f")
    line("steals per minute", lambda t: t["stole"] / minutes(t), "%.2f")
    line("robbed per minute", lambda t: t["robbed"] / minutes(t), "%.2f")
    line("falls per minute", lambda t: t["fell"] / minutes(t), "%.2f")
    line("boosts per minute", lambda t: t["boosts"] / minutes(t))
    line("average speed (m/s)", lambda t: t["speed_time"] / max(t["seconds"], 1e-6))
    for name, _, _ in TURN_BANDS:
        line("speed, %s (m/s)" % name, lambda t, n=name: t[n + "_speed"] / max(t[n + "_time"], 1e-6))
    line("% full throttle", share("full_throttle"), "%.0f")
    line("% braking", share("braking"), "%.0f")
    line("% drifting", share("drifting"), "%.0f")
    line("drift boosts per minute", lambda t: t["drift_boosts"] / minutes(t))
    line("% of drift counter-steering", lambda t: 100.0 * t["counter_steering"] / max(t["drift_seconds"], 1e-6), "%.0f")
    line("% stopped", share("still"), "%.0f")


if __name__ == "__main__":
    main()
