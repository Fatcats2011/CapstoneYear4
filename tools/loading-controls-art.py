"""Makes the loading screen's controls pictures and mode icons (the live loading screens; ControlsAnchors.cs reads them).
  Assets/Resources/Loading/Controls_Controller.png  the pad from the old loading painting, cut out clean (Xbox-style: every pad
                                                    but a PlayStation one)
  Assets/Resources/Loading/Controls_PlayStation.png the same pad's PlayStation twin, built from the cut-out's own colours and pieces
  Assets/Resources/Loading/Icons/*.png              15 flat white 128 px icons (tinted in game)
  Assets/Resources/Loading/Background.png           the page's backdrop: a purple glow, faint diagonal stripes and a wavy
                                                    green slime edge no deeper than SLIME_DEEPEST px (LoadingScreenView.SAFE
                                                    keeps every word clear of it)
The keyboard has no picture: its keys are drawn by code (ControlsPicture).

The cut-out: Assets/Sprites/UI/DOA_LoadingScreenNEW.png's controller, its white leader lines taken out. The pad is mirror
symmetric about x = 712, so a line pixel takes its twin across the middle where that twin is clean body (not a stick, the
d-pad, a face button or the emblem); a piece with no clean twin is filled from a quadratic fitted to the body round it,
and a gap across the outline by sliding the clean outline along its own edge. The silhouette is everything inside the
outline's outer edge, antialiased by unmixing the edge pixels against the background beside them.

The PlayStation pad: a new silhouette (wide top, stick bay, long grips, L1/L2 on the shoulders) drawn in the cut-out's
style: its outline colour and width, its body glow (the body's colour fitted to a blur of the outside, from the cut-out),
its green; the sticks, d-pad and emblem are the cut-out's own pieces, the face buttons its buttons cleaned of their letters
(every angle's median at each radius) with the four shapes drawn white in the letters' manner.

Both are put in one canvas size, so the game draws them the same size. Prints the controls' places as ControlsAnchors.cs
wants them (0..1 from the bottom left): keep that file in step.
Usage: python tools/loading-controls-art.py [pads|icons|background]  (default all; needs Pillow, numpy and OpenCV; the .meta files
beside the PNGs are kept)
"""
import math
import os
import sys

import cv2
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = os.path.normpath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "Assets", "Resources", "Loading")
ICONS = os.path.join(OUT, "Icons")
PAINTING = os.path.join(ROOT, "Assets", "Sprites", "UI", "DOA_LoadingScreenNEW.png")
HEAVY = os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", "impact.ttf")


