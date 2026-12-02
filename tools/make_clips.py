"""Cuts short replay clips of the person's own driving for the scooter model's fit (ScooterFitTests).

    python tools/make_clips.py                 reads the game's match folder, writes the fixture
    python tools/make_clips.py <folder>        or another folder of match-*.csv files
    python tools/make_clips.py <folder> --bots --out <file> [--per-kind N]
                                               bot seats instead (every one; for checking the fit on planner-driven
                                               bench matches), written to another file, never the committed fixture

Only Standard main-round files are used (a seat carrying the golden order or the Mother Lode drives slower), and only
the person's seat (bot = 0). A clip is 30 samples (3 s at 10 a second) that are grounded throughout, start neither
drifting nor boosting, have no horn boost in the second before (its wheelie would still be steering the push), have no
fell or robbed event inside, change height by under 0.5 m, and have no knock (a velocity jump between two samples
that the scooter's own push cannot make: a wall, a clash or a ground pad), no speed loss at full throttle of over
3 m/s between two samples beyond what drag takes (a bump into something), no speed gain beyond what the push can
make (a ground boost pad), no other scooter within 10 m ahead or 4 m around from 1.5 s before (a slipstream push builds behind one; a clash), no
reverse gear, and no drift release whose velocity fits neither a drift boost nor none (a knock). Up to 8 of each kind are kept, spread
across the files:

    straight      flat out with the heading turning 45 degrees or less in all (the person never holds the stick
                  dead centre for 3 s), no drift, no boost
    bend          a sharp bend (90 degrees or more) with no drift and no boost
    drift_in      a drift that starts inside the clip and is held with the stick full in, no boost
    drift_counter a drift with at least 0.3 s of counter-steer, no boost
    drift_boost   a drift released inside the clip with enough charge to pay a drift boost
    horn_boost    a horn boost started inside the clip

Measurement only (left out of the fit; ScooterFit.RELEASE_ERROR): every non-overlapping window that passes the rules
above, whatever its kind, and releases a drift with no knock at the release. release_mismatch when a release paid a
different tier from the charge estimated at 10 samples a second (mostly within a couple of points of a threshold: the
replay cannot reproduce it), release_extra otherwise (uncapped, unless it is already one of the fit's clips).

All clips go into one file, Assets/Tests/Editor/Fixtures/ScooterClips.csv: each is a line "clip,<kind>,<source file>"
then its raw s rows.
"""
import csv
import glob
import math
import os
import sys

DEFAULT = os.path.expandvars(r"%USERPROFILE%\AppData\LocalLow\The Boo Crew\Dead on Arrival\matches")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Tests", "Editor", "Fixtures", "ScooterClips.csv")
LENGTH = 30  # samples per clip (3 s)
PER_KIND = 8
KINDS = ["straight", "bend", "drift_in", "drift_counter", "drift_boost", "horn_boost"]
MISMATCH = "release_mismatch"  # measurement only: a drift release paid a different tier from the estimated charge
EXTRA = "release_extra"  # measurement only: every other window releasing a drift cleanly that is not already a fit clip
MAX_RISE = 0.5  # metres of height change allowed inside a clip
BOOST_CLEAR = 1.0  # seconds before the clip with no horn boost (the wheelie outlasts the boost by about 1 s)
KNOCK = 7.0  # m/s of velocity change between two samples (0.1 s) the push cannot make: full push is under 5 m/s
STRAIGHT_TURN = 45.0  # degrees of heading change (summed) a straight clip may have: the analyser's straight band, 15 per second
COUNTER_STEER = 0.2 # stick against the drift's side by more than this counts as counter-steering
FULL_IN = 0.8  # stick into the drift's side by at least this counts as full in
DRIFT_MIN, DRIFT_MAX = 0.3, 1.4  # the scooter's drift turn limits
TIER_1 = 30.0  # charge for the first drift boost tier
DRIFT_KEEP = 0.65  # what a drift boost keeps of the velocity
DRIFT_BOOSTS = (16.0, 24.0, 32.0)  # m/s each drift boost tier adds along the heading (800, 1200, 1600 for one 0.02 s step)
PAID_MISS = 6.0  # m/s a sample's velocity may miss the best explanation by (a sample's push and drag)
NEAR = 10.0  # metres: another scooter ahead closer than this (the slipstream reaches 8 m) rules a clip out
SLIPSTREAM_CONE = 30.0  # degrees either side of the heading that counts as ahead
CLASH = 4.0  # metres: another scooter this close in any direction may be touching
SLIPSTREAM_TIME = 1.5  # seconds a slipstream takes to build, and so how long before the clip no scooter may be near
PUSH = 47.0  # the scooter's full push (m/s per second)
FLAT_DRAG = 1.2  # the least the drag takes at speed (per second), a little under the ball's 1.4
BOOST_DRAG = 0.75  # the same while horn boosting, a little under the ball's 0.86
SPEED_NOISE = 1.5  # m/s of speed gain between two samples allowed over what the push can make
LOSS_DRAG, LOSS_PUSH = 1.4, 37.0  # the most the speed can fall at full throttle per second: drag above about 26 m/s
KNOCK_LOSS = 3.0  # m/s of speed lost between two samples at full throttle beyond that: a bump (most samples lose under 2)
REVERSE_SPEED = 2.0  # m/s under which the brake can put the scooter into reverse gear


