"""Paints the ghost fountain's stone sheet: 24 block faces, all different, on one 2048 texture.

Usage: python tools/fountain/stone_sheet.py
Writes Fountain_Blocks_BaseColor.png and Fountain_Blocks_Normal.png into the game's Ghost Fountain folder.

build_fountain.py fits each block's faces to one of these painted faces, so the worn edges land on the block's real
edges. Every mark is soft on purpose: a crack or any other mark you would recognise shows up as a repeat (Ryan spotted
the old texture's cracks straight away). LAYOUT is shared with build_fountain.py.
"""
import math
import os

SIZE = 2048
FOLDER = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models",
                                       "City Center Models", "Ghost Fountain"))
BASE = os.path.join(FOLDER, "Fountain_Blocks_BaseColor.png")
NORMAL = os.path.join(FOLDER, "Fountain_Blocks_Normal.png")

# What is painted where. Wide faces are 512 x 256 (the sheet's top half), square ones 512 x 512 (its bottom half)
WIDE = ["dry"] * 6 + ["streak"] * 4 + ["moss"] * 4 + ["wet"] * 2
SQUARE = ["dry"] * 4 + ["moss"] * 2 + ["wet", "mortar"]
LAYOUT = [(kind, (i % 4 * 512, i // 4 * 256, 512, 256)) for i, kind in enumerate(WIDE)] + \
         [(kind, (i % 4 * 512, 1024 + i // 4 * 512, 512, 512)) for i, kind in enumerate(SQUARE)]


def cells(kind, wide):
    """The painted faces of a kind, as (left, bottom, width, height) in UV space."""
    return [(x / SIZE, 1 - (y + h) / SIZE, w / SIZE, h / SIZE) for k, (x, y, w, h) in LAYOUT
            if k == kind and (w > h) == wide]


def paint():
    import numpy as np
    from PIL import Image, ImageFilter

    def hexc(h):
        return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], float) / 255
    stone, light, dark = hexc("#aea695"), hexc("#ddd5c1"), hexc("#5d574d")
    moss_dark, moss_mid, moss_light = hexc("#39492a"), hexc("#566a37"), hexc("#7f9150")
    mortar = hexc("#37332d")

    def step(a, b, x):
        t = np.clip((x - a) / (b - a), 0, 1)
        return t * t * (3 - 2 * t)

    def noise(rng, w, h, cell_x, cell_y=None):
        """Smooth noise from 0 to 1, about cell_x by cell_y pixels to a blob."""
        cell_y = cell_y or cell_x
        grid = rng.random((max(2, round(h / cell_y) + 2), max(2, round(w / cell_x) + 2)))
        big = Image.fromarray(grid.astype(np.float32), "F").resize((w, h), Image.BICUBIC)
        return np.clip(np.asarray(big, float), 0, 1)

    def face(kind, w, h, seed):
        rng = np.random.default_rng(seed)
        y, x = np.mgrid[0:h, 0:w].astype(float)
        if kind == "mortar":
            grain = noise(rng, w, h, 40) * 0.16 + noise(rng, w, h, 9) * 0.10
            return mortar * (0.88 + grain[..., None]), grain * 0.4, (0, 0)

        # broad chiselled planes, each with its own tone and tilt
        count = 9 if w > h else 15
        px, py = rng.uniform(0, w, count), rng.uniform(0, h, count)
        warp = (noise(rng, w, h, 70) - 0.5) * 46
        far = np.stack([np.hypot(x + warp - a, (y + warp - b) * 1.25) for a, b in zip(px, py)])
        weight = np.exp(-(far - far.min(0)) / 9.0)
        weight /= weight.sum(0)
        tone = (weight * rng.uniform(-1, 1, count)[:, None, None]).sum(0)
        lean = [(weight * rng.uniform(-1, 1, count)[:, None, None]).sum(0) * 0.10 for _ in range(2)]

        # dabs of the brush, the same size both ways: long strokes made the stone look like wood
        blotch = noise(rng, w, h, 110, 70)
        dabs = step(0.42, 0.50, blotch) + step(0.60, 0.68, blotch) - step(0.30, 0.22, blotch)
        stroke = noise(rng, w, h, 30, 24) * 0.6 + noise(rng, w, h, 11, 10) * 0.4 - 0.5
        grain = noise(rng, w, h, 3) - 0.5
        col = stone * rng.uniform(0.93, 1.06) * (1 + np.array([0.018, 0, -0.022]) * rng.uniform(-1, 1))
        col = col * (1 + 0.050 * tone + 0.030 * (dabs - 0.6) + 0.070 * stroke + 0.040 * grain)[..., None]

        # worn edges: light along the top and the sides, broken up, and a darker foot
        ex, ey = (0.05 * w, 0.14 * h) if w > h else (0.075 * w, 0.075 * h)
        worn = noise(rng, w, h, 34)
        reach = 0.55 + 1.15 * worn
        top = step(1, 0.45, y / (ey * reach))
        sides = np.maximum(step(1, 0.4, x / (ex * reach)), step(1, 0.4, (w - 1 - x) / (ex * reach)))
        foot = step(1.7, 0.1, (h - 1 - y) / ey)
        shine = np.clip(np.maximum(top * 0.75, sides * 0.42) * (0.55 + 0.75 * noise(rng, w, h, 22)), 0, 1)
        col = col * (1 - 0.24 * foot)[..., None]
        col = col * (1 - shine[..., None]) + light * shine[..., None]

        height = 0.20 * stroke + 0.05 * grain + 0.10 * worn

        # soft hollows
        hollow = step(0.40, 1.00, noise(rng, w, h, 74, 46))
        col = col * (1 - 0.10 * hollow)[..., None]
        height = height - 0.30 * hollow

        if kind == "streak":    # rain stains running down from the top
            wander = ((noise(rng, w, h, 200, 60) - 0.5) * 26).astype(int)
            across = np.clip(np.arange(w)[None, :] + wander, 0, w - 1)
            run = (noise(rng, w, 4, 46)[1] * 0.7 + noise(rng, w, 4, 17)[2] * 0.3)[across]
            long = (0.45 + 0.65 * noise(rng, w, 4, 60)[1])[across]
            stain = step(0.46, 0.80, run) * step(1, 0.1, (y / h) / long) * (0.7 + 0.6 * noise(rng, w, h, 40, 60))
            tint = np.array([0.66, 0.69, 0.61])
            col = col * (1 - np.clip(stain, 0, 1)[..., None] * 0.85 * (1 - tint))

        if kind == "wet":       # soaked at the foot, with a pale line of scale where the water stops
            level = h * (0.60 + 0.05 * (noise(rng, w, h, 120) - 0.5))
            soaked = step(level - 5, level + 5, y)
            line = np.exp(-((y - level + 5) / 4.0) ** 2) * (0.35 + 0.65 * noise(rng, w, h, 28))
            col = col * (1 - soaked[..., None] * (1 - np.array([0.66, 0.70, 0.66])))
            col = col * (1 - 0.45 * line[..., None]) + light * 0.45 * line[..., None]
            slime = soaked * step(0.35, 0.85, noise(rng, w, h, 34, 26)) * step(level - 10, h, y) * 0.55
            col = col * (1 - slime[..., None]) + moss_dark * slime[..., None]

        if kind == "moss":      # creeping up from the foot in clumps
            clump = noise(rng, w, h, 40, 34) * 0.62 + noise(rng, w, h, 15) * 0.38
            rise = (h - 1 - y) / h
            hill = (0.24 + 0.36 * noise(rng, w, 4, 150)[1][None, :]) * (1.25 if w > h else 0.95)
            grow = clump * 0.62 + 0.42 - rise / hill * 0.46
            moss = step(0.50, 0.55, grow)
            deep = step(0.50, 0.80, grow)
            tufts = noise(rng, w, h, 7)
            green = moss_mid * (0.86 + 0.28 * tufts[..., None])
            green = green * (1 - deep[..., None] * 0.35) + moss_dark * deep[..., None] * 0.35
            lit = step(0.50, 0.54, grow) * step(0.63, 0.56, grow) * step(0.40, 0.62, tufts)
            green = green * (1 - 0.6 * lit[..., None]) + moss_light * 0.6 * lit[..., None]
            shade = np.roll(moss, 5, 0) * (1 - moss)            # its shadow on the stone below
            halo = step(0.38, 0.50, grow) * (1 - moss)          # and a green stain round it
            col = col * (1 - 0.30 * shade[..., None])
            col = col * (1 - 0.22 * halo[..., None]) + moss_mid * 0.22 * halo[..., None]
            col = col * (1 - moss[..., None]) + green * moss[..., None]
            height = height * (1 - 0.6 * moss) + moss * (0.24 + 0.34 * tufts)
        return np.clip(col, 0, 1), height, lean

    base = np.zeros((SIZE, SIZE, 3))
    normal = np.zeros((SIZE, SIZE, 3))
    for i, (kind, (left, up, w, h)) in enumerate(LAYOUT):
        col, height, lean = face(kind, w, h, 100 + i)
        base[up:up + h, left:left + w] = col
        soft = Image.fromarray(height.astype(np.float32), "F")
        pad = np.pad(np.asarray(soft, float), 4, mode="edge")
        blur = sum(np.roll(np.roll(pad, a, 0), b, 1) for a in (-1, 0, 1) for b in (-1, 0, 1)) / 9
        dx = (np.roll(blur, -1, 1) - np.roll(blur, 1, 1))[4:-4, 4:-4] * 5.0
        dy = (np.roll(blur, -1, 0) - np.roll(blur, 1, 0))[4:-4, 4:-4] * 5.0
        n = np.dstack([-dx + lean[0], dy + lean[1], np.ones_like(dx)])      # green points up the image
        normal[up:up + h, left:left + w] = n / np.linalg.norm(n, axis=2, keepdims=True) * 0.5 + 0.5
    os.makedirs(FOLDER, exist_ok=True)
    Image.fromarray((base * 255).astype(np.uint8)).save(BASE)
    Image.fromarray((normal * 255).astype(np.uint8)).save(NORMAL)
    print("painted", len(LAYOUT), "faces")


if __name__ == "__main__":
    paint()