def save(img, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.save(path, optimize=True)
    print("wrote", os.path.relpath(path, ROOT).replace("\\", "/"), img.size)


# ---------------------------------------------------------------- the pads

CW, CH = 640, 470            # both pictures' canvas
OUTLINE = np.array([102, 45, 145.])
GREEN = np.array([34, 181, 115.])
AXIS2 = 1424                 # x + mirror x in the painting (the pad's middle is x = 712)
BOX = (385, 372, 1040, 875)  # the pad's part of the painting

# The painting's controls (its own pixels)
P_BUTTONS = {"buttonWest": (830.5, 535.5), "buttonNorth": (873, 494), "buttonEast": (915.5, 538.5), "buttonSouth": (872, 578)}
P_STICKS = {"leftStick": (552, 534), "rightStick": (795, 629.5)}
P_DPAD = (631, 637)
P_EMBLEM = (712, 500)
BUTTON_R, STICK_R, DPAD_R, DPAD_ARM, EMBLEM_R = 22.5, 49, 52, 34, 43


def cutout():
    """The painting's pad with its leader lines taken out, on transparency; (picture, offset of the painting in it)"""
    img = np.array(Image.open(PAINTING).convert("RGB")).astype(np.float64)
    h, w = img.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]
    x0, y0, x1, y1 = BOX
    box = (xx >= x0) & (xx < x1) & (yy >= y0) & (yy < y1)

    def disc(c, r):
        return (xx - c[0]) ** 2 + (yy - c[1]) ** 2 <= r * r

    # The lines: pure white cores (the button letters left out), grown over their soft edges
    white = (img.min(axis=2) > 200) & box
    for c in P_BUTTONS.values():
        white &= ~disc(c, 24)
    white = cv2.dilate(white.astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))).astype(bool)
    for c in P_BUTTONS.values():
        white &= ~disc(c, BUTTON_R)

    # What isn't its own mirror's twin
    feat = np.zeros((h, w), bool)
    for c in P_BUTTONS.values():
        feat |= disc(c, 26)
    for c in P_STICKS.values():
        feat |= disc(c, 56)
    feat |= disc(P_EMBLEM, 50) | ((abs(xx - P_DPAD[0]) < 58) & (abs(yy - P_DPAD[1]) < 58))
    mir = AXIS2 - xx
    ok = (mir >= 0) & (mir < w)
    mfeat = np.zeros_like(feat)
    mwhite = np.zeros_like(white)
    mfeat[ok] = feat[yy[ok], mir[ok]]
    mwhite[ok] = white[yy[ok], mir[ok]]

    out = img.copy()
    twin = white & ~mwhite & ~feat & ~mfeat
    out[twin] = img[yy[twin], mir[twin]]
    rest = white & ~twin

    def sample(sx, sy):
        fx0 = np.floor(sx).astype(int)
        fy0 = np.floor(sy).astype(int)
        fx = (sx - fx0)[:, None]
        fy = (sy - fy0)[:, None]
        return (img[fy0, fx0] * (1 - fx) * (1 - fy) + img[fy0, fx0 + 1] * fx * (1 - fy)
                + img[fy0 + 1, fx0] * (1 - fx) * fy + img[fy0 + 1, fx0 + 1] * fx * fy)

    known = ~white & ~feat & box
    n, lab = cv2.connectedComponents(rest.astype(np.uint8))
    for i in range(1, n):
        m = lab == i
        ty, tx = np.nonzero(m)
        ring = cv2.dilate(m.astype(np.uint8), np.ones((25, 25), np.uint8)).astype(bool) & known
        ry, rx = np.nonzero(ring)
        on_outline = np.linalg.norm(img[ry, rx] - OUTLINE, axis=1) < 20
        if on_outline.sum() > 20:
            # Across the outline: the clean band slid along its own edge onto the gap
            pts = np.stack([rx[on_outline], ry[on_outline]], 1).astype(float)
            tan = np.linalg.svd(pts - pts.mean(0), full_matrices=False)[2][0]
            shift = None
            for t in range(1, 60):
                for sgn in (1, -1):
                    sx = np.round(tx + sgn * t * tan[0]).astype(int)
                    sy = np.round(ty + sgn * t * tan[1]).astype(int)
                    if not white[sy, sx].any():
                        shift = sgn * t
                        break
                if shift is not None:
                    break
            out[ty, tx] = sample(tx + shift * tan[0], ty + shift * tan[1])
            continue
        # Inside the body: a quadratic fitted to the body round the gap (not the outline or a control)
        cols = img[ry, rx]
        keep = np.linalg.norm(cols - OUTLINE, axis=1) > 40
        ry, rx, cols = ry[keep], rx[keep], cols[keep]
        mx_, my_ = rx.mean(), ry.mean()

        def terms(x, y):
            x = x - mx_
            y = y - my_
            return np.stack([np.ones(len(x)), x, y, x * x, x * y, y * y], 1)
        coef = np.linalg.lstsq(terms(rx, ry), cols, rcond=None)[0]
        out[ty, tx] = np.clip(terms(tx, ty) @ coef, 0, 255)

    # The silhouette: whatever the outside can't reach without crossing the outline
    c = out[y0:y1, x0:x1]
    olc = np.linalg.norm(c - OUTLINE, axis=2) < 30
    ff = (~olc).astype(np.uint8) * 255
    cv2.floodFill(ff, np.zeros((ff.shape[0] + 2, ff.shape[1] + 2), np.uint8), (0, 0), 128)
    outside = ff == 128
    body = ~outside
    alpha = body.astype(np.float64)
    edge = outside & cv2.dilate(body.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool)
    dist = cv2.distanceTransform(outside.astype(np.uint8), cv2.DIST_L2, 5)
    gy, gx = np.gradient(dist)
    hh, ww = outside.shape
    for y, x in zip(*np.nonzero(edge)):
        # an edge pixel is part outline, part the background 3 px further out
        nrm = np.array([gx[y, x], gy[y, x]])
        ln = np.linalg.norm(nrm)
        nrm = nrm / ln if ln > 0 else nrm
        by = min(max(int(round(y + 3 * nrm[1])), 0), hh - 1)
        bx = min(max(int(round(x + 3 * nrm[0])), 0), ww - 1)
        d = OUTLINE - c[by, bx]
        alpha[y, x] = np.clip(np.dot(c[y, x] - c[by, bx], d) / max(np.dot(d, d), 1e-6), 0, 1)
    rgb = c.copy()
    rgb[edge] = OUTLINE
    ys, xs = np.nonzero(alpha > 0)
    cy0, cy1, cx0, cx1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    rgba = np.dstack([rgb, alpha * 255])[cy0:cy1, cx0:cx1]
    return rgba, (x0 + cx0, y0 + cy0)


