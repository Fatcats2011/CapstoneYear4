"""What became of the packages in botlab runs, and who did what in the timed modes: NEW bots against OLD.

Usage: python tools/botworth.py <label or folder> [more...]   (several runs of one change add up)
Per minute: points from packages' own price, points from doubling (stolen worth banked), worth lost to robberies, worth
in hand at the whistle; what became of each package stolen; and each seat by itself (seats 0 and 1 are thieves on the
bench, 2 the hunter, 3 the courier, unless the personalities were dealt). Timed modes: crown seconds and how long each hold lasted, time
free and catches (Infection), time holding the potato and times out, and chasers' speed and number close to their prey."""
import csv
import glob
import math
import os
import sys
from collections import defaultdict

BENCH = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'BotBench')
PRICES = (55, 65, 80)


def price(points):
    """A delivery's own price, whatever it doubled to (the Mother Lode and the golden order never double)"""
    for base in PRICES:
        for steals in range(17):
            if base << steals in (points, points - 7):
                return base
    return points


def read(path, sums, holds, seats):
    side, rows, events, modes = {}, defaultdict(list), [], []
    mode = '?'
    with open(path, newline='', encoding='utf-8') as f:
        for r in csv.reader(f):
            if not r:
                continue
            if r[0] == 'match':
                mode = r[1]
            elif r[0] == 's':
                seat = int(r[2])
                side[seat] = 'NEW' if r[3] == '0' else 'OLD'
                rows[seat].append((float(r[1]), float(r[4]), float(r[6]), math.hypot(float(r[7]), float(r[8])), r[13] == '1',
                                   int(r[16]), int(r[17]), int(r[18]), float(r[9])))
            elif r[0] == 'e':
                events.append((float(r[1]), r[2], int(r[3])))
            elif r[0] == 'm':
                modes.append((float(r[1]),) + tuple(int(v) for v in r[2:6]))
    for seat, s in rows.items():
        for t in (sums[side[seat]], seats[seat, side[seat]]):
            t['minutes'] += (s[-1][0] - s[0][0]) / 60
            t['score'] += s[-1][5] - s[0][5]
            t['empty s'] += sum(b[0] - a[0] for a, b in zip(s, s[1:]) if not a[6] and b[0] - a[0] < 1)
        for at, kind, who in events:
            seats[seat, side[seat]][kind] += who == seat
        t = sums[side[seat]]
        if mode in ('Standard', 'GoldRush'):
            t['held at whistle'] += s[-1][7]
            t['held seconds'] += sum(b[0] - a[0] for a, b in zip(s, s[1:]) if a[6] and b[0] - a[0] < 1)
            t['horn while holding'] += sum(1 for a, b in zip(s, s[1:]) if b[4] and not a[4] and b[6])
    for at, kind, seat in events:
        if seat not in rows:
            continue
        s, t = rows[seat], sums[side[seat]]
        before = [x for x in s if x[0] < at - 0.02]
        after = [x for x in s if x[0] > at + 0.02]
        if kind == 'delivered' and before and after:
            points = max(x[5] for x in after[:3]) - before[-1][5]
            t['deliveries'] += 1
            t['base points'] += price(points)
            t['doubled points'] += max(0, points - price(points))
        elif kind == 'robbed' and before:
            t['robbed'] += 1
            t['worth lost'] += max(x[7] for x in before[-3:])
        elif kind == 'fell':
            t['falls'] += 1
        elif kind == 'stole':
            t['steals'] += 1
            fate = next(((k, u) for u, k, who in events if who == seat and u > at + 0.01 and k in ('delivered', 'robbed', 'fell')), None)
            t['stolen then ' + (fate[0] if fate else 'held')] += 1
    if modes:
        timed(mode, modes, rows, side, sums, holds)


