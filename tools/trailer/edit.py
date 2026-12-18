"""Cuts the gameplay trailer from the staged shots (stage.py): python tools/trailer/edit.py [--draft]
Every picture is the running game; only the words, the logo and the end card are laid on top. Cuts sit on the music's beats.
In: ../GameplayTrailer/footage/*.mov. Out: ../GameplayTrailer/DoA_Gameplay_Trailer.mp4 (1920x1080, 60 fps) and a small copy"""
import os
import subprocess
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, '..', '..'))
HOME = os.path.abspath(os.path.join(PROJECT, '..', 'GameplayTrailer'))
SHOTS = os.path.join(HOME, 'footage')
MUSIC = os.path.join(PROJECT, 'Assets', 'Audio', 'Music')
FONT = os.path.join(PROJECT, 'Assets', 'Fonts', 'jcandlestick.ttf')
LOGO = os.path.join(HERE, 'logo.png')
DRAFT = '--draft' in sys.argv
W, H = (960, 540) if DRAFT else (1920, 1080)
FPS, RATE = 60, 48000
CALL = 'WISHLIST ON STEAM'  # 'BUY NOW ON STEAM' once it is on sale

# The main theme's big drop (22.865 s in) lands on DROP; the final theme takes over on SWITCH, and its last hit brings in CALL
BEAT, DROP, THEME_DROP = 0.69767, 5 * 0.69767, 22.865
BEAT2, FINAL_GO, FINAL_CUT = 0.64171, 131.56, 148.30
# The final theme comes in quietly under the golden round's fly-over and opens up on the countdown's GO!, LEAD beats later
LEAD = 5
FINAL_IN = FINAL_GO - LEAD * BEAT2

# Before the drop: (from, shot, seconds into the shot, the game sound's level)
OPENING = [
    (0.0, 'hook', 0.80, 1.2),
    (0.95, 'hook_slow2', 1.95, 1.2),
    (2.15, 'open_player', 0.38, 1.1),
]
# From the drop on, one after the other: (beats, shot, seconds into the shot, the game sound's level)
BODY = [
    (3, 'open_exit', 2.55, 1.2),
    (2, 'chase', 0.00, 1.0),
    (2, 'job_pickup', 0.30, 1.0),
    (2, 'job_drift', 1.55, 1.0),
    (2, 'job_deliver2', 0.10, 1.0),
    (2, 'smug', 2.70, 1.0),
    (2, 'smug_wide', 0.72, 1.2),
    (2, 'steal_p1', 0.75, 1.1),
    (1, 'chain2', 0.62, 1.1),
    (1, 'chain3', 0.30, 1.1),
    (2, 'steal_p5', 0.30, 1.1),
    (2, 'steal_p3', 0.22, 1.1),
    (2, 'clash', 0.15, 1.1),
    (2, 'line_a', 0.20, 1.0),
    (2, 'line_b', 0.20, 1.0),
    (2, 'pack', 2.40, 1.0),
    (2, 'gr_grab', 0.50, 1.0),
    (2, 'gr_front', 0.40, 1.0),
    (2, 'gr_cash', 1.10, 1.0),
    (2, 'kc_front', 0.40, 1.0),
    (2, 'kc_player', 0.12, 1.0),
    (2, 'kc_front2', 0.50, 1.0),
    (2, 'in_wall', 2.22, 1.1),
    (2, 'in_player', 0.45, 1.1),
    (3, 'in_front', 0.45, 1.0),
    (2, 'hp_pass', 0.45, 1.0),
    (2, 'hp_skit', 0.10, 1.0),
    (2, 'hp_boom', 1.30, 1.1),
    (2, 'lg_jump_side', 0.40, 1.0),
    (2, 'sp_north', 0.00, 1.0),
    (3, 'split_a', 0.30, 1.0),
    (3, 'split_b', 0.33, 1.0),
    (3, 'lobby_clean', 0.15, 1.0),
    (2, 'lobby_close', 1.45, 1.0),
    (2, 'dock_race', 0.00, 1.0),
    (2, 'cpu_player', 0.00, 1.0),
    (2, 'cpu_street', 0.00, 1.0),
]
FINALE = [
    (3, 'golden_intro', 2.98, 0.7),
    (3, 'golden_count', 11.35 - 2 * BEAT2, 0.9),  # GO! 11.35 s in, on FINAL_GO
    (1, 'go_line', 1.30, 1.0),
    (2, 'go_front', 0.00, 1.0),
    (2, 'go_steal', 0.02, 1.0),
    (2, 'go_jump', 0.00, 1.0),
    (2, 'go_jump_side', 0.60, 1.0),
    (2, 'go_street', 0.40, 1.0),
    (2, 'go_deliver', 0.00, 1.1),
    (3, 'podium', 3.40, 0.8),
    (3, 'podium_close', 0.95, 0.8),
]
SWITCH = DROP + sum(cut[0] for cut in BODY) * BEAT
CARD = SWITCH + sum(cut[0] for cut in FINALE) * BEAT2
END = SWITCH + FINAL_CUT - FINAL_IN + 1.6