def in_canvas(rgba):
    """A picture centred in the shared canvas; (canvas, where its top left went)"""
    h, w = rgba.shape[:2]
    assert w <= CW and h <= CH, (w, h)
    ox, oy = (CW - w) // 2, (CH - h) // 2
    canvas = np.zeros((CH, CW, 4))
    canvas[oy:oy + h, ox:ox + w] = rgba
    return canvas, (ox, oy)


def to_png(rgba):
    return Image.fromarray(np.round(np.clip(rgba, 0, 255)).astype(np.uint8), "RGBA")


class Anchors:
    """A picture's controls in canvas pixels (y down): points, and the shapes a line may not cross"""

    def __init__(self):
        self.points = {}
        self.shapes = []  # (name, (cx, cy), (hx, hy), round)

    def round(self, name, c, r, point=True):
        if point:
            self.points[name] = c
        self.shapes.append((name, c, (r, r), True))

    def box(self, name, x0, y0, x1, y1, point=None):
        if point is not None:
            self.points[name] = point
        self.shapes.append((name, ((x0 + x1) / 2, (y0 + y1) / 2), ((x1 - x0) / 2, (y1 - y0) / 2), False))

    def dpad(self, c):
        for name, dx, dy in (("dpad/up", 0, -1), ("dpad/down", 0, 1), ("dpad/left", -1, 0), ("dpad/right", 1, 0)):
            self.points[name] = (c[0] + dx * DPAD_ARM, c[1] + dy * DPAD_ARM)
        self.shapes.append(("dpad", c, (DPAD_R, DPAD_R), True))

    def print(self, title):
        print("\n// %s (%dx%d): controls, 0..1 from the bottom left" % (title, CW, CH))
        for name, (x, y) in self.points.items():
            print('        { "%s", new Vector2(%.4ff, %.4ff) },' % (name, x / CW, 1 - y / CH))
        for alias, of in (("leftStickPress", "leftStick"), ("rightStickPress", "rightStick")):
            x, y = self.points[of]
            print('        { "%s", new Vector2(%.4ff, %.4ff) },' % (alias, x / CW, 1 - y / CH))
        print("// shapes a line may not cross: (name, middle, half size, round)")
        for name, (x, y), (hx, hy), rnd in self.shapes:
            print('        ("%s", new Vector2(%.4ff, %.4ff), new Vector2(%.4ff, %.4ff), %s),'
                  % (name, x / CW, 1 - y / CH, hx / CW, hy / CH, "true" if rnd else "false"))


def controller():
    pad, (px, py) = cutout()
    canvas, (ox, oy) = in_canvas(pad)

    def at(p):  # the painting's pixels to the canvas's
        return (p[0] - px + ox, p[1] - py + oy)

    a = Anchors()
    for name, c in P_STICKS.items():
        a.round(name, at(c), STICK_R)
    a.dpad(at(P_DPAD))
    for name, c in P_BUTTONS.items():
        a.round(name, at(c), BUTTON_R)
    a.round("guide", at(P_EMBLEM), EMBLEM_R, point=False)
    # Shoulders: the trigger is the ear, the bumper the strip along the top beside it (the painting's pixels)
    for side, flip in (("left", False), ("right", True)):
        def X(x):
            return AXIS2 - x if flip else x
        tx0, tx1 = sorted((X(518), X(556)))
        bx0, bx1 = sorted((X(557), X(616)))
        a.box(side + "Trigger", *at((tx0, 405)), *at((tx1, 440)), point=at((X(538), 421)))
        a.box(side + "Shoulder", *at((bx0, 422)), *at((bx1, 437)), point=at((X(590), 428)))
    for name, (x, y) in a.points.items():  # every point is on its control (green or the stick's well)
        r, g, b, al = canvas[int(round(y)), int(round(x))]
        assert al > 250 and (g > 120 or name.startswith("dpad")), (name, canvas[int(round(y)), int(round(x))])
    save(to_png(canvas), os.path.join(OUT, "Controls_Controller.png"))
    return canvas, a, pad, (px, py)


