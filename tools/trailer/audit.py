"""Checks the cut for riders crashing or leaving the map: python tools/trailer/audit.py [shot...]
With no names: every shot in edit.py, over the part of it that is shown. Reads the .track.csv files"""
import csv
import glob
import json
import os
import sys

import edit

# seconds of the shot shown before a problem that still counts (what is cut away is fine)
CRASH = 9.0  # m/s lost in a tenth of a second: a wall, not the brakes
BUMP = 2.0  # m/s into a wall, fence or stall, as the recorder logs it


def slow(shot):
    """How fast the shot's own clock runs against the film: slow motion logs in game seconds"""
    for path in glob.glob(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'stages', '*.json')):
        with open(path) as f:
            for staged in json.load(f)['shots']:
                if staged['name'] == shot:
                    return staged.get('slow', 1)
    return 1


def rows(shot):
    seats = {}
    with open(os.path.join(edit.SHOTS, shot + '.track.csv')) as f:
        for r in csv.DictReader(f):
            seats.setdefault(int(r['seat']), []).append((float(r['seconds']), float(r['x']), float(r['y']), float(r['z']), float(r['speed'])))
    return seats


def off_map(x, z):
    """Past the sea wall, or among the houses along the south edge. The golden road is far south of here"""
    return z > -200 and (z > 149 or z < -64 or x < -75 or x > 172 or (z < -54 and -18 < x < 88))


def check(shot, begin, end):
    said = []
    begin, end = begin * slow(shot), end * slow(shot)
    for seat, track in rows(shot).items():
        out = [r for r in track if begin <= r[0] <= end and r[4] > 2 and off_map(r[1], r[3])]  # standing still: parked out of the way
        if out:
            said.append('seat %d off the map from %.2f s at (%.0f, %.0f)' % (seat, out[0][0], out[0][1], out[0][3]))
        for a, b in zip(track, track[6:]):
            if begin <= b[0] <= end and a[4] - b[4] > CRASH * max(1, (b[0] - a[0]) / 0.1):
                said.append('seat %d %.2f s: %.0f -> %.0f m/s at (%.0f, %.0f)' % (seat, b[0], a[4], b[4], b[1], b[3]))
                break
    path = os.path.join(edit.SHOTS, shot + '.events.csv')
    if os.path.exists(path):
        with open(path) as f:
            for line in f:
                parts = line.strip().split(',')
                if 'water' in line and begin <= float(parts[0]) <= end + 0.6:
                    said.append('seat %s in the water at %s s' % (parts[2], parts[0]))
                elif parts[1] == 'wall' and begin <= float(parts[0]) <= end and float(parts[4].split()[0]) > BUMP:
                    said.append('WALL seat %s at %s: %s' % (parts[2], parts[0], parts[4]))
                elif ('teal' in line or 'Taken' in line or 'Passed' in line) and begin <= float(parts[0]) <= end:
                    said.append('[%s %s<-%s at %s]' % (parts[1], parts[2], parts[3], parts[0]))
    return said


def main():
    if sys.argv[1:]:
        shown = [(shot, 0, 3) for shot in sys.argv[1:]]
    else:
        ends = [cut[0] for cut in edit.CUTS[1:]] + [edit.CARD]
        shown = [(cut[1], cut[2], cut[2] + end - cut[0]) for cut, end in zip(edit.CUTS, ends)]
    for shot, begin, end in shown:
        print('%-14s %.2f-%.2f  %s' % (shot, begin, end, '; '.join(check(shot, begin, end))))


if __name__ == '__main__':
    main()
