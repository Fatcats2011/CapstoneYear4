"""The bot bench: plays all-bot Standard matches on the main map and reports how the bots drove, to tune them against.

    python tools/botbench.py <label> [--runs N] [--no-build] [--planner 0|1] [--strength S] [--mode M] [--dump]

--planner 0 drives the bots by the old steering block instead of the look-ahead planner (default 1); --strength sets every
bot's planner strength, 0 to 1 (default 1, what the game uses). Both reach the game as -botplanner / -botstrength.
--mode plays another game mode (GoldRush, KingsCrown...; default Standard).
--dump has every bot write the plans around its drifts to <label>/plandump-run<N>.txt (-botplandump: BotPlanDump; slower).
Builds the private capture copy (tools/trailer/build.py; --no-build reuses the last build), launches the `botbench` take of
tools/trailer/takes.json N times (default 3, about 5 minutes each with loading), and moves each run's match CSV into
../BotBench/<label>/. Then prints tools/analyse_matches.py's bot column against the user's numbers. Every seat is a bot:
the filmed seat has a BotDriver put on it, and the others are CPU rivals. Needs ffmpeg and an NVIDIA GPU like the trailer
tools (the take records a small video, which is thrown away).
Only files that are provably the bench's own are moved out of the game's matches folder: a new file counts only when every
seat in it is a bot (a file with a person seat is someone's own play and stays where it is, with a note). A run that did not
finish cleanly has its file put in <label>/failed/, outside the analysis. Each run's game log is kept as <label>/run<N>.log
(the bots' end-of-round lines: how much the planner drove and what it cost).
"""
import csv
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


def all_bots(path):
    """Whether every scooter sample in a match file is a bot's (column 3 of its s lines). A person's own recording has a
    person seat. A file with no samples is not provably the bench's"""
    seen = False
    try:
        with open(path, newline='', encoding='utf-8') as f:
            for row in csv.reader(f):
                if row and row[0] == 's':
                    seen = True
                    if len(row) < 4 or row[3] != '1':
                        return False
    except (OSError, UnicodeDecodeError):
        return False
    return seen


def collect(made, run, ok, out):
    """Moves a run's new match files that are provably the bench's own into out (or out/failed when the run did not finish
    cleanly) and leaves the rest. Returns how many files count toward the analysis"""
    kept = 0
    for path in made:
        if not all_bots(path):
            print('run %d: left %s where it is (not provably the bench: a person seat, or no samples)' % (run, os.path.basename(path)), flush=True)
            continue
        name = 'match-run%d-%s' % (run, os.path.basename(path)[len('match-'):])
        if ok:
            shutil.move(path, os.path.join(out, name))
            kept += 1
            print('run %d: %s' % (run, name), flush=True)
        else:
            os.makedirs(os.path.join(out, 'failed'), exist_ok=True)
            shutil.move(path, os.path.join(out, 'failed', name))
            print('run %d: did not finish cleanly, %s set aside in failed/ and left out of the analysis' % (run, name), flush=True)
    if not made:
        print('run %d: no match file written' % run, flush=True)
    return kept


def take_options(planner, strength, mode=None):
    """The botbench take's options with the bot switches set (record.py passes each key as -key value)"""
    sys.path.insert(0, os.path.join(HERE, 'trailer'))
    import record
    options = dict(record.TAKES[TAKE])
    options['botplanner'] = planner
    options['botstrength'] = strength
    if mode:
        options['mode'] = mode
    return options


def parse(argv):
    """Reads the command line: (label, runs, build, planner, strength, mode, dump); exits with the usage on a bad one"""
    args = list(argv)
    dump = '--dump' in args
    args = [a for a in args if a != '--dump']
    runs, planner, strength, mode = 3, 1, 1.0, None
    try:
        if '--mode' in args:
            at = args.index('--mode')
            mode = args[at + 1]
            del args[at:at + 2]
        if '--runs' in args:
            at = args.index('--runs')
            runs = int(args[at + 1])
            del args[at:at + 2]
        if '--planner' in args:
            at = args.index('--planner')
            planner = int(args[at + 1])
            del args[at:at + 2]
            if planner not in (0, 1):
                raise ValueError
        if '--strength' in args:
            at = args.index('--strength')
            strength = float(args[at + 1])
            del args[at:at + 2]
            if not 0.0 <= strength <= 1.0:
                raise ValueError
    except (IndexError, ValueError):
        sys.exit(__doc__)
    build = '--no-build' not in args
    args = [a for a in args if a != '--no-build']
    if len(args) != 1 or args[0].startswith('-'):
        sys.exit(__doc__)
    return args[0], runs, build, planner, strength, mode, dump


def main():
    label, runs, build, planner, strength, mode, dump = parse(sys.argv[1:])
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
    options = take_options(planner, strength, mode)
    print('bots: planner %d, strength %g, mode %s' % (planner, strength, options['mode']), flush=True)

    kept = 0
    try:
        for run in range(1, runs + 1):
            before = matches()
            if dump:
                options['botplandump'] = os.path.join(out, 'plandump-run%d.txt' % run)
            ok = record.record(TAKE, options)
            log = os.path.join(scratch, TAKE + '.log')
            if os.path.exists(log):
                shutil.copy(log, os.path.join(out, 'run%d.log' % run))
            made = sorted(matches() - before)
            if not ok:
                print('run %d: the take did not finish cleanly' % run, flush=True)
            kept += collect(made, run, ok, out)
    finally:
        shutil.rmtree(scratch, ignore_errors=True)

    if kept == 0:
        sys.exit('no matches recorded')
    print(flush=True)
    subprocess.call([sys.executable, os.path.join(HERE, 'analyse_matches.py'), out, '--bots-only'])


if __name__ == '__main__':
    main()
