"""Plays new bots against old ones in the same matches and compares them.

Usage: python tools/botlab.py <label> <trials> [--games 6] [--at-once 3] [--mode Standard] [--golden] [--base trials]
<trials>: names from BotTrial joined by + (Hills+Line), or all. Half the seats get them (seats 0 and 2 in one game, 1 and 3
in the next, 0 and 3, 1 and 2, so no seat or personality favours a side). --base: trials every seat has.
--everyone: all four seats get the trials (for a look at whole matches; compare with a run of trials "none").
--golden: goes straight to the golden round. Needs a build: python tools/trailer/build.py, with DOA_CAPTURE naming its copy.
Results: ../BotBench/<label>; in the files written there the NEW bots have bot flag 0."""
import concurrent.futures
import csv
import glob
import os
import shutil
import subprocess
import sys
import time

import slots

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, '..'))
GAME = os.path.abspath(os.path.join(PROJECT, '..', os.environ.get('DOA_CAPTURE') or '_doa_capture', 'CapstoneYear4', 'TrailerBuild', 'DeadOnArrival.exe'))
BENCH = os.path.abspath(os.path.join(PROJECT, '..', 'BotBench'))
TRIALS = ['Hills', 'Drift', 'Throttle', 'Line', 'Intercept', 'Golden', 'Guard', 'Choice', 'Modes']
SIDES = ['02', '13', '03', '12', '01', '23']


def take(args, name, fallback=None):
    if name not in args:
        return fallback
    at = args.index(name)
    value = args[at + 1]
    del args[at:at + 2]
    return value


def flag(args, name):
    found = name in args
    if found:
        args.remove(name)
    return found


def names(text):
    if text in (None, '', 'none'):
        return []
    return TRIALS if text == 'all' else text.split('+')


def play(game, label, trials, base, mode, golden, everyone, seconds, port):
    out = os.path.join(BENCH, label)
    raw = os.path.join(out, 'raw%d' % game)
    os.makedirs(raw, exist_ok=True)
    new = '0123' if everyone else SIDES[(game - 1) % len(SIDES)]
    lab = ','.join(['%s=%s' % (t, new) for t in trials if t not in base] + ['%s=0123' % t for t in base]) or 'none'
    args = [GAME, '-trailer', '-multiinstance', '-out', raw, '-name', 'lab', '-logFile', os.path.join(out, 'game%d.log' % game),
            '-novideo', '1', '-matchfolder', raw, '-port', str(port + game), '-seats', '1', '-mode', mode, '-length', 'Short',
            '-golden', '1' if golden else '0', '-goldenonly', '1' if golden else '0', '-seconds', str(seconds),
            '-width', '640', '-height', '360', '-recordmatches', '1', '-botlab', lab, '-botplanner', '1']
    with slots.hold('game', 6):
        started = time.time()
        proc = subprocess.Popen(args)
        try:
            code = proc.wait(timeout=seconds + 300)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait()
            code = 'timed out'
    found = [p for p in glob.glob(os.path.join(raw, 'match-*.csv')) if ('-golden' in p) == golden]
    for path in found:
        with open(path, newline='', encoding='utf-8') as f:
            rows = list(csv.reader(f))
        for row in rows:
            if row and row[0] == 's' and len(row) > 3:
                row[3] = '0' if row[2] in new else '1'
        with open(os.path.join(out, 'match-game%02d%s.csv' % (game, '-golden' if golden else '')), 'w', newline='', encoding='utf-8') as f:
            csv.writer(f, lineterminator='\n').writerows(rows)
    shutil.rmtree(raw, ignore_errors=True)
    print('game %d: new bots in seats %s, exit %s, %d s, %d file(s)' % (game, new, code, time.time() - started, len(found)), flush=True)


def main():
    args = sys.argv[1:]
    games = int(take(args, '--games', 6))
    at_once = int(take(args, '--at-once', 3))
    mode = take(args, '--mode', 'Standard')
    base = names(take(args, '--base'))
    port = int(take(args, '--port', 7900))
    golden = flag(args, '--golden')
    everyone = flag(args, '--everyone')
    seconds = int(take(args, '--seconds', 130 if golden else 300))
    if len(args) != 2:
        sys.exit(__doc__)
    label, trials = args[0], names(args[1])
    out = os.path.join(BENCH, label)
    if os.path.exists(out):
        sys.exit('%s is already there: pick another label' % out)
    os.makedirs(out)
    with concurrent.futures.ThreadPoolExecutor(at_once) as pool:
        for game in range(1, games + 1):
            pool.submit(play, game, label, trials, base, mode, golden, everyone, seconds, port)
            time.sleep(4)
    report = subprocess.run([sys.executable, os.path.join(HERE, 'analyse_matches.py'), out], capture_output=True, text=True).stdout
    report = report.replace('      person', '         NEW').replace('         bot', '         OLD').replace(' person $', ' NEW $').replace(' bot $', ' old $')
    for log in sorted(glob.glob(os.path.join(out, 'game*.log'))):
        with open(log, encoding='utf-8', errors='replace') as f:
            errors = [line.strip() for line in f if 'Exception' in line]
        if errors:
            report += 'ERRORS in %s: %d, first: %s\n' % (os.path.basename(log), len(errors), errors[0])
    with open(os.path.join(out, 'report.txt'), 'w') as f:
        f.write('trials %s, base %s, mode %s, golden %s\n%s' % ('+'.join(trials), '+'.join(base), mode, golden, report))
    print(report)


if __name__ == '__main__':
    main()
