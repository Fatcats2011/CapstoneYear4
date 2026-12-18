"""Records staged trailer shots (TrailerStage.cs) with the private build (tools/trailer/build.py).
Usage: python tools/trailer/stage.py stages/<file>.json [shot names...]
A stage file: {"take": {options as in takes.json, plus goldenstage}, "common": {fields every shot shares}, "shots": [...]}.
A field left out gets the default below. Each shot becomes <name>.mp4 with the game's sound (no music), next to its
.events.csv (what happened when) and .track.csv (where everyone was). Output: ../GameplayTrailer/footage"""
import copy
import json
import os
import shutil
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, '..', '..'))
GAME = os.path.abspath(os.path.join(PROJECT, '..', os.environ.get('DOA_CAPTURE') or '_doa_capture', 'CapstoneYear4', 'TrailerBuild', 'DeadOnArrival.exe'))
OUT = os.environ.get('DOA_TRAILER_OUT') or os.path.abspath(os.path.join(PROJECT, '..', 'GameplayTrailer', 'footage'))

SHOT = dict(name='', survey=False, seconds=5, pre=1.5, bots=False, spawn=False, keep=False, clock=95, slow=0, hud=True, ring=False, markers=False, hide=[],
            actors=[], camera={}, orders=[], lode=-1, results=False, mode=False, crown=-1, potato=-1, crownx=0, crowny=0, crownz=0, fuse=0, infected=[], lobby=False, ending=False)
ACTOR = dict(seat=0, x=0, y=0, z=0, yaw=0, speed=0, max=0, path=[], loop=False, bot=False, hold=[], steals=0, colour=-1, hat=-1,
             score=-1, cues=[])
CUE = dict(t=0, act='', v=0, length=0, seat=-1, name='')
CAMERA = dict(type='player', seat=0, lookseat=-1, to=[], look=[0, 0, 0], fov=50, fov2=0, ease=0.12)
CAMERA['from'] = []

LOBBY = [(4, 6), (3, 2), (2, 1)]  # blue with a top hat, orange with a cap, green with sunglasses


def fill(defaults, given, where):
    unknown = [key for key in given if key not in defaults and key != 'note']
    if unknown:
        sys.exit('%s: unknown %s' % (where, unknown))
    full = copy.deepcopy(defaults)
    full.update({key: value for key, value in given.items() if key != 'note'})
    return full


def expand(stage, names):
    shots = []
    for given in stage['shots']:
        if names and given['name'] not in names:
            continue
        shot = fill(SHOT, {**stage.get('common', {}), **given}, given['name'])
        shot['camera'] = fill(CAMERA, shot['camera'], given['name'])
        actors = []
        for given_actor in shot['actors']:
            actor = fill(ACTOR, {**stage.get('cast', {}).get(str(given_actor.get('seat', 0)), {}), **given_actor}, given['name'])
            actor['hold'] = [str(held) for held in actor['hold']]
            actor['cues'] = sorted((fill(CUE, cue, given['name']) for cue in actor['cues']), key=lambda cue: cue['t'])
            actors.append(actor)
        shot['actors'] = actors
        shots.append(shot)
    return {'shots': shots}


def finish(name):
    """Puts the shot's sound in with its picture"""
    base = os.path.join(OUT, name)
    if not os.path.exists(base + '.video.mp4'):
        return False
    with open(base + '.audio.txt') as f:
        rate, channels = f.read().split()
    subprocess.check_call(['ffmpeg', '-y', '-hide_banner', '-loglevel', 'error', '-i', base + '.video.mp4', '-f', 'f32le', '-ar', rate,
                           '-ac', channels, '-i', base + '.f32le', '-map', '0:v', '-map', '1:a', '-c:v', 'copy', '-c:a', 'pcm_s16le',
                           base + '.mov'])
    for part in ('.video.mp4', '.f32le', '.audio.txt'):
        os.remove(base + part)
    return True


def main():
    path = sys.argv[1]
    if not os.path.exists(path):
        path = os.path.join(HERE, path)
    with open(path) as f:
        stage = json.load(f)
    os.makedirs(OUT, exist_ok=True)
    expanded = expand(stage, sys.argv[2:])
    if not expanded['shots']:
        sys.exit('no such shots')
    name = os.path.splitext(os.path.basename(path))[0]
    ready = os.path.join(OUT, name + '.expanded.json')
    with open(ready, 'w') as f:
        json.dump(expanded, f)
    options = {'seats': 1, 'mode': 'Standard', 'golden': 1, 'width': 1920, 'height': 1080, 'qp': 12, **stage.get('take', {})}
    log = os.path.join(OUT, name + '.log')
    args = [GAME, '-trailer', '-multiinstance', '-out', OUT, '-name', name, '-stage', ready, '-ffmpeg', shutil.which('ffmpeg'), '-logFile', log]
    # Borderless: a window with a frame as big as the screen is cut to fit it, and the picture is then the wrong shape
    args += ['-popupwindow', '-screen-fullscreen', '0', '-screen-width', str(options['width']), '-screen-height', str(options['height'])]
    for key, value in options.items():
        args += ['-' + key, str(value)]
    started = time.time()
    game = subprocess.Popen(args)
    # The online lobby: three more copies of the game join it (colour, hat), and are stopped again below
    joined = []
    for number, (colour, hat) in enumerate(LOBBY if options.get('lobby') else []):
        time.sleep(12 if number == 0 else 4)
        joined.append(subprocess.Popen([GAME, '-trailer', '-multiinstance', '-joinlobby', '1', '-colour', str(colour), '-hat', str(hat), '-out', OUT,
                                        '-logFile', os.path.join(OUT, 'join%d.log' % number), '-popupwindow', '-screen-fullscreen', '0',
                                        '-width', '320', '-height', '180', '-screen-width', '320', '-screen-height', '180']))
    try:
        game.wait(timeout=60 * 30)
    except subprocess.TimeoutExpired:
        game.kill()
        print('TIMED OUT')
    finally:
        for other in joined:
            other.kill()
    print('game exit', game.returncode, 'took', int(time.time() - started), 's')
    with open(log, encoding='utf-8', errors='replace') as f:
        for line in f:
            if line.startswith(('STAGE', 'TRAILER')) or 'Exception' in line:
                print(line.rstrip()[:200])
    for shot in expanded['shots']:
        if not shot['survey']:
            done = finish(shot['name'])
            events = os.path.join(OUT, shot['name'] + '.events.csv')
            print(shot['name'], 'ok' if done else 'MISSING')
            if os.path.exists(events):
                with open(events) as f:
                    print('   ' + ' | '.join(f.read().split()[1:]))


if __name__ == '__main__':
    main()
