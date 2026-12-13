"""Draws MATCH RULES' art (RulesPanel): the paper card, its ribbon, the gold highlight, the arrows, the dashed rule
line, the memo box and the d-pad / arrow-key prompts. Drawn in the Dispatch lobby's style (tools/dispatch-art.py's
palette and helpers, tools/button-art.py's buttons and keys).

Usage: python tools/rules-art.py
Writes PNGs into Assets/Resources/UI/MatchRules (RulesPanel loads them by name; the .meta files are kept, so re-running
keeps the GUIDs). Needs Pillow and numpy.
"""
import importlib.util
import os

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter


def _load(name):
    spec = importlib.util.spec_from_file_location(name.replace("-", "_"), os.path.join(os.path.dirname(__file__), name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


art = _load("dispatch-art")
buttons = _load("button-art")
ROOT = art.ROOT
OUT = os.path.join(ROOT, "Assets", "Resources", "UI", "MatchRules")
SS = art.SS
PAPER, INK, DEEP, GOLD = art.PAPER, art.INK, art.DEEP, art.GOLD
SLIME, SLIME_EDGE, SLIME_LIGHT = art.SLIME, art.SLIME_EDGE, art.SLIME_LIGHT
WHITE = (255, 255, 255)


def save(img, name):
    art.save(img, OUT, name)


def card():
    """The rules' sheet: the tickets' paper, square-cornered at the top for the ribbon, with the same hard shadow"""
    n, s = 512, SS
    N = n * s
    m = Image.new("L", (N, N), 0)
    ImageDraw.Draw(m).rounded_rectangle((12 * s, 12 * s, N - 40 * s, N - 40 * s), radius=26 * s, fill=255)
    out = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    out.alpha_composite(Image.merge("RGBA", [Image.new("L", (N, N), 0)] * 3 + [art.shadow(m, (10 * s, 16 * s), 3 * s, 95)]))
    art.layer(out, PAPER, m)
    out = art.down(out, n, n)
    m = art.down(m, n, n)
    # Paper grain and a warm edge, as the ticket's
    px = np.asarray(out).astype(float)
    grain = art.noise(n, n, 30, 7, octaves=2)
    fibre = np.asarray(art.specks(n, n, 700, 1.2, 9)) / 255
    inside = np.asarray(m) / 255
    dark = (grain - 0.5) * 8 + fibre * 8
    edge = np.asarray(m.filter(ImageFilter.GaussianBlur(10))) / 255
    burn = (1 - edge) * 40 * inside
    for c, k in zip(range(3), (1.0, 1.1, 1.6)):
        px[..., c] -= (dark + burn * k) * inside
    save(Image.fromarray(np.clip(px, 0, 255).astype(np.uint8)), "Rules_Card.png")


def ribbon():
    """MATCH RULES' title ribbon: the ALL DRIVERS READY banner's shape, smaller (the title is its TMP_Text)"""
    w, h, s = 1000, 190, SS
    W, H = w * s, h * s
    out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    tail = 120 * s
    band_t, band_b = 24 * s, 146 * s
    tail_t, tail_b = 56 * s, 178 * s

    def poly(pts):
        m = Image.new("L", (W, H), 0)
        ImageDraw.Draw(m).polygon(pts, fill=255)
        return m

    left = poly([(0, tail_t), (tail + 40 * s, tail_t), (tail + 40 * s, tail_b), (0, tail_b), (46 * s, (tail_t + tail_b) / 2)])
    right = poly([(W, tail_t), (W - tail - 40 * s, tail_t), (W - tail - 40 * s, tail_b), (W, tail_b), (W - 46 * s, (tail_t + tail_b) / 2)])
    fold_l = poly([(tail, band_b), (tail + 40 * s, band_b), (tail + 40 * s, tail_b)])
    fold_r = poly([(W - tail, band_b), (W - tail - 40 * s, band_b), (W - tail - 40 * s, tail_b)])
    band = poly([(tail, band_t), (W - tail, band_t), (W - tail, band_b), (tail, band_b)])
    everything = ImageChops.lighter(ImageChops.lighter(left, right), band)
    out.alpha_composite(Image.merge("RGBA", [Image.new("L", (W, H), 0)] * 3 + [art.shadow(everything, (6 * s, 9 * s), 2 * s, 110)]))
    edge = 7 * s
    for m in (left, right):
        art.layer(out, DEEP, m.filter(ImageFilter.MaxFilter(art._odd(edge))))
        art.layer(out, SLIME_EDGE, m)
    art.layer(out, DEEP, ImageChops.lighter(fold_l, fold_r))
    art.layer(out, DEEP, band.filter(ImageFilter.MaxFilter(art._odd(edge))))
    art.layer(out, SLIME, band)
    top = poly([(tail, band_t), (W - tail, band_t), (W - tail, band_t + 15 * s), (tail, band_t + 15 * s)])
    art.layer(out, SLIME_LIGHT, ImageChops.multiply(top, band).point(lambda v: v * 170 // 255))
    save(art.down(out, w, h), "Rules_Ribbon.png")


def highlight():
    """The picked rule's marker: a stroke of gold highlighter pen, its ends rough (9-sliced along its length)"""
    w, h, s = 256, 96, SS
    W, H = w * s, h * s
    m = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m).rounded_rectangle((10 * s, 12 * s, W - 10 * s, H - 12 * s), radius=18 * s, fill=255)
    m = art.wobble(m, 3 * s, 6, 61)
    out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    art.layer(out, GOLD, m)
    # A little darker where the pen went over twice: along the top and bottom edges
    inner = art._shrink(m, 8 * s)
    art.layer(out, (245, 180, 40), ImageChops.subtract(m, inner).point(lambda v: v * 70 // 255))
    shine = Image.new("L", (W, H), 0)
    ImageDraw.Draw(shine).rounded_rectangle((26 * s, 22 * s, W - 26 * s, 34 * s), radius=6 * s, fill=110)
    art.layer(out, (255, 236, 160), ImageChops.multiply(shine, m).filter(ImageFilter.GaussianBlur(2 * s)))
    save(art.down(out, w, h), "Rules_Highlight.png")


def arrow():
    """A chunky arrow pointing right, white so the panel tints it (turned round for left)"""
    n, s = 96, SS
    N = n * s
    m = Image.new("L", (N, N), 0)
    ImageDraw.Draw(m).polygon([(22 * s, 12 * s), (82 * s, N / 2), (22 * s, N - 12 * s)], fill=255)
    m = art.soften(m, 5 * s)
    out = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    art.layer(out, WHITE, m)
    save(art.down(out, n, n), "Rules_Arrow.png")


def dash():
    """One dash of the line between rules (tiled along it), in ink"""
    w, h, s = 48, 8, SS
    m = Image.new("L", (w * s, h * s), 0)
    ImageDraw.Draw(m).rounded_rectangle((4 * s, 2 * s, 30 * s, 6 * s), radius=2 * s, fill=255)
    out = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    art.layer(out, INK, m)
    save(art.down(out, w, h), "Rules_Dash.png")


def memo():
    """The box the mode's description sits in: a rounded panel, white so the panel tints it"""
    n, s = 96, SS
    N = n * s
    m = Image.new("L", (N, N), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, N - 1, N - 1), radius=20 * s, fill=255)
    out = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    art.layer(out, WHITE, m)
    save(art.down(out, n, n), "Rules_Round.png")


def _dpad(name, lit_horizontal):
    """A pad's d-pad, readable small: a dark rounded cross with a light rim filling the canvas, the two arms it means
    lit white with a big dark arrowhead each, the other two arms left dark"""
    n = buttons.SIZE
    S = n * SS
    c = S / 2
    arm, width = 120 * SS, 96 * SS          # half the cross's length, the arms' thickness
    DARK, RIM, OUTER = (44, 22, 78), (236, 230, 246), (22, 8, 44)

    def cross(grow):
        m = Image.new("L", (S, S), 0)
        md = ImageDraw.Draw(m)
        r = 22 * SS + grow
        md.rounded_rectangle((c - arm - grow, c - width / 2 - grow, c + arm + grow, c + width / 2 + grow), radius=r, fill=255)
        md.rounded_rectangle((c - width / 2 - grow, c - arm - grow, c + width / 2 + grow, c + arm + grow), radius=r, fill=255)
        return m

    def fill(colour, mask):
        img.paste(Image.new("RGBA", (S, S), colour + (255,)), (0, 0), mask)

    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    img.paste(Image.new("RGBA", (S, S), (0, 0, 0, 110)), (0, 5 * SS), cross(0).filter(ImageFilter.GaussianBlur(3 * SS)))
    fill(OUTER, cross(0))
    fill(RIM, art._shrink(cross(0), 5 * SS))
    face = art._shrink(cross(0), 9 * SS)
    fill(DARK, face)
    d = ImageDraw.Draw(img)
    # The lit arms: the face turned white beyond the hub, each with a big dark arrowhead pointing out
    hub = 30 * SS
    for sign in (-1, 1):
        part = Image.new("L", (S, S), 0)
        pd = ImageDraw.Draw(part)
        if lit_horizontal:
            pd.rectangle((c + hub, 0, S, S) if sign > 0 else (0, 0, c - hub, S), fill=255)
        else:
            pd.rectangle((0, c + hub, S, S) if sign > 0 else (0, 0, S, c - hub), fill=255)
        fill(WHITE, ImageChops.multiply(part, face))
        tip, back, half = arm - 14 * SS, arm - 82 * SS, 34 * SS
        if lit_horizontal:
            pts = [(c + sign * tip, c), (c + sign * back, c - half), (c + sign * back, c + half)]
        else:
            pts = [(c, c + sign * tip), (c - half, c + sign * back), (c + half, c + sign * back)]
        d.polygon(pts, fill=DEEP)
    save(buttons.down(img), name)


def _keys(name, labels):
    """Two arrow keycaps side by side, as button-art's keys"""
    width = 384
    img = buttons.canvas(width, buttons.SIZE)
    half = width * SS // 2
    for i, label in enumerate(labels):
        key = buttons.canvas(width // 2, buttons.SIZE)
        d = ImageDraw.Draw(key)
        kw, size = width // 2 * SS, buttons.SIZE * SS
        pad = 10 * SS
        d.rounded_rectangle((pad, pad + 18 * SS, kw - pad, size - 14 * SS), radius=36 * SS, fill=buttons.DEEP)
        d.rounded_rectangle((pad + 10 * SS, pad + 10 * SS, kw - pad - 10 * SS, size - 36 * SS), radius=28 * SS, fill=buttons.KEY_SIDE)
        d.rounded_rectangle((pad + 20 * SS, pad + 16 * SS, kw - pad - 20 * SS, size - 60 * SS), radius=22 * SS, fill=buttons.KEY)
        cx, cy, r = kw / 2, (pad + 16 * SS + size - 60 * SS) / 2, 44 * SS
        points = {
            "left": [(cx - r, cy), (cx + r * 0.7, cy - r), (cx + r * 0.7, cy + r)],
            "right": [(cx + r, cy), (cx - r * 0.7, cy - r), (cx - r * 0.7, cy + r)],
            "up": [(cx, cy - r), (cx - r, cy + r * 0.7), (cx + r, cy + r * 0.7)],
            "down": [(cx, cy + r), (cx - r, cy - r * 0.7), (cx + r, cy - r * 0.7)],
        }[label]
        d.polygon(points, fill=buttons.DEEP)
        img.alpha_composite(key, (i * half, 0))
    save(buttons.down(img), name)


# 9-slice borders (left, bottom, right, top) for the sprites that stretch
BORDERS = {
    "Rules_Card.png": (56, 72, 72, 56),
    "Rules_Ribbon.png": (180, 0, 180, 0),
    "Rules_Highlight.png": (40, 0, 40, 0),
    "Rules_Round.png": (24, 24, 24, 24),
}


def write_metas():
    """Import settings for new files only, like the Dispatch UI sprites (Local.png's), with their 9-slice borders"""
    template = open(os.path.join(ROOT, "Assets", "Sprites", "UI", "Local.png.meta"), encoding="utf-8").read()
    if not os.path.exists(OUT + ".meta"):
        art._write(OUT + ".meta", art._folder_meta())
    for name in sorted(os.listdir(OUT)):
        path = os.path.join(OUT, name)
        if not name.endswith(".png") or os.path.exists(path + ".meta"):
            continue
        meta = template.replace("guid: a9e290a073d07804a9ae1e73bbb6724f", "guid: " + os.urandom(16).hex())
        meta = meta.replace("spriteID: 5e97eb03825dee720800000000000000", "spriteID: " + os.urandom(16).hex())
        left, bottom, right, top = BORDERS.get(name, (0, 0, 0, 0))
        meta = meta.replace("spriteBorder: {x: 0, y: 0, z: 0, w: 0}", f"spriteBorder: {{x: {left}, y: {bottom}, z: {right}, w: {top}}}")
        art._write(path + ".meta", meta)


if __name__ == "__main__":
    card()
    ribbon()
    highlight()
    arrow()
    dash()
    memo()
    _dpad("Rules_PadLeftRight.png", True)
    _dpad("Rules_PadUpDown.png", False)
    _keys("Rules_KeysLeftRight.png", ("left", "right"))
    _keys("Rules_KeysUpDown.png", ("up", "down"))
    write_metas()