def files(where):
    if os.path.isfile(where):
        return [where]
    return sorted(glob.glob(os.path.join(where, "match-*.csv")))


def read(path):
    """The person's rows (raw text and parsed) and the times of their fell and robbed events, for a Standard main file"""
    seats = read_seats(path, bots=False)
    if seats is None:
        return None, None
    return (seats[0][1], seats[0][2]) if seats else ([], [])


def read_seats(path, bots):
    """For a Standard main file, [(seat, rows, bad)]: the first person seat (bots False) or every bot seat (bots True), its
    rows (raw text and parsed) and the times of its fell and robbed events. None for another kind of file"""
    with open(path, newline="", encoding="utf-8") as f:
        lines = f.read().splitlines()
    head = next(csv.reader([lines[0]]))
    if head[0] != "match" or head[1] != "Standard" or (len(head) > 4 and head[4] != "main"):
        return None
    wanted, rows, bad = [], {}, {}
    everyone = {}  # time -> every seat's (seat, x, z, bot) at that sample
    for line in lines[1:]:
        row = line.split(",")
        if row[0] == "s":
            seat = int(row[2])
            everyone.setdefault(row[1], []).append((seat, float(row[4]), float(row[6]), row[3] == "1"))
            if (row[3] == "1") != bots:
                continue
            if seat not in wanted:
                if wanted and not bots:
                    continue  # the person's: the first person seat only
                wanted.append(seat)
            rows.setdefault(seat, []).append({"raw": line, "time": row[1], "t": float(row[1]), "x": float(row[4]), "y": float(row[5]), "z": float(row[6]),
                         "vx": float(row[7]), "vz": float(row[8]),
                         "heading": float(row[9]), "steer": float(row[10]), "acc": float(row[11]), "brake": float(row[12]),
                         "boost": row[13] == "1", "drift": row[14] == "1", "grounded": row[15] == "1"})
        elif row[0] == "e" and row[2] in ("fell", "robbed") and row[3].lstrip("-").isdigit():
            bad.setdefault(int(row[3]), []).append(float(row[1]))
    found = []
    for seat in wanted:
        for r in rows[seat]:
            # the person's clips count the bots around them (as the fixture was cut); a bot's, every other seat
            r["near"] = min([math.hypot(x - r["x"], z - r["z"]) for s, x, z, bot in everyone.get(r["time"], [])
                             if s != seat and (bots or bot) and in_reach(r, x, z)] + [1e9])
        found.append((seat, rows[seat], bad.get(seat, [])))
    return found


def in_reach(r, x, z):
    """Whether another scooter at (x, z) can push this one: ahead of it (a slipstream), or touching (a clash)"""
    dx, dz = x - r["x"], z - r["z"]
    distance = math.hypot(dx, dz)
    if distance < CLASH:
        return True
    rad = math.radians(r["heading"])
    return (dx * math.sin(rad) + dz * math.cos(rad)) > distance * math.cos(math.radians(SLIPSTREAM_CONE))


def turned(a, b):
    return (b - a + 180) % 360 - 180


def drifts(clip):
    """Each drift in the clip: (first index, last index, side) - the side is the first off-centre stick"""
    found, i = [], 0
    while i < len(clip):
        if clip[i]["drift"]:
            j = i
            while j + 1 < len(clip) and clip[j + 1]["drift"]:
                j += 1
            side = 0
            for k in range(i, j + 1):
                if abs(clip[k]["steer"]) > 0.1:
                    side = 1 if clip[k]["steer"] > 0 else -1
                    break
            found.append((i, j, side))
            i = j + 1
        else:
            i += 1
    return found


def charge(clip, first, last, side):
    """The drift's estimated charge points (BallDriving.Drift's rate with the prefab's numbers)"""
    points = 0.0
    for k in range(first + 1, min(last + 2, len(clip))):
        strength = DRIFT_MIN + (DRIFT_MAX - DRIFT_MIN) * (side * clip[k - 1]["steer"] + 1) / 2
        points += (1.2 + 40 * strength) * (clip[k]["t"] - clip[k - 1]["t"])
    return points