def lined_up():
    cuts = list(OPENING)
    for start, beat, part in ((DROP, BEAT, BODY), (SWITCH, BEAT2, FINALE)):
        at = 0
        for beats, shot, source, level in part:
            cuts.append((start + at * beat, shot, source, level))
            at += beats
    return cuts


CUTS = lined_up()


def at(shot, turn=0):
    """When a shot comes on (its turn-th time)"""
    return [cut[0] for cut in CUTS if cut[1] == shot][turn]


MINT, GOLD, CROWN, SICK, CURSED, ICE = (44, 217, 154), (255, 176, 0), (255, 224, 70), (190, 240, 255), (255, 70, 200), (90, 190, 255)
# (from, to, words, height on the screen 0..1, size[, colour of the edge and glow[, colour of the letters]])
WORDS = [
    (2.45, DROP + BEAT * 1.4, 'BOOST THROUGH WALLS', 0.86, 1.1),
    (at('job_pickup'), at('job_drift'), 'GRAB THE ORDER', 0.17, 1.0),
    (at('job_drift'), at('job_deliver2'), 'DRIFT FOR SPEED', 0.17, 1.0),
    (at('job_deliver2'), at('smug'), 'DELIVER. GET PAID.', 0.17, 1.0),
    (at('smug') + BEAT * 0.5, at('smug_wide'), 'OR...', 0.84, 1.0),
    (at('smug_wide') + BEAT * 0.5, at('chain2'), 'STEAL EVERYTHING', 0.84, 1.2),
    (at('chain2'), at('steal_p3'), 'EVERY STEAL DOUBLES ITS WORTH', 0.86, 0.8),
    (at('clash'), at('line_a'), 'BOOST BACK TO BLOCK', 0.86, 1.0),
    (at('line_a'), at('pack'), 'DRESS UP YOUR GHOST', 0.86, 1.1),
    (at('pack'), at('gr_grab'), '5 GAME MODES', 0.83, 1.75),
    (at('split_a'), at('lobby_clean'), '4-PLAYER SPLIT-SCREEN', 0.5, 0.95),
    (at('lobby_clean'), at('dock_race'), 'ONLINE MULTIPLAYER', 0.92, 1.1),
    (at('dock_race'), SWITCH, 'OR VS CPU RIVALS', 0.15, 1.1),
    (at('golden_intro') + BEAT2 * 0.5, at('golden_count'), 'ONE GOLDEN ORDER', 0.84, 1.3),
    (at('go_jump'), at('go_street'), 'HOLD IT. GET RICH.', 0.86, 1.1),
]
# A mode's card: what it is, its name, and how it is played
MODES = [
    (at('gr_grab'), at('kc_front'), 'GAME MODE', 'GOLD RUSH', 'HAUL THE GIANT GOLD HOME', GOLD),
    (at('kc_front'), at('in_wall'), 'GAME MODE', 'KINGS CROWN', 'HOLD THE CROWN THE LONGEST', CROWN),
    (at('in_wall'), at('hp_pass'), 'GAME MODE', 'INFECTION', "ONE HIT AND YOU'RE INFECTED", SICK),
    (at('hp_pass'), at('lg_jump_side'), 'GAME MODE', 'HOT POTATO', 'PASS IT ON BEFORE IT BLOWS', CURSED),
    (at('lg_jump_side'), at('sp_north'), 'CHANGE THE RULES', 'LOW GRAVITY', None, ICE),
    (at('sp_north'), at('split_a'), 'CHANGE THE RULES', 'DOUBLE SPEED', None, ICE),
]
for begin, end, tag, name, rule, colour in MODES:
    WORDS += [(begin, end, tag, 0.085, 0.55, colour), (begin, end, name, 0.195, 1.35, colour, colour)]
    if rule:
        WORDS.append((begin + BEAT * 1.5, end, rule, 0.90, 0.58, colour))