def playstation(xbox):
    """The cut-out's PlayStation twin, from its colours and pieces"""
    _, _, pad, (px, py) = xbox
    prgb, pa = pad[..., :3], pad[..., 3] / 255
    SS = 4
    W, H = 660, 470

    # The body's colour: the cut-out's, fitted to a blur of everything outside it
    body = pa > 0.99
    dout = cv2.distanceTransform(body.astype(np.uint8), cv2.DIST_L2, 5)
    ring = (np.linalg.norm(prgb - OUTLINE, axis=2) < 30) & (dout < 14)
    inner = body & ~cv2.dilate(ring.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool)
    pink = inner & (prgb[..., 1] < 60) & (np.linalg.norm(prgb - OUTLINE, axis=2) > 35)
    SIG = 25

    def glow_terms(inside):
        b = cv2.GaussianBlur((~inside).astype(np.float32), (0, 0), SIG)
        return np.stack([np.ones_like(b), b, b ** 2, b ** 3], -1)
    ys, xs = np.nonzero(pink)
    coef = np.linalg.lstsq(glow_terms(inner)[ys, xs], prgb[ys, xs], rcond=None)[0]

    def cov(draw, smooth=0):
        m = np.zeros((H * SS, W * SS), np.uint8)
        draw(m)
        if smooth:
            b = cv2.GaussianBlur(m.astype(np.float32), (0, 0), smooth * SS)
            m = np.where(b > 127, 255, 0).astype(np.uint8)
        return cv2.resize(m.astype(np.float32) / 255, (W, H), interpolation=cv2.INTER_AREA)

    def P(x, y):
        return (int(round(x * SS)), int(round(y * SS)))

    def rrect(m, x0, y0, x1, y1, r):
        r = int(r * SS)
        x0, y0, x1, y1 = [int(round(v * SS)) for v in (x0, y0, x1, y1)]
        cv2.rectangle(m, (x0 + r, y0), (x1 - r, y1), 255, -1)
        cv2.rectangle(m, (x0, y0 + r), (x1, y1 - r), 255, -1)
        for cx, cy in ((x0 + r, y0 + r), (x1 - r, y0 + r), (x0 + r, y1 - r), (x1 - r, y1 - r)):
            cv2.circle(m, (cx, cy), r, 255, -1, cv2.LINE_AA)

    def capsule(m, p, q, r):
        cv2.line(m, P(*p), P(*q), 255, int(2 * r * SS), cv2.LINE_AA)
        cv2.circle(m, P(*p), int(r * SS), 255, -1, cv2.LINE_AA)
        cv2.circle(m, P(*q), int(r * SS), 255, -1, cv2.LINE_AA)

    def mx(x, flip):
        return W - x if flip else x

    def pair(x0, x1, y0, y1, r):  # a shape on each side
        def d(m):
            for f in (False, True):
                a0, a1 = sorted((mx(x0, f), mx(x1, f)))
                rrect(m, a0, y0, a1, y1, r)
        return d

    def grow(a, px_):
        d = cv2.distanceTransform((a < 0.5).astype(np.uint8), cv2.DIST_L2, 5)
        return np.clip(px_ + 0.5 - d, 0, 1)

    # The silhouette: a wide top, the stick bay, two long grips, joined smoothly; L1 and L2 on each shoulder
    def body_shape(m):
        rrect(m, 72, 92, W - 72, 250, 70)
        rrect(m, 165, 150, W - 165, 350, 90)
        for f in (False, True):
            capsule(m, (mx(140, f), 215), (mx(96, f), 388), 64)
    body_m = cov(body_shape, smooth=10)
    L1 = (100, 226, 78, 100)
    L2 = (118, 206, 48, 96)
    l1 = cov(pair(L1[0], L1[1], L1[2], L1[3], 11))
    l2 = cov(pair(L2[0], L2[1], L2[2], L2[3], 24))
    union = np.maximum(np.maximum(body_m, l1), l2)
    OUT_W, SEAM = 10, 3
    alpha = np.maximum(grow(union, OUT_W), union)

    rgb = np.zeros((H, W, 3)) + OUTLINE

    def over(colour, a):
        nonlocal rgb
        rgb = rgb * (1 - a[..., None]) + colour * a[..., None]

    over(GREEN, np.clip(l2 - np.maximum(grow(l1, SEAM), grow(body_m, SEAM)), 0, 1))
    over(np.clip(glow_terms(union > 0.5) @ coef, 0, 255), np.clip(body_m - grow(l1, SEAM), 0, 1))
    over(GREEN, l1)

    def paste(src, a, to):
        nonlocal rgb
        h, w = a.shape
        x0 = int(round(to[0] - w / 2))
        y0 = int(round(to[1] - h / 2))
        region = rgb[y0:y0 + h, x0:x0 + w]
        region[:] = region * (1 - a[..., None]) + src * a[..., None]

    def piece(c, r_in, r_out, to, scale=1.0):
        """A disc of the cut-out (centre in the painting's pixels), solid to r_in and fading out by r_out"""
        cx, cy = c[0] - px, c[1] - py
        R = int(np.ceil(r_out)) + 2
        src = prgb[int(cy) - R:int(cy) + R + 1, int(cx) - R:int(cx) + R + 1]
        yy, xx = np.mgrid[-R:R + 1, -R:R + 1]
        a = np.clip((r_out - np.hypot(xx - (cx - int(cx)), yy - (cy - int(cy)))) / (r_out - r_in), 0, 1)
        if scale != 1.0:
            n = int(round(src.shape[1] * scale))
            src = cv2.resize(src.astype(np.float32), (n, n), interpolation=cv2.INTER_AREA)
            a = cv2.resize(a.astype(np.float32), (n, n), interpolation=cv2.INTER_AREA)
        paste(src, a, to)

    anchors = Anchors()
    # Sticks low and level, the d-pad up on the left, the emblem where the PS button sits
    STICKS = {"leftStick": (234, 272), "rightStick": (W - 234, 272)}
    for name, at in STICKS.items():
        piece(P_STICKS["leftStick"], 50, 55, at)
        anchors.round(name, at, STICK_R)
    DPAD = (150, 178)
    dx, dy = P_DPAD[0] - px, P_DPAD[1] - py
    R = 58
    src = prgb[dy - R:dy + R + 1, dx - R:dx + R + 1]
    cross = (src[..., 1] > 70).astype(np.uint8)
    a = cv2.GaussianBlur(cv2.dilate(cross, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (11, 11))).astype(np.float32), (0, 0), 2)
    paste(src, a, DPAD)
    anchors.dpad(DPAD)
    EMBLEM, EMBLEM_SCALE = (W / 2, 294), 0.84
    piece(P_EMBLEM, 47, 52, EMBLEM, EMBLEM_SCALE)
    anchors.round("guide", EMBLEM, EMBLEM_R * EMBLEM_SCALE, point=False)

    # The touchpad and the two small buttons beside it: wells in the outline colour with the emblem's soft shadow
    def well(draw):
        a = cov(draw)
        over(OUTLINE, a)
        over(np.array([125, 33, 120.]), np.clip(grow(a, 5) - a, 0, 1) * 0.35)
    TOUCH = (W / 2 - 96, 110, W / 2 + 96, 208)
    well(lambda m: rrect(m, *TOUCH, 22))
    anchors.box("touchpad", *TOUCH)
    SMALL = (212 - 7, 112, 212 + 7, 138)
    well(pair(SMALL[0], SMALL[2], SMALL[1], SMALL[3], 7))
    anchors.box("share", *SMALL)
    anchors.box("options", W - SMALL[2], SMALL[1], W - SMALL[0], SMALL[3])

    # Face buttons: the cut-out's buttons with their letters gone (every angle's median at each radius), and the shapes
    RB = 26
    rs = np.arange(0, RB + 0.01, 0.5)
    prof = []
    for r in rs:
        vals = []
        for bx, by in P_BUTTONS.values():
            t = np.linspace(0, 2 * np.pi, 180, endpoint=False)
            x = bx - px + r * np.cos(t)
            y = by - py + r * np.sin(t)
            x0 = np.floor(x).astype(int)
            y0 = np.floor(y).astype(int)
            fx = (x - x0)[:, None]
            fy = (y - y0)[:, None]
            vals.append(prgb[y0, x0] * (1 - fx) * (1 - fy) + prgb[y0, x0 + 1] * fx * (1 - fy)
                        + prgb[y0 + 1, x0] * (1 - fx) * fy + prgb[y0 + 1, x0 + 1] * fx * fy)
        prof.append(np.median(np.concatenate(vals), axis=0))
    prof = np.array(prof)
    prof[rs < 13] = prof[rs == 13][0]  # under the letters: the face's own colour

    def button(symbol):
        n = 2 * RB + 1
        yy, xx = np.mgrid[-RB:RB + 1, -RB:RB + 1]
        rr = np.hypot(xx, yy)
        img = np.stack([np.interp(rr, rs, prof[:, c]) for c in range(3)], -1)
        a = np.clip((RB - rr) / 3.0, 0, 1)
        k = 8
        m = np.zeros((n * k, n * k), np.uint8)
        c = n * k / 2
        t = int(3.6 * k)
        if symbol == "triangle":
            h = 8.2 * k
            pts = np.array([(c, c - h * 1.05), (c + h * 1.08, c + h * 0.78), (c - h * 1.08, c + h * 0.78)], np.int32)
            cv2.polylines(m, [pts], True, 255, t, cv2.LINE_AA)
        elif symbol == "circle":
            cv2.circle(m, (int(c), int(c)), int(7.8 * k), 255, t, cv2.LINE_AA)
        elif symbol == "cross":
            d = 7.2 * k
            cv2.line(m, (int(c - d), int(c - d)), (int(c + d), int(c + d)), 255, t, cv2.LINE_AA)
            cv2.line(m, (int(c - d), int(c + d)), (int(c + d), int(c - d)), 255, t, cv2.LINE_AA)
        else:
            d = 6.6 * k
            cv2.rectangle(m, (int(c - d), int(c - d)), (int(c + d), int(c + d)), 255, t, cv2.LINE_AA)
        sym = cv2.resize(m.astype(np.float32) / 255, (n, n), interpolation=cv2.INTER_AREA)
        # the letters' dark green edge, down and right of the shape
        shadow = np.roll(np.roll(cv2.GaussianBlur(sym, (0, 0), 0.6), 1, 0), 1, 1)[..., None] * 0.8
        img = img * (1 - shadow) + np.array([20, 130, 88.]) * shadow
        img = img * (1 - sym[..., None]) + 255 * sym[..., None]
        return img, a

    FACE, STEP = (W - 150, 178), 45
    for name, symbol, ox_, oy_ in (("buttonNorth", "triangle", 0, -1), ("buttonEast", "circle", 1, 0),
                                   ("buttonSouth", "cross", 0, 1), ("buttonWest", "square", -1, 0)):
        at = (FACE[0] + ox_ * STEP, FACE[1] + oy_ * STEP)
        img, a = button(symbol)
        paste(img, a, at)
        anchors.round(name, at, BUTTON_R)

    # L2 above L1 on each shoulder: lines reach L2 above L1, L1 below L2
    for side, f in (("left", False), ("right", True)):
        x0, x1 = sorted((mx(L2[0], f), mx(L2[1], f)))
        anchors.box(side + "Trigger", x0, L2[2], x1, L1[2] - SEAM, point=((x0 + x1) / 2, (L2[2] + L1[2]) / 2))
        x0, x1 = sorted((mx(L1[0], f), mx(L1[1], f)))
        anchors.box(side + "Shoulder", x0, L1[2], x1, L1[3], point=((x0 + x1) / 2, (L1[2] + L1[3]) / 2))

    picture = np.dstack([np.clip(rgb, 0, 255), alpha * 255])
    ys, xs = np.nonzero(alpha > 0.003)
    canvas, (ox, oy) = in_canvas(picture[ys.min():ys.max() + 1, xs.min():xs.max() + 1])
    shift = (ox - xs.min(), oy - ys.min())
    moved = Anchors()
    moved.points = {k: (x + shift[0], y + shift[1]) for k, (x, y) in anchors.points.items()}
    moved.shapes = [(n_, (x + shift[0], y + shift[1]), half, rnd) for n_, (x, y), half, rnd in anchors.shapes]
    save(to_png(canvas), os.path.join(OUT, "Controls_PlayStation.png"))
    return canvas, moved