def usable(rows, bad, i, check_releases=True):
    """Whether the 30 samples from i can be a clip at all (check_releases=False skips releases_match, for analysis)"""
    clip = rows[i:i + LENGTH]
    if len(clip) < LENGTH:
        return False
    t0, t1 = clip[0]["t"], clip[-1]["t"]
    if not 2.7 < t1 - t0 < 3.3:  # a gap in the recording
        return False
    if any(not r["grounded"] for r in clip) or clip[0]["drift"] or clip[0]["boost"]:
        return False
    if max(r["y"] for r in clip) - min(r["y"] for r in clip) >= MAX_RISE:
        return False
    if any(t0 <= t <= t1 for t in bad):
        return False
    k = i - 1
    while k >= 0 and rows[k]["t"] >= t0 - BOOST_CLEAR:
        if rows[k]["boost"]:
            return False
        k -= 1
    k = i
    while k >= 0 and rows[k]["t"] >= t0 - SLIPSTREAM_TIME:
        if rows[k]["near"] < NEAR:
            return False  # another scooter close by: a slipstream push builds up behind one, and they clash
        k -= 1
    if any(r["near"] < NEAR for r in clip):
        return False
    for a, b in zip(clip, clip[1:]):
        jump = math.hypot(b["vx"] - a["vx"], b["vz"] - a["vz"])
        explained = (b["boost"] and not a["boost"]) or (a["drift"] and not b["drift"])
        if jump > KNOCK and not explained:
            return False
        gain = speed(b) - speed(a)
        drag = BOOST_DRAG if a["boost"] or b["boost"] else FLAT_DRAG
        if gain > max(0.0, PUSH - drag * speed(a)) * (b["t"] - a["t"]) + SPEED_NOISE and not explained:
            return False  # faster than the push can make it: a ground boost pad
        pushing = a["acc"] >= 0.9 and a["brake"] < 0.05 and not (a["drift"] or b["drift"]) and a["boost"] == b["boost"]
        if pushing and -gain > max(0.0, LOSS_DRAG * speed(a) - LOSS_PUSH) * (b["t"] - a["t"]) + KNOCK_LOSS:
            return False  # slower at full throttle than drag can make it: a bump into something
    for r in clip:
        if reversing(r):
            return False  # reverse gear, which the model does not cover
    return releases_match(clip) == "ok" if check_releases else True


def releases_match(clip):
    """Whether every drift that ends inside the clip ends as its estimated charge says it should: "ok", "knock" (the
    velocity after the release fits neither a drift boost nor none, so something hit the scooter) or "mismatch" (the
    recording paid a different tier from the charge estimated at 10 samples a second)"""
    status = "ok"
    for first, last, side in drifts(clip):
        if last == LENGTH - 1 or side == 0:
            continue
        after = clip[last + 1]
        if after["acc"] < 0.05 or speed(after) < 6:
            continue  # dropped by the throttle or the speed: the model drops it the same way, with no boost
        seen = paid_tier(clip[last], after)
        if seen == 0 and last + 2 < LENGTH:
            later = paid_tier(after, clip[last + 2])  # the boost lands in the physics step after the sample
            if later not in (None, 0):
                seen = later
        if seen is None:
            return "knock"
        if seen != tier(charge(clip, first, last, side)):
            status = "mismatch"
    return status


def paid_tier(a, b):
    """The drift boost tier (0 = none) that best explains the velocity going from sample a to sample b, or None when
    none does: a boost keeps 0.65 of the velocity and adds 16, 24 or 32 m/s along the heading, so with the scooter
    sliding well off its heading (as it is after a drift) the speed alone cannot tell a paid boost from none"""
    rad = math.radians(b["heading"])
    misses = [math.hypot(b["vx"] - a["vx"], b["vz"] - a["vz"])]
    for push in DRIFT_BOOSTS:
        misses.append(math.hypot(b["vx"] - (DRIFT_KEEP * a["vx"] + push * math.sin(rad)),
                                 b["vz"] - (DRIFT_KEEP * a["vz"] + push * math.cos(rad))))
    best = min(range(len(misses)), key=lambda k: misses[k])
    return best if misses[best] <= PAID_MISS else None


def tier(points):
    """The drift boost tier the charge earns (strictly above 30, 60, 90)"""
    return sum(1 for n in (1, 2, 3) if points > TIER_1 * n)


def speed(r):
    return math.hypot(r["vx"], r["vz"])


def reversing(r):
    """Whether the scooter may be in reverse gear: braking while nearly stopped, or moving backwards"""
    if r["brake"] > r["acc"] and speed(r) < REVERSE_SPEED:
        return True
    rad = math.radians(r["heading"])
    return speed(r) > REVERSE_SPEED and r["vx"] * math.sin(rad) + r["vz"] * math.cos(rad) < 0