FLASHES = [DROP, at('pack'), CARD] + [mode[0] for mode in MODES[:5]]
DIP = (SWITCH - 0.28, SWITCH, SWITCH + 0.5)  # down to dark and up again, into the golden round
LOGO_AT = (DROP + BEAT * 1.4, at('job_pickup'))


def frames(seconds):
    return int(round(seconds * FPS))


def read(shot, start, count):
    """The shot's pictures, one at a time; the last one again if the shot is short (and a warning)"""
    size = W * H * 3
    pipe = subprocess.Popen(['ffmpeg', '-v', 'error', '-ss', '%.4f' % start, '-i', os.path.join(SHOTS, shot + '.mov'), '-frames:v', str(count),
                             '-vf', 'scale=%d:%d:flags=lanczos' % (W, H), '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-'], stdout=subprocess.PIPE)
    picture = None
    for i in range(count):
        data = pipe.stdout.read(size)
        if len(data) == size:
            picture = np.frombuffer(data, np.uint8).reshape(H, W, 3)
        else:
            print('SHORT', shot, 'at', i, 'of', count)
            for _ in range(i, count):
                yield picture
            break
        yield picture
    pipe.kill()


def plate(words, size, glow=MINT, letters=(245, 245, 245)):
    """The words as the logo is drawn: white letters, a dark edge, a green glow"""
    font = ImageFont.truetype(FONT, int(H * 0.105 * size))
    box = font.getbbox(words)
    pad = int(H * 0.07)
    shape = (box[2] - box[0] + pad * 2, box[3] - box[1] + pad * 2)
    at = (pad - box[0], pad - box[1])

    def edge(width):
        mask = Image.new('L', shape, 0)
        ImageDraw.Draw(mask).text(at, words, font=font, fill=255, stroke_width=int(H * width), stroke_fill=255)
        return mask
    art = Image.new('RGBA', shape, glow + (0,))
    art.putalpha(edge(0.017).filter(ImageFilter.GaussianBlur(H * 0.011)).point(lambda v: int(v * 0.9)))
    for width, colour in ((0.0135, glow), (0.0095, (4, 6, 46)), (0, letters)):
        art.paste(Image.new('RGBA', shape, colour + (255,)), (0, 0), edge(width))
    return art


def lay(picture, art, centre, scale, alpha):
    """art over picture, in place"""
    if alpha <= 0:
        return
    if abs(scale - 1) > 0.002:
        art = art.resize((max(1, int(art.width * scale)), max(1, int(art.height * scale))), Image.BICUBIC)
    x, y = int(centre[0] * W - art.width / 2), int(centre[1] * H - art.height / 2)
    x0, y0, x1, y1 = max(x, 0), max(y, 0), min(x + art.width, W), min(y + art.height, H)
    piece = np.asarray(art, np.float32)[y0 - y:y1 - y, x0 - x:x1 - x]
    cover = piece[..., 3:] / 255 * alpha
    under = picture[y0:y1, x0:x1]
    under[:] = (under * (1 - cover) + piece[..., :3] * cover).astype(np.uint8)


def pop(age, left, fall=0.45):
    """In with a slam, out with a fade: (scale, alpha)"""
    t = min(1, age / 0.16)
    scale = 1 + fall * (1 - t) ** 3 + 0.012 * max(0, age - 0.16)
    return scale, min(1, age / 0.06 + 0.2) * min(1, max(0, left / 0.1))


def logo(width):
    art = Image.open(LOGO).convert('RGBA')
    return art.resize((int(W * width), int(W * width * art.height / art.width)), Image.LANCZOS)