def timed(mode, modes, rows, side, sums, holds):
    index = {seat: 0 for seat in rows}
    start, last, was = None, None, {}
    for a, b in zip(modes, modes[1:]):
        dt = b[0] - a[0]
        if not 0 < dt < 1:
            continue
        t0, crown, potato, infected, outs = a
        at = {}
        for seat, s in rows.items():
            while index[seat] + 1 < len(s) and s[index[seat] + 1][0] <= t0 + 0.01:
                index[seat] += 1
            at[seat] = s[index[seat]]
        if mode == 'Infection' and infected:
            for seat in rows:
                if infected >> seat & 1:
                    sums[side[seat]]['catches'] += at[seat][5] - was.get(seat, at[seat][5]) >= 50
                was[seat] = at[seat][5]
        holder = crown if mode == 'KingsCrown' else potato if mode == 'HotPotato' else -1
        if holder != last:
            if last in rows and mode == 'KingsCrown':
                holds[side[last]].append(t0 - start)
            start, last = t0, holder
        if mode == 'Infection':
            for seat in rows:
                caught = infected >> seat & 1
                sums[side[seat]]['infected s' if caught else 'free s'] += dt
                if not caught and b[3] >> seat & 1:
                    sums[side[seat]]['caught'] += 1
                if not caught:
                    sums[side[seat]]['fleeing m'] += at[seat][3] * dt
        if mode == 'HotPotato':
            for seat in rows:
                if not outs >> seat & 1:
                    sums[side[seat]]['in s'] += dt
                if not outs >> seat & 1 and b[4] >> seat & 1:
                    sums[side[seat]]['out'] += 1
            if holder in rows:
                sums[side[holder]]['potato s'] += dt
                if b[2] != potato and b[2] >= 0:
                    sums[side[holder]]['passes'] += 1
        if mode == 'KingsCrown' and holder in rows:
            t = sums[side[holder]]
            t['crown s'] += dt
            t['fleeing m'] += at[holder][3] * dt
            hx, hz = at[holder][1], at[holder][2]
            angles = []
            for seat in rows:
                if seat == holder:
                    continue
                d = math.hypot(at[seat][1] - hx, at[seat][2] - hz)
                angles.append(math.degrees(math.atan2(at[seat][1] - hx, at[seat][2] - hz)))
                c = sums[side[seat]]
                c['chasing s'] += dt
                c['chasing within 15 m s'] += dt if d < 15 else 0
                band = '10-30' if 10 <= d < 30 else '30-50' if 30 <= d < 50 else None
                if band:
                    c['chase ' + band + ' s'] += dt
                    c['chase ' + band + ' m'] += at[seat][3] * dt
            if b[1] != crown and b[1] in rows:
                sums[side[b[1]]]['crowns taken'] += 1
            angles.sort()
            if len(angles) == 3:
                gaps = [(angles[(i + 1) % 3] - angles[i]) % 360 for i in range(3)]
                for s in ('NEW', 'OLD'):
                    sums[s]['bunched s'] += dt if max(gaps) >= 300 else 0
                    sums[s]['pack s'] += dt


def main():
    sums, holds, files = defaultdict(lambda: defaultdict(float)), defaultdict(list), 0
    seats = defaultdict(lambda: defaultdict(float))
    for label in sys.argv[1:] or sys.exit(__doc__):
        folder = label if os.path.isdir(label) else os.path.join(BENCH, label)
        for path in sorted(glob.glob(os.path.join(folder, 'match-*.csv'))):
            read(path, sums, holds, seats)
            files += 1
    seats_seen = sorted({seat for seat, _ in seats})
    sides = [s for s in ('OLD', 'NEW') if s in sums]
    print('%d matches%s' % (files, ''.join('%11s' % s for s in sides)))

    def line(name, value):
        print('%-30s' % name + ''.join('%11s' % value(sums[s], s) for s in sides))

    def over(a, b, scale=1.0, form='%.1f'):
        return lambda t, s: form % (scale * t[a] / t[b]) if t[b] else '-'

    line('minutes', lambda t, s: '%.1f' % t['minutes'])
    line('score a minute', over('score', 'minutes'))
    if any(sums[s]['deliveries'] for s in sides):
        for name in ('deliveries', 'base points', 'doubled points', 'steals', 'robbed', 'worth lost', 'held at whistle', 'horn while holding', 'falls'):
            line(name + ' a minute', over(name, 'minutes', 1, '%.2f' if name in ('deliveries', 'steals', 'robbed', 'falls', 'horn while holding') else '%.1f'))
        line('robbed per minute holding', over('robbed', 'held seconds', 60, '%.2f'))
        for fate in ('delivered', 'robbed', 'fell', 'held'):
            line('stolen, then ' + fate, lambda t, s: '%d' % t['stolen then ' + fate])
        line('% of time empty-handed', lambda t, s: '%.0f' % (100 * t['empty s'] / 60 / t['minutes']))
        print('seat   side  score  delivered  stole  robbed  (a minute)')
        for seat in seats_seen:
            for s in sides:
                t = seats[seat, s]
                if t['minutes']:
                    print('%4d %6s %6.0f %10.2f %6.2f %7.2f' % ((seat, s) + tuple(t[k] / t['minutes'] for k in ('score', 'delivered', 'stole', 'robbed'))))
    if any(sums[s]['crown s'] for s in sides):
        line('crown seconds a minute', over('crown s', 'minutes'))
        line('crowns taken a minute', over('crowns taken', 'minutes', 1, '%.2f'))
        line('average hold (s)', lambda t, s: '%.1f' % (sum(holds[s]) / len(holds[s])) if holds[s] else '-')
        line('speed holding', over('fleeing m', 'crown s'))
        line('speed chasing at 30-50 m', over('chase 30-50 m', 'chase 30-50 s'))
        line('speed chasing at 10-30 m', over('chase 10-30 m', 'chase 10-30 s'))
        line('% chasing within 15 m', over('chasing within 15 m s', 'chasing s', 100))
        line('% all three in a 60 deg wedge', over('bunched s', 'pack s', 100))
    if any(sums[s]['free s'] for s in sides):
        line('free seconds', lambda t, s: '%.0f' % t['free s'])
        line('caught per minute free', over('caught', 'free s', 60, '%.2f'))
        line('catches per minute hunting', over('catches', 'infected s', 60, '%.2f'))
        line('speed free', over('fleeing m', 'free s'))
    if any(sums[s]['in s'] for s in sides):
        line('seconds in', lambda t, s: '%.0f' % t['in s'])
        line('times out', lambda t, s: '%d' % t['out'])
        line('seconds holding a pass', over('potato s', 'passes'))


if __name__ == '__main__':
    main()