# ---------------------------------------------------------------- icons

N = 128
IS = 4  # icon supersampling
BIG = N * IS


def P(u, v):
    """-1..1 (up is +v) to pixels; the shapes keep a small margin"""
    return ((u * 0.94 + 1) / 2 * BIG, (1 - v * 0.94) / 2 * BIG)


def poly(d, pts, fill=255):
    d.polygon([P(u, v) for u, v in pts], fill=fill)


def circle(d, u, v, r, fill=255):
    x, y = P(u, v)
    rr = r * 0.94 * BIG / 2
    d.ellipse((x - rr, y - rr, x + rr, y + rr), fill=fill)


def rect(d, u0, v0, u1, v1, fill=255, radius=0.0):
    x0, y0 = P(u0, v1)
    x1, y1 = P(u1, v0)
    if radius:
        d.rounded_rectangle((x0, y0, x1, y1), radius=radius * BIG / 2, fill=fill)
    else:
        d.rectangle((x0, y0, x1, y1), fill=fill)


def line(d, pts, width, fill=255):
    d.line([P(u, v) for u, v in pts], fill=fill, width=int(width * BIG / 2), joint="curve")
    for u, v in (pts[0], pts[-1]):
        circle(d, u, v, width / 2, fill)


def icon(name, draw):
    m = Image.new("L", (BIG, BIG), 0)
    draw(ImageDraw.Draw(m), m)
    m = m.resize((N, N), Image.LANCZOS)
    img = Image.new("RGBA", (N, N), (255, 255, 255, 0))
    img.putalpha(m)
    save(img, os.path.join(ICONS, name + ".png"))