def picture():
    cards = [(card[0], card[1], plate(card[2], *card[4:]), card[3]) for card in WORDS]
    title, last, call = logo(0.50), logo(0.56), plate(CALL, 0.95)
    out = os.path.join(HOME, 'picture.mp4')
    encoder = subprocess.Popen(['ffmpeg', '-y', '-v', 'error', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', '%dx%d' % (W, H), '-r', str(FPS), '-i', '-',
                                '-vf', 'scale=out_color_matrix=bt709:out_range=tv', '-c:v', 'libx264', '-preset', 'veryfast' if DRAFT else 'slow',
                                '-crf', '23' if DRAFT else '15', '-maxrate', '45M', '-bufsize', '60M', '-pix_fmt', 'yuv420p', '-profile:v', 'high',
                                '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', '-color_range', 'tv', out], stdin=subprocess.PIPE)
    starts = [frames(cut[0]) for cut in CUTS] + [frames(CARD)]
    n, held = 0, None
    for cut, first, end in zip(CUTS, starts, starts[1:]):
        for shown in read(cut[1], cut[2], end - first):
            now = n / FPS
            shown = shown.copy()
            for a, b, art, y in cards:
                if a <= now < b:
                    scale, alpha = pop(now - a, b - now)
                    lay(shown, art, (0.5, y), scale, alpha)
            if LOGO_AT[0] <= now < LOGO_AT[1]:
                scale, alpha = pop(now - LOGO_AT[0], LOGO_AT[1] - now, 0.8)
                shown[:] = (shown * (1 - 0.45 * alpha)).astype(np.uint8)
                lay(shown, title, (0.5, 0.5), scale, alpha)
            flash(shown, now)
            if DIP[0] < now < DIP[2]:
                light = (DIP[1] - now) / (DIP[1] - DIP[0]) if now < DIP[1] else (now - DIP[1]) / (DIP[2] - DIP[1])
                shown[:] = (shown * light ** 0.8).astype(np.uint8)
            encoder.stdin.write(shown.tobytes())
            held, n = shown, n + 1
    # The end card, over the podium gone soft and dark
    soft = Image.fromarray(held).filter(ImageFilter.GaussianBlur(H * 0.02))
    back = (np.asarray(soft, np.float32) * 0.28 + np.array([10, 4, 34], np.float32)).clip(0, 255).astype(np.uint8)
    while n < frames(END):
        now = n / FPS
        shown = back.copy()
        scale, alpha = pop(now - CARD, 9, 0.8)
        lay(shown, last, (0.5, 0.42), min(scale, 1.06), alpha)
        if now > CARD + 4 * BEAT2 - 0.05:
            scale, alpha = pop(now - CARD - 4 * BEAT2 + 0.05, 9)
            lay(shown, call, (0.5, 0.86), min(scale, 1.45), alpha)
        flash(shown, now)
        gone = min(1, max(0, (END - now) / 0.7))
        encoder.stdin.write((shown * gone).astype(np.uint8).tobytes())
        n += 1
    encoder.stdin.close()
    encoder.wait()
    return out


def flash(shown, now):
    for at in FLASHES:
        if at <= now < at + 0.13:
            strength = 0.75 * (1 - (now - at) / 0.13) ** 1.5
            shown[:] = (shown * (1 - strength) + 255 * strength).astype(np.uint8)


def sound_of(path, start, seconds):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-ss', '%.4f' % start, '-t', '%.4f' % seconds, '-i', path, '-f', 'f32le', '-ar', str(RATE), '-ac', '2', '-'],
                         stdout=subprocess.PIPE, check=True).stdout
    return np.frombuffer(raw, np.float32).reshape(-1, 2).copy()


def fade(block, seconds_in, seconds_out):
    a, b = min(len(block), int(seconds_in * RATE)), min(len(block), int(seconds_out * RATE))
    if a:
        block[:a] *= np.linspace(0, 1, a)[:, None]
    if b:
        block[-b:] *= np.linspace(1, 0, b)[:, None]
    return block


def put(track, block, at):
    first = int(at * RATE)
    block = block[:len(track) - first]
    track[first:first + len(block)] += block


