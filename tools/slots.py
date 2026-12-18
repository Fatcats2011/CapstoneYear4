"""Keeps heavy work from piling up when several agents share this PC: waits for a free slot of a kind, then runs.
Usage: python tools/slots.py <kind> <how many> -- <command...>   or  with slots.hold('game', 6): ..."""
import contextlib
import msvcrt
import os
import subprocess
import sys
import time

FOLDER = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'BotBench', '.slots'))


@contextlib.contextmanager
def hold(kind, count):
    os.makedirs(FOLDER, exist_ok=True)
    while True:
        for slot in range(count):
            f = open(os.path.join(FOLDER, '%s%d' % (kind, slot)), 'a+')
            f.seek(0)
            try:
                msvcrt.locking(f.fileno(), msvcrt.LK_NBLCK, 1)  # let go by Windows if the process dies
            except OSError:
                f.close()
                continue
            try:
                yield
            finally:
                f.seek(0)
                msvcrt.locking(f.fileno(), msvcrt.LK_UNLCK, 1)
                f.close()
            return
        time.sleep(2)


if __name__ == '__main__':
    at = sys.argv.index('--')
    with hold(sys.argv[1], int(sys.argv[2])):
        sys.exit(subprocess.call(sys.argv[at + 1:]))
