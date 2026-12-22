"""Draws the drop-off pin, in the drop-off's blue.

    python tools/dropoff-art.py

Writes Assets/Resources/Effects/DropoffPin.png (over the carrier's drop-off, DropoffPin.cs). A flat shape with a dark outline
and a white rim, so it reads on the dark streets. Needs Pillow."""
import os
from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
BLUE, DARK, WHITE = (46, 200, 255), (18, 14, 40), (255, 255, 255)
SCALE = 4


def grown(mask, by):
    return mask.filter(ImageFilter.GaussianBlur(by)).point(lambda v: 255 if v > 8 else 0) if by else mask


def layered(size, draw_shape, rim, outline, path, extra=None):
    big = (size[0] * SCALE, size[1] * SCALE)
    shape = Image.new('L', big, 0)
    draw_shape(ImageDraw.Draw(shape))
    out = Image.new('RGBA', big, WHITE + (0,))
    edge = grown(shape, outline * SCALE / 2.0)
    for mask, colour in ((grown(edge, rim * SCALE / 2.0), WHITE), (edge, DARK), (shape, BLUE)):
        out.paste(Image.new('RGBA', big, colour + (255,)), (0, 0), mask)
    if extra:
        extra(ImageDraw.Draw(out))
    out = out.resize(size, Image.LANCZOS)
    out.save(os.path.join(ROOT, path))


def scaled(points):
    return [(x * SCALE, y * SCALE) for x, y in points]


# A map pin: a round head on a point, with a white disc for the package's icon
def pin(d):
    d.ellipse([c * SCALE for c in (44, 40, 340, 336)], fill=255)
    d.polygon(scaled([(64, 262), (320, 262), (192, 466)]), fill=255)


layered((384, 512), pin, 10, 18, 'Assets/Resources/Effects/DropoffPin.png',
        lambda d: d.ellipse([c * SCALE for c in (80, 76, 304, 300)], fill=WHITE + (255,)))