def sound():
    length = int(END * RATE)
    music, game = np.zeros((length, 2), np.float32), np.zeros((length, 2), np.float32)
    main = sound_of(os.path.join(MUSIC, 'FINAL_MAINTHEME.wav'), THEME_DROP - DROP, SWITCH + 0.03)
    level = np.sqrt((main[len(main) // 2:] ** 2).mean())
    put(music, fade(main, 0.05, 0.35), 0)
    last = fade(sound_of(os.path.join(MUSIC, 'FinalThemeApril11.wav'), FINAL_IN, FINAL_CUT - FINAL_IN), 0.005, 0.03)
    last *= 1.1 * level / np.sqrt((last ** 2).mean())  # the finale no quieter than what came before
    # Under the fly-over: far off (its low end only) and rising, then all of it on the GO!
    lead = int(LEAD * BEAT2 * RATE)
    tones = np.fft.rfft(last[:lead + RATE], axis=0)
    hertz = np.fft.rfftfreq(lead + RATE, 1 / RATE)
    far = np.fft.irfft(tones / np.sqrt(1 + (hertz / 420) ** 6)[:, None], lead + RATE, axis=0)[:lead]
    rise = np.linspace(0, 1, lead)[:, None]
    full = last.copy()
    full[:lead] = (far * (1 - rise ** 3) + last[:lead] * rise ** 3) * (0.45 + 0.5 * rise) * np.minimum(1, rise * 8)
    put(music, full, SWITCH)
    # Both themes stop dead where they're cut: let them ring
    rng = np.random.default_rng(4)

    def ring(tail, fall, size, seconds):
        room = rng.normal(size=(int(seconds * RATE), 2)) * np.exp(-np.arange(int(seconds * RATE)) / RATE * fall)[:, None]
        whole = len(tail) + len(room)
        wet = np.fft.irfft(np.fft.rfft(tail, whole, axis=0) * np.fft.rfft(room, whole, axis=0), whole, axis=0)[len(tail):]
        wet *= np.abs(tail).mean() / (np.abs(wet[:4800]).mean() + 1e-9) * size
        return fade(wet.astype(np.float32), 0.02, 0.4)
    end = int(SWITCH * RATE)
    put(music, ring(main[end - int(0.8 * RATE):end - int(0.3 * RATE)], 1.7, 1.5, 2.8), SWITCH - 0.3)
    put(music, ring(last[-int(0.5 * RATE):], 4.2, 0.7, 1.5), SWITCH + len(last) / RATE - 0.02)
    ends = [cut[0] for cut in CUTS[1:]] + [CARD]
    for (begin, shot, start, level), end in zip(CUTS, ends):
        put(game, fade(sound_of(os.path.join(SHOTS, shot + '.mov'), start, end - begin + 0.04), 0.012, 0.05) * level, begin)

    def loud(block):
        return np.sqrt((block ** 2).mean())
    game *= loud(music) / loud(game) * 0.62
    # The music makes room for the game's hits
    step = RATE // 100
    hits = np.sqrt((game[:length // step * step] ** 2).mean(axis=1).reshape(-1, step).mean(axis=1))
    push = np.clip(hits / (np.percentile(hits, 90) + 1e-9) - 0.6, 0, 1)
    smooth, value = np.zeros_like(push), 0.0
    for i, p in enumerate(push):
        value += (p - value) * (0.5 if p > value else 0.06)
        smooth[i] = value
    duck = np.interp(np.arange(length), np.arange(len(smooth)) * step, 1 - 0.3 * smooth)[:, None]
    mix = os.path.join(HOME, 'mix.f32')
    (music * duck + game).astype(np.float32).tofile(mix)
    return mix


def main():
    seen = picture()
    mix = sound()
    heard = ['-f', 'f32le', '-ar', str(RATE), '-ac', '2', '-i', mix]
    told = subprocess.run(['ffmpeg', '-hide_banner'] + heard + ['-af', 'ebur128', '-f', 'null', '-'], capture_output=True, text=True).stderr
    level = float(told.split('Integrated loudness:')[1].split('I:')[1].split('LUFS')[0])
    out = os.path.join(HOME, 'DoA_Gameplay_Trailer' + ('_draft' if DRAFT else '') + '.mp4')
    subprocess.check_call(['ffmpeg', '-y', '-v', 'error', '-i', seen] + heard + ['-map', '0:v', '-map', '1:a', '-c:v', 'copy', '-af',
                          'volume=%.2fdB,alimiter=limit=0.84:attack=3:release=80:level=0' % (-13.6 - level), '-c:a', 'aac', '-b:a', '320k', '-movflags', '+faststart', out])
    if not DRAFT:
        subprocess.check_call(['ffmpeg', '-y', '-v', 'error', '-i', out, '-vf', 'scale=1280:720', '-r', '60', '-c:v', 'libx264', '-preset', 'slow',
                               '-b:v', '2700k', '-maxrate', '4500k', '-bufsize', '7M', '-c:a', 'aac', '-b:a', '160k', '-movflags', '+faststart',
                               out.replace('.mp4', '_phone.mp4')])
    os.remove(seen)
    os.remove(mix)
    print(out, round(END, 2), 's')


if __name__ == '__main__':
    main()