def kind(clip):
    """The clip's kind, or None. A clip that fits several takes the rarest"""
    any_boost = any(r["boost"] for r in clip)
    any_drift = any(r["drift"] for r in clip)
    if any_boost:
        start = next(k for k, r in enumerate(clip) if r["boost"])
        return "horn_boost" if start <= 15 and not any_drift else None
    found = drifts(clip)
    if any_drift:
        if any(side == 0 for _, _, side in found):
            return None
        for first, last, side in found:
            if last < LENGTH - 1 and last <= 20 and clip[last + 1]["acc"] >= 0.05 and charge(clip, first, last, side) > TIER_1:
                return "drift_boost"
        for first, last, side in found:
            counter = sum(1 for k in range(first, last + 1) if clip[k]["steer"] * side < -COUNTER_STEER)
            if counter >= 3:
                return "drift_counter"
        first, last, side = found[0]
        if last - first >= 9 and all(clip[k]["steer"] * side >= FULL_IN for k in range(first + 1, last + 1)):
            return "drift_in"
        return None
    flat_out = all(r["acc"] >= 0.95 and r["brake"] < 0.05 for r in clip)
    if flat_out and sum(abs(turned(a["heading"], b["heading"])) for a, b in zip(clip, clip[1:])) <= STRAIGHT_TURN:
        return "straight"
    turn = sum(turned(a["heading"], b["heading"]) for a, b in zip(clip, clip[1:]))
    if abs(turn) >= 90:
        return "bend"
    return None


def has_release(clip):
    """Whether a drift ends inside the clip (its drifting flag falls before the last sample)"""
    return any(last < LENGTH - 1 for _, last, _ in drifts(clip))


def options(argv):
    """(folder, bots, out file, clips kept per kind) from the command line"""
    args = list(argv)
    out_path, per_kind = OUT, PER_KIND
    for name in ("--out", "--per-kind"):
        if name in args:
            at = args.index(name)
            value = args[at + 1]
            del args[at:at + 2]
            if name == "--out":
                out_path = value
            else:
                per_kind = int(value)
    bots = "--bots" in args
    args = [a for a in args if a != "--bots"]
    if bots and os.path.abspath(out_path) == os.path.abspath(OUT):
        sys.exit("--bots needs --out <file>: the committed fixture is the person's driving")
    return (args[0] if args else DEFAULT), bots, out_path, per_kind


def main():
    where, bots, out_path, per_kind = options(sys.argv[1:])
    found = {k: [] for k in KINDS}
    measure = {EXTRA: [], MISMATCH: []}
    knocks = releases = 0
    for path in files(where):
        for seat, rows, bad in read_seats(path, bots) or []:
            source = os.path.basename(path) + ("#%d" % seat if bots else "")
            # the fit's clips: one of the kinds, every release matching its charge; a window that fails only on a release
            # still uses up its place, so the fit's clips do not depend on the measurement-only scan below
            i = 0
            while i < len(rows):
                if usable(rows, bad, i, check_releases=False) and kind(rows[i:i + LENGTH]) is not None:
                    release = releases_match(rows[i:i + LENGTH])
                    if release != "knock":
                        if release == "ok":
                            found[kind(rows[i:i + LENGTH])].append((source, rows[i:i + LENGTH]))
                        i += LENGTH  # clips never overlap
                        continue
                i += 1
            # measurement only: every window that releases a drift with no knock at the release, whatever its kind
            i = 0
            while i < len(rows):
                clip = rows[i:i + LENGTH]
                if usable(rows, bad, i, check_releases=False) and has_release(clip):
                    release = releases_match(clip)
                    releases += 1
                    if release == "knock":
                        knocks += 1
                    else:
                        measure[EXTRA if release == "ok" else MISMATCH].append((source, clip))
                    i += LENGTH
                    continue
                i += 1
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    picked = set()
    with open(out_path, "w", newline="\n", encoding="utf-8") as out:
        for k in KINDS:
            pool = found[k]
            # spread the picks evenly through the candidates (they are in file and time order)
            picks = pool if len(pool) <= per_kind else [pool[int(n * len(pool) / per_kind)] for n in range(per_kind)]
            print("%-16s %3d found, %d kept" % (k, len(pool), len(picks)))
            for source, clip in picks:
                picked.add((source, clip[0]["t"]))
                out.write("clip,%s,%s\n" % (k, source))
                for r in clip:
                    out.write(r["raw"] + "\n")
        for k, pool in measure.items():
            kept = [(source, clip) for source, clip in pool if (source, clip[0]["t"]) not in picked]
            print("%-16s %3d found, %d kept (not already a fit clip)" % (k, len(pool), len(kept)))
            for source, clip in kept:
                out.write("clip,%s,%s\n" % (k, source))
                for r in clip:
                    out.write(r["raw"] + "\n")
    print("release windows: %d, of which %d had a knock at a release (left out of everything)" % (releases, knocks))
    print("wrote " + os.path.normpath(out_path))


if __name__ == "__main__":
    main()
