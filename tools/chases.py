"""How bots chase, from a bot bench's matches (tools/botlab.py): needs the recorder's "c" rows (who chases whom).

    python tools/chases.py <label or folder> [more labels]

A chase is one seat going for one victim, with gaps under a second. It ends in a steal when that seat steals during it or
within 1.5 s of its end. A strike is a horn press within 45 m of the victim while chasing."""
import csv
import glob
import math
import os
import sys
from collections import defaultdict

BENCH = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'BotBench'))


def load(path):
    seats, chases, stole = defaultdict(list), defaultdict(list), defaultdict(list)
    for row in csv.reader(open(path, newline='', encoding='utf-8')):
        if not row:
            continue
        if row[0] == 's':
            seats[int(row[2])].append((float(row[1]), float(row[4]), float(row[6]), math.hypot(float(row[7]), float(row[8])),
                                       float(row[11]), float(row[12]), row[13] == '1', row[3]))
        elif row[0] == 'c':
            chases[int(row[2])].append((float(row[1]), int(row[3])))
        elif row[0] == 'e' and row[2] == 'stole':
            stole[int(row[3])].append(float(row[1]))
    return seats, chases, stole


def study(path, totals):
    seats, chases, stole = load(path)
    at = {s: {r[0]: r for r in rows} for s, rows in seats.items()}
    for seat, rows in seats.items():
        t = totals['NEW' if rows[0][7] == '0' else 'OLD']
        t['minutes'] += (rows[-1][0] - rows[0][0]) / 60
        runs = []
        for time, victim in chases[seat]:
            if runs and runs[-1][0] == victim and time - runs[-1][2] < 1:
                runs[-1][2] = time
                runs[-1][3].append(time)
            else:
                runs.append([victim, time, time, [time]])
        for victim, start, end, times in runs:
            t['chases'] += 1
            t['chase_seconds'] += end - start
            t['steals'] += any(start <= s <= end + 1.5 for s in stole[seat])
            nearest = 1e9
            boosting = False
            for time in times:
                me, it = at[seat].get(time), at.get(victim, {}).get(time)
                if me is None or it is None:
                    continue
                d = math.hypot(me[1] - it[1], me[2] - it[2])
                nearest = min(nearest, d)
                for band, low, high in (('30-60', 30, 60), ('15-30', 15, 30), ('0-15', 0, 15)):
                    if low <= d < high:
                        t['n' + band] += 1
                        t['v' + band] += me[3]
                        t['coast' + band] += me[4] < .1 and not me[6]
                if me[6] and not boosting and d < 45:
                    t['strikes'] += 1
                    t['strike_hits'] += any(0 <= s - time < 1.8 for s in stole[seat])
                boosting = me[6]
            t['near12'] += nearest < 12
        t['all_steals'] += len(stole[seat])


def main():
    for label in sys.argv[1:]:
        folder = label if os.path.isdir(label) else os.path.join(BENCH, label)
        totals = defaultdict(lambda: defaultdict(float))
        for path in sorted(glob.glob(os.path.join(folder, 'match-*.csv'))):
            study(path, totals)
        kinds = [k for k in ('OLD', 'NEW') if k in totals]
        print('%s\n%-34s%s' % (label, '', ''.join('%10s' % k for k in kinds)))

        def line(name, value, form='%.1f'):
            print('%-34s%s' % (name, ''.join('%10s' % (form % value(totals[k])) for k in kinds)))
        line('chases per minute', lambda t: t['chases'] / t['minutes'])
        line('% of time chasing', lambda t: 100 * t['chase_seconds'] / 60 / t['minutes'])
        line('% of chases ending in a steal', lambda t: 100 * t['steals'] / max(t['chases'], 1))
        line('steals per minute of chasing', lambda t: 60 * t['steals'] / max(t['chase_seconds'], 1), '%.2f')
        line('steals per minute', lambda t: t['all_steals'] / t['minutes'], '%.2f')
        line('% of chases getting within 12 m', lambda t: 100 * t['near12'] / max(t['chases'], 1))
        for band in ('30-60', '15-30', '0-15'):
            line('speed %s m away' % band, lambda t: t['v' + band] / max(t['n' + band], 1))
            line('%% coasting %s m away' % band, lambda t: 100 * t['coast' + band] / max(t['n' + band], 1), '%.0f')
        line('strikes per minute', lambda t: t['strikes'] / t['minutes'], '%.2f')
        line('% of strikes that steal', lambda t: 100 * t['strike_hits'] / max(t['strikes'], 1), '%.0f')
        line('counted: chases', lambda t: t['chases'], '%d')
        line('counted: strikes', lambda t: t['strikes'], '%d')


if __name__ == '__main__':
    main()
