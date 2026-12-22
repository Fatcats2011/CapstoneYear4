"""Paints the ghost fountain's stone sheet: 24 block faces, all different, on one 2048 texture.

Usage: python tools/fountain/stone_sheet.py
Writes Fountain_Blocks_BaseColor.png and Fountain_Blocks_Normal.png into the game's Ghost Fountain folder.

build_fountain.py fits each block's faces to one of these painted faces, so the worn edges land on the block's real
edges. No cracks: any mark you would recognise shows up as a repeat (Ryan spotted the old texture's straight away).
LAYOUT is shared with build_fountain.py.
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


# Dark, flat and crisp, like the town's own walls and paving. A paler, softer stone looked out of place there (Ryan)
STONE, LEANS, STAIN = "#4f4d55", ("#46454f", "#5a575a"), "#3b3a44"     # some blocks lean to another tone
JOINT, WORN = "#1f1d24", "#77747c"


def paint():
    import numpy as np
    from PIL import Image

    def hexc(h):
        return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], float) / 255

    def step(a, b, x):
        t = np.clip((x - a) / (b - a), 0, 1)
        return t * t * (3 - 2 * t)

    def noise(rng, w, h, cell):
        """Smooth noise from 0 to 1, about cell pixels to a blob."""
        grid = rng.random((max(2, round(h / cell) + 2), max(2, round(w / cell) + 2)))
        big = Image.fromarray(grid.astype(np.float32), "F").resize((w, h), Image.BICUBIC)
        return np.clip(np.asarray(big, float), 0, 1)

    def face(kind, w, h, seed):
        rng = np.random.default_rng(seed)
        y, x = np.mgrid[0:h, 0:w].astype(float)
        if kind == "mortar":
            return hexc(JOINT) * (0.9 + 0.15 * noise(rng, w, h, 40))[..., None], np.zeros((h, w))

        # one flat tone for the block, and a second one laid over it with a hard edge
        lean, much = hexc(LEANS[rng.integers(len(LEANS))]), rng.uniform(0, 1)
        col = np.ones((h, w, 1)) * (hexc(STONE) * (1 - much) + lean * much) * rng.uniform(0.94, 1.06)
        stain = step(0.56, 0.60, noise(rng, w, h, 95) * 0.7 + noise(rng, w, h, 28) * 0.3) * 0.35
        col = col * (1 - stain[..., None]) + hexc(STAIN) * stain[..., None]
        col = col * (1 - 0.16 * step(0.45, 1.0, y / h))[..., None]
        if kind in ("moss", "wet"):     # damp and a little green at the foot
            level = h * (0.70 if kind == "moss" else 0.60) + (noise(rng, w, h, 60) - 0.5) * 60
            damp = step(level - 6, level + 6, y)
            col = col * (1 - damp[..., None] * (1 - np.array([0.74, 0.86, 0.74])))

        # a dark joint all round, and a worn light line just inside it, strongest along the top
        edge = np.minimum(np.minimum(x, w - 1 - x), np.minimum(y, h - 1 - y)) + (noise(rng, w, h, 60) - 0.5) * 5
        worn = step(9, 12, edge) * step(24, 15, edge) * (0.35 + 0.65 * step(0.35, 0.6, noise(rng, w, h, 45)))
        worn = (worn * (step(0.65, 0.0, y / h) * 0.6 + 0.4))[..., None] * 0.75
        col = col * (1 - worn) + hexc(WORN) * worn
        line = step(11, 7, edge)[..., None]
        col = col * (1 - line) + hexc(JOINT) * line
        return np.clip(col, 0, 1), step(4, 20, edge) * 1.2 - 0.10 * stain

    base = np.zeros((SIZE, SIZE, 3))
    normal = np.zeros((SIZE, SIZE, 3))
    for i, (kind, (left, up, w, h)) in enumerate(LAYOUT):
        col, height = face(kind, w, h, 500 + i)
        base[up:up + h, left:left + w] = col
        pad = np.pad(height, 4, mode="edge")
        blur = sum(np.roll(np.roll(pad, a, 0), b, 1) for a in (-1, 0, 1) for b in (-1, 0, 1)) / 9
        dx = (np.roll(blur, -1, 1) - np.roll(blur, 1, 1))[4:-4, 4:-4] * 2.2
        dy = (np.roll(blur, -1, 0) - np.roll(blur, 1, 0))[4:-4, 4:-4] * 2.2
        n = np.dstack([-dx, dy, np.ones_like(dx)])      # green points up the image
        normal[up:up + h, left:left + w] = n / np.linalg.norm(n, axis=2, keepdims=True) * 0.5 + 0.5
    os.makedirs(FOLDER, exist_ok=True)
    Image.fromarray((base * 255).astype(np.uint8)).save(BASE)
    Image.fromarray((normal * 255).astype(np.uint8)).save(NORMAL)
    print("painted", len(LAYOUT), "faces")


if __name__ == "__main__":
    paint()
