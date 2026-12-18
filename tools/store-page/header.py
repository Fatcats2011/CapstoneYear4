"""Builds the Steam header capsule (920 x 430): the logo over a night skyline of real Necropolis buildings.

    python tools/store-page/header.py

Layout, stars, moon and windows are the canvas's "Option D" top row. The outlines come from building_masks.py.
Needs Pillow and Chrome.
"""
import base64, io, os, subprocess, tempfile
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "docs/steam-store/store-page/header")
CHROME = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
W, H, SS = 920, 430, 4
DARK = (0x0E, 0x0A, 0x22)

# Building outline, mirrored, left and right edge of its walls, rooftop height (y)
ROW = [
    ("Large Generic House 1_side", False, 0, 72, 246),
    ("Tilted Tower Building 1_front", False, 76, 134, 286),
    ("Medium Generic House 2_side", False, 138, 222, 262),
    ("Small Generic House 1_side", True, 226, 286, 306),
    ("Overhang Building 1_front", False, 290, 368, 340),
    ("Small Generic House 2_side", False, 372, 434, 348),
    ("Multistory Building 1_front", False, 438, 510, 368),
    ("Small Generic House 1_side", False, 514, 576, 346),
    ("Medium Generic House 1_front", False, 580, 658, 338),
    ("Small Generic House 2_side", True, 662, 720, 304),
    ("Medium Generic House 1_side", True, 724, 808, 264),
    ("Tilted Tower Building 1_side", True, 812, 864, 286),
    ("Large Generic House 2_side", True, 868, 932, 246),
]
STARS = [(468,226,2.5),(882,204,2),(467,135,2.5),(199,52,2.5),(492,166,2.5),(817,52,1.5),(462,82,1.5),(97,142,2.5),
         (654,15,2.5),(410,120,2.5),(761,162,2.5),(166,164,1.5),(856,140,1.5),(65,14,1.5),(905,66,2.5),(35,204,2),
         (339,117,2.5),(867,55,2.5),(244,168,2),(516,6,2.5),(92,122,2.5),(289,109,2.5),(865,26,2.5),(265,85,1.5),
         (530,78,1.5),(76,149,1.5),(415,32,2),(400,22,1.5),(872,180,1.5),(223,58,1.5),(486,101,2.5),(411,112,1.5),
         (584,166,1.5),(802,177,2)]
# x, y, lit
WINDOWS = [(17.3,294,1),(44.7,294,0),(17.3,324,0),(44.7,324,1),(17.3,354,0),(44.7,354,0),(100,332,0),(100,362,1),
           (159.3,310,0),(190.7,310,1),(159.3,340,0),(190.7,340,0),(159.3,370,1),(190.7,370,0),(251,352,1),(686,350,1),
           (745.3,312,0),(776.7,312,0),(745.3,342,1),(776.7,342,0),(833,332,0),(833,362,0),(891,294,1),(891,324,0),(891,354,0)]


def walls(mask):
    """Left and right edge of the walls: the solid run through the mask's middle, a fifth of the way up"""
    y = int(mask.height * 0.8)
    row = [mask.getpixel((x, y)) > 127 for x in range(mask.width)]
    mid = mask.width // 2
    a = b = mid
    while a > 0 and row[a - 1]: a -= 1
    while b < mask.width - 1 and row[b + 1]: b += 1
    return a, b + 1


def skyline():
    layer = Image.new("L", (W * SS, H * SS), 0)
    for name, flip, x0, x1, top in ROW:
        m = Image.open(os.path.join(HERE, "masks", name + ".png")).convert("RGBA").split()[-1]
        if flip:
            m = m.transpose(Image.FLIP_LEFT_RIGHT)
        m = m.crop(m.getbbox())
        a, b = walls(m)
        k = (x1 - x0) * SS / (b - a)
        m = m.resize((round(m.width * k), round(m.height * k)), Image.LANCZOS)
        left = round(x0 * SS - a * k)
        layer.paste(255, (left, top * SS), m)
        foot = top * SS + m.height                       # the walls carry on down to the bottom edge
        if foot < H * SS:
            ImageDraw.Draw(layer).rectangle((x0 * SS, foot - 12 * SS, x1 * SS - 1, H * SS), fill=255)
    out = Image.new("RGBA", layer.size, DARK + (0,))
    out.putalpha(layer)
    return out


def uri(im):
    b = io.BytesIO(); im.save(b, "PNG")
    return "data:image/png;base64," + base64.b64encode(b.getvalue()).decode()


def main():
    os.makedirs(OUT, exist_ok=True)
    logo = Image.open(os.path.join(ROOT, "Assets/Sprites/DoA-Logo_02-08-24.png")).convert("RGBA")
    # 62% of the width is the logo with its green outline (x 40 to 760 in the file); its soft glow falls outside that
    k = 0.62 * W * 0.984 / 720
    lw, lh = 800 * k, 600 * k
    cx, cy = 0.5 * W, 0.47 * H
    lx, ly = cx - 400 * k, cy - 306 * k                  # the outline's own centre is (400, 306) in the file
    stars = "".join(f'<circle cx="{x}" cy="{y}" r="{r}" fill="#C9BFF2" opacity=".67"/>' for x, y, r in STARS)
    wins = "".join(f'<rect x="{x}" y="{y}" width="10" height="16" rx="5" fill="{"#FFD75E" if on else "#211A45"}"/>'
                   for x, y, on in WINDOWS)
    html = f"""<!doctype html><meta charset=utf-8><style>body{{margin:0;background:#17122F}}</style>
<svg width="{W}" height="{H}" viewBox="0 0 {W} {H}" style="display:block;position:absolute;left:0;top:0">
<rect width="{W}" height="{H}" fill="#17122F"/>{stars}
<circle cx="460" cy="205" r="190" fill="#3A2C7A" style="opacity:.67;filter:blur(12px)"/>
<circle cx="460" cy="205" r="165" fill="#4B3A96" style="opacity:.67"/>
<image href="{uri(skyline())}" x="0" y="0" width="{W}" height="{H}"/>{wins}</svg>
<img src="{uri(logo)}" style="position:absolute;left:{lx}px;top:{ly}px;width:{lw}px;height:{lh}px;filter:drop-shadow(0 6px 12px rgba(0,0,0,.55))">"""
    with tempfile.TemporaryDirectory() as t:
        page, shot = os.path.join(t, "h.html"), os.path.join(t, "h.png")
        open(page, "w", encoding="utf8").write(html)
        subprocess.run([CHROME, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=2",
                        f"--window-size={W},{H}", f"--user-data-dir={t}/p", f"--screenshot={shot}", "file:///" + page.replace("\\", "/")],
                       check=True, capture_output=True)
        big = Image.open(shot).convert("RGB")
        assert big.size == (W * 2, H * 2), big.size
        big.save(os.path.join(OUT, "header_capsule_1840x860.png"))
        big.resize((W, H), Image.LANCZOS).save(os.path.join(OUT, "header_capsule_920x430.png"))


if __name__ == "__main__":
    main()