def crown(d, m):  # ModeIcons.CrownDistance
    poly(d, [(-0.8, -0.65), (0.8, -0.65), (0.8, 0.7), (0.4, -0.05), (0, 0.7), (-0.4, -0.05), (-0.8, 0.7)])


def ghost(d, m):  # ModeIcons.GhostDistance, the eyes cut out
    circle(d, 0, 0.15, 0.65)
    rect(d, -0.65, -0.8, 0.65, 0.15)
    circle(d, -0.27, 0.2, 0.17, 0)
    circle(d, 0.27, 0.2, 0.17, 0)


def package(d, m):  # the order: a box with a carrying handle and a band of tape
    rect(d, -0.8, -0.8, 0.8, 0.4)
    rect(d, -0.14, -0.8, 0.14, 0.4, 150)
    line(d, [(-0.4, 0.35), (-0.4, 0.8), (0.4, 0.8), (0.4, 0.35)], 0.2)


def potato(d, m):  # the cursed box, hot: sparks off the top
    rect(d, -0.7, -0.85, 0.7, 0.35)
    rect(d, -0.12, -0.85, 0.12, 0.35, 150)
    rect(d, -0.7, -0.28, 0.7, -0.04, 150)
    for u, v0, v1 in ((-0.4, 0.5, 0.8), (0.0, 0.55, 0.95), (0.4, 0.5, 0.8)):
        line(d, [(u, v0), (u, v1)], 0.16)


