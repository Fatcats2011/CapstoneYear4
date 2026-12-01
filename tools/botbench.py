"""The bot bench: plays all-bot Standard matches on the main map and reports how the bots drove, to tune them against.

    python tools/botbench.py <label> [--runs N] [--no-build]

Builds the private capture copy (tools/trailer/build.py; --no-build reuses the last build), launches the `botbench` take of
tools/trailer/takes.json N times (default 3, about 5 minutes each with loading), and moves each run's match CSV into
../BotBench/<label>/. Then prints tools/analyse_matches.py's bot column against the user's numbers. Every seat is a bot:
the filmed seat has a BotDriver put on it, and the others are CPU rivals. Needs ffmpeg and an NVIDIA GPU like the trailer
tools (the take records a small video, which is thrown away). Nothing is built or launched while another build is running.

Only files this bench's own runs created are moved out of the game's matches folder: your own recordings stay there.
"""
import glob
import os
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, '..'))
MATCHES = os.path.expandvars(r'%USERPROFILE%\AppData\LocalLow\The Boo Crew\Dead on Arrival\matches')
BENCH = os.path.abspath(os.path.join(PROJECT, '..', 'BotBench'))
TAKE = 'botbench'


def matches():
    return set(glob.glob(os.path.join(MATCHES, 'match-*.csv')))


def main():
    args = sys.argv[1:]
    runs = 3
    if '--runs' in args:
        at = args.index('--runs')
        runs = int(args[at + 1])
        del args[at:at + 2]
    build = '--no-build' not in args
    args = [a for a in args if a != '--no-build']
    if len(args) != 1 or args[0].startswith('-'):
        sys.exit(__doc__)
    label = args[0]
    out = os.path.join(BENCH, label)
    os.makedirs(out, exist_ok=True)

    if build:
        code = subprocess.call([sys.executable, os.path.join(HERE, 'trailer', 'build.py')])
        if code != 0:
            sys.exit('build failed (exit %d): see ../_doa_capture/CapstoneYear4/build.log' % code)

    # The take's video goes to a scratch folder and is deleted: only the recorded matches are wanted
    scratch = tempfile.mkdtemp(prefix='botbench-')
    os.environ['DOA_TRAILER_OUT'] = scratch
    sys.path.insert(0, os.path.join(HERE, 'trailer'))
    import record

    kept = 0
    try:
        for run in range(1, runs + 1):
            before = matches()
            ok = record.record(TAKE, record.TAKES[TAKE])
            made = sorted(matches() - before)
            if not ok:
                print('run %d: the take did not finish cleanly' % run, flush=True)
            for path in made:
                name = 'match-run%d-%s' % (run, os.path.basename(path)[len('match-'):])
                shutil.move(path, os.path.join(out, name))
                kept += 1
                print('run %d: %s' % (run, name), flush=True)
            if not made:
                print('run %d: no match file written' % run, flush=True)
    finally:
        shutil.rmtree(scratch, ignore_errors=True)

    if kept == 0:
        sys.exit('no matches recorded')
    print(flush=True)
    subprocess.call([sys.executable, os.path.join(HERE, 'analyse_matches.py'), out, '--bots-only'])


if __name__ == '__main__':
    main()