def gold(d, m):  # a coin with a $
    circle(d, 0, 0, 1.0)
    circle(d, 0, 0, 0.78, 0)
    circle(d, 0, 0, 0.7)
    font = ImageFont.truetype(HEAVY, int(BIG * 0.68))
    x, y = P(0, 0.0)
    d.text((x, y + BIG * 0.01), "$", font=font, fill=0, anchor="mm")


def coin(d, m):  # a plain coin: the $ cut from a disc (inside the forbid ring)
    circle(d, 0, 0, 1.0)
    font = ImageFont.truetype(HEAVY, int(BIG * 0.8))
    x, y = P(0, 0.0)
    d.text((x, y + BIG * 0.01), "$", font=font, fill=0, anchor="mm")


def clock(d, m):
    circle(d, 0, -0.05, 0.8)
    circle(d, 0, -0.05, 0.64, 0)
    rect(d, -0.12, 0.8, 0.12, 0.98)  # the knob
    rect(d, -0.3, 0.92, 0.3, 1.0)
    line(d, [(0, -0.05), (0, 0.5)], 0.14)
    line(d, [(0, -0.05), (0.35, -0.3)], 0.14)


def steal(d, m):  # two arrows passing the other way: it changes hands
    line(d, [(-0.75, 0.4), (0.45, 0.4)], 0.2)
    poly(d, [(0.45, 0.78), (0.9, 0.4), (0.45, 0.02)])
    line(d, [(0.75, -0.4), (-0.45, -0.4)], 0.2)
    poly(d, [(-0.45, -0.02), (-0.9, -0.4), (-0.45, -0.78)])


def points(d, m):  # a five-point star
    pts = []
    for i in range(10):
        a = math.radians(90 + i * 36)
        r = 1.0 if i % 2 == 0 else 0.42
        pts.append((r * math.cos(a), r * math.sin(a) - 0.04))
    poly(d, pts)


def speed(d, m):  # two chevrons
    for off in (-0.45, 0.2):
        line(d, [(off, 0.7), (off + 0.5, 0.0), (off, -0.7)], 0.28)


def gravity(d, m):  # a down arrow onto the ground
    rect(d, -0.9, -0.95, 0.9, -0.7)
    line(d, [(0, 0.85), (0, -0.2)], 0.28)
    poly(d, [(-0.6, -0.1), (0.6, -0.1), (0, -0.62)])


def bounce(d, m):  # a ball bouncing along the ground: one full hop, then rising to the ball (arches, not a zigzag: never a W)
    rect(d, -1.0, -1.0, 1.0, -0.8, 255, 0.1)
    line(d, [(-0.98 + 0.8 * i / 16, -0.62 + 1.0 * (1 - (2 * i / 16 - 1) ** 2)) for i in range(17)], 0.14)
    line(d, [(-0.18 + 0.66 * i / 12, -0.62 + 1.0 * (1 - (1 - i / 12) ** 2)) for i in range(13)], 0.14)
    circle(d, 0.58, 0.42, 0.34)


def waves(d, m):  # three waves
    for v in (0.55, 0.0, -0.55):
        pts = [(-0.95 + 1.9 * i / 24, v + 0.14 * math.sin(i / 24 * 4 * math.pi)) for i in range(25)]
        line(d, pts, 0.17)


def bots(d, m):  # a robot's head
    rect(d, -0.75, -0.75, 0.75, 0.45, 255, 0.28)
    rect(d, -0.07, 0.45, 0.07, 0.75)
    circle(d, 0, 0.82, 0.15)
    rect(d, -0.95, -0.35, -0.75, 0.05)
    rect(d, 0.75, -0.35, 0.95, 0.05)
    circle(d, -0.3, -0.05, 0.19, 0)
    circle(d, 0.3, -0.05, 0.19, 0)
    rect(d, -0.4, -0.55, 0.4, -0.4, 0)


def forbid(base):
    """The base icon smaller inside a ring with a slash through it"""
    def draw(d, m):
        inner = Image.new("L", (BIG, BIG), 0)
        base(ImageDraw.Draw(inner), inner)
        small = inner.resize((int(BIG * 0.74), int(BIG * 0.74)), Image.LANCZOS)
        placed = Image.new("L", (BIG, BIG), 0)
        placed.paste(small, ((BIG - small.width) // 2, (BIG - small.height) // 2))
        # make room around the slash
        gap = Image.new("L", (BIG, BIG), 0)
        gd = ImageDraw.Draw(gap)
        a, b = P(-0.7, 0.7), P(0.7, -0.7)
        gd.line((a, b), fill=255, width=int(0.34 * BIG / 2))
        placed = ImageChops.subtract(placed, gap)
        m.paste(placed, (0, 0))
        circle(d, 0, 0, 1.0)
        circle(d, 0, 0, 0.84, 0)
        placed2 = ImageChops.subtract(placed, Image.new("L", (BIG, BIG), 0))
        d.bitmap((0, 0), placed2, fill=255)
        d.line((a, b), fill=255, width=int(0.17 * BIG / 2))
    return draw


ICON_DRAWERS = {
    "crown": crown, "package": package, "gold": gold, "clock": clock, "steal": steal, "infected": ghost, "potato": potato,
    "points": points, "speed": speed, "gravity": gravity, "bounce": bounce, "waves": waves, "bots": bots,
    "nosteals": forbid(steal), "nogolden": forbid(coin),
}


# ---------------------------------------------------------------- the backdrop

SLIME_DEEPEST = 40  # the slime's deepest reach from an edge, px; LoadingScreenView.SAFE (46) is this plus its soft rim


def background():
    """The glow and edge of the game's old painted loading screens, drawn clean: lighter purple in the middle, dark at
    the corners, faint diagonal stripes, and a wavy green slime edge with a dark rim under it"""
    w, h = 1920, 1080
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    r = np.sqrt(((xx - w / 2) / (w / 2)) ** 2 + ((yy - h / 2) / (h / 2)) ** 2) / 1.414
    t = (np.clip(r * 1.25, 0, 1) ** 1.3)[..., None]
    glow = np.array([158, 44, 222.]) / 255 * (1 - t) + np.array([58, 14, 118.]) / 255 * t
    stripes = (((xx + yy) // 46) % 2)[..., None]
    back = glow * (0.95 + 0.10 * stripes)

    def wave(along, phase):  # 8..40 px deep
        return 24 + 8 * np.sin(along / 97 + phase) + 5 * np.sin(along / 41 + 2 * phase) + 3 * np.sin(along / 23 + 3 * phase)

    slime = ((yy < wave(xx, 0.3)) | (h - yy < wave(xx, 1.7)) | (xx < wave(yy, 2.9)) | (w - xx < wave(yy, 4.1))).astype(np.uint8) * 255
    edge = np.minimum(np.minimum(xx, w - xx), np.minimum(yy, h - yy))
    assert not slime[edge > SLIME_DEEPEST].any(), "the slime reaches deeper than SLIME_DEEPEST"
    soft = cv2.GaussianBlur(slime, (0, 0), 1.5).astype(np.float32)[..., None] / 255
    rim = cv2.GaussianBlur(slime, (0, 0), 18).astype(np.float32)[..., None] / 255
    e = np.clip(edge / 40, 0, 1)[..., None]
    colour = np.array([0.0, 0.92, 0.80]) * (1 - e) + np.array([0.07, 0.86, 0.50]) * e
    out = back * (1 - 0.35 * rim)
    out = out * (1 - soft) + colour * soft
    save(Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8), "RGB"), os.path.join(OUT, "Background.png"))


def main():
    what = sys.argv[1] if len(sys.argv) > 1 else "all"
    if what in ("all", "pads"):
        xbox = controller()
        _, ps = playstation(xbox)
        xbox[1].print("Controls_Controller.png")
        ps.print("Controls_PlayStation.png")
    if what in ("all", "icons"):
        for name, draw in ICON_DRAWERS.items():
            icon(name, draw)
    if what in ("all", "background"):
        background()


if __name__ == "__main__":
    main()
