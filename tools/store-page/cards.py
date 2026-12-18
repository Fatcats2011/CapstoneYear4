"""Builds the seven About This Game cards (1170 x 380): frame, title panel and gameplay clip in one file each.

    python tools/store-page/cards.py            every card
    python tools/store-page/cards.py 4 6        only those

cards.json names each card's title, gameplay side and clip ("clip": null draws an empty window). A clip with
"placeholder": true is stamped PLACEHOLDER. Writes the transparent frame, an MP4, a WebM and a still per card.
Needs Pillow, Chrome and ffmpeg. The panel's geometry is the canvas's "GIF cards" artboard.
"""
import json, os, subprocess, sys, tempfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "docs/steam-store/store-page/cards")
CHROME = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
FONT = os.path.join(HERE, "jcandlestickbold.ttf").replace("\\", "/")
W, H, B = 1170, 380, 3
GW, GH = 746, H - 2 * B            # the gameplay window: 64% of the width inside the border
FPS = 30
PAGE = "0x1B2838"                  # Steam's page colour, behind the rounded corners
DOTS = [(30,40,2),(120,22,1.5),(210,70,2.5),(330,30,2),(400,110,1.5),(60,330,2),(180,350,1.5),(300,320,2.5),(90,200,1.5),(380,250,2)]
OUTLINE = ",".join(f"{x}px {y}px 0 #0E0A22" for x in (-3, 0, 3) for y in (-3, 0, 3) if x or y)


# Translated titles (localize.py): smaller letters until the title fits its panel
FIT = ("<script>document.fonts.load('44px J').then(()=>{const h=document.querySelector('h2');let s=44;"
       "while(s>24&&(h.scrollWidth>h.clientWidth||h.offsetHeight>235))h.style.fontSize=--s+'px'})</script>")


def frame_html(card):
    right = card["gameplay"] == "right"
    side = "left" if right else "right"
    clip = "polygon(0 0,100% 0,82% 100%,0 100%)" if right else "polygon(18% 0,100% 0,100% 100%,0 100%)"
    dots = "".join(f'<circle cx="{x}" cy="{y}" r="{r}" fill="#C9BFF2" opacity=".7"/>' for x, y, r in DOTS)
    pos = "left:3.8%;width:33%" if right else "left:64.5%;width:32%"
    stamp = ('<div style="position:absolute;%s:14px;top:12px;padding:5px 10px;background:#FFD75E;color:#111;font:700 15px Arial">'
             'PLACEHOLDER CLIP</div>' % ("right" if right else "left")) if card.get("placeholder") else ""
    return f"""<!doctype html><meta charset=utf-8><style>@font-face{{font-family:J;src:url(file:///{FONT})}}
html,body{{margin:0;background:transparent}}i{{position:absolute;top:0;height:100%;{side}:0;clip-path:{clip}}}</style>
<div style="position:relative;width:{W}px;height:{H}px;box-sizing:border-box;border:{B}px solid #35E0A1;border-radius:8px;overflow:hidden">
<i style="width:47.4%;background:#35E0A1"></i>
<i style="width:46%;background:#1D1640"><svg viewBox="0 0 540 380" preserveAspectRatio="none" style="display:block;width:100%;height:100%">{dots}</svg></i>
<h2 style="position:absolute;{pos};top:50%;margin:0;transform:translateY(-50%) rotate(-3deg);font:400 44px/{1.2 if card.get("fit") else 1.04} J;color:#fff;text-shadow:{OUTLINE},7px 8px 0 #35E0A1">{card["title"]}</h2>{stamp}</div>{FIT if card.get("fit") else ""}"""


def shoot(html, png, tmp):
    page = os.path.join(tmp, "c.html")
    open(page, "w", encoding="utf8").write(html)
    subprocess.run([CHROME, "--headless=new", "--disable-gpu", "--allow-file-access-from-files", "--hide-scrollbars",
                    "--default-background-color=00000000", "--virtual-time-budget=3000", f"--user-data-dir={tmp}/p",
                    f"--window-size={W},{H}", f"--screenshot={png}", "file:///" + page.replace("\\", "/")],
                   check=True, capture_output=True)
    assert Image.open(png).size == (W, H)


def corner_mask(path):
    """White inside the rounded frame: what keeps the clip out of the corners"""
    from PIL import ImageDraw
    m = Image.new("L", (W * 4, H * 4), 0)
    ImageDraw.Draw(m).rounded_rectangle((8, 8, W * 4 - 9, H * 4 - 9), 30, fill=255)
    m.resize((W, H), Image.LANCZOS).save(path)


def build(n, card, tmp, webm=True):
    name = f"card_{n}_{card['slug']}"
    frame = os.path.join(OUT, "frames", name + "_frame.png")
    shoot(frame_html(card), frame, tmp)
    mask = os.path.join(tmp, "mask.png")
    corner_mask(mask)
    x = W - B - GW if card["gameplay"] == "right" else B
    # One "clip", or "cuts": several played one after another, each with its own start, seconds, focus and zoom.
    # "focus": which part of the picture stays in the window, 0 (left or top) to 1; "zoom" crops in;
    # "speed" 0.5 plays it at half speed ("seconds" is how long it shows; takes are 60 fps, so half stays smooth);
    # "loop" 0.3: the last 0.3 s dissolve into the 0.3 s before "start", for a take that comes back to where it began
    cuts = card.get("cuts") or [card]
    secs = round(sum(cut.get("seconds", 8) for cut in cuts), 3)
    assert secs <= 12, "Steam caps description clips at 12 seconds"
    src, scaled = [], ""
    for i, cut in enumerate(cuts):
        speed = cut.get("speed", 1)
        loop = cut.get("loop", 0)
        length = str(round((cut.get("seconds", 8) + loop) * speed, 3))
        if cut.get("clip"):
            src += ["-ss", str(round(cut.get("start", 0) - loop * speed, 3)), "-t", length, "-i", os.path.join(ROOT, cut["clip"])]
        else:
            src += ["-f", "lavfi", "-t", length, "-i", f"color=0x232E3F:s=1280x720:r={FPS}"]
        fx, fy = cut.get("focus", [0.5, 0.5])
        z = cut.get("zoom", 1.0)
        scaled += (f"[{i}:v]setpts=(PTS-STARTPTS)/{speed},fps={FPS},scale={round(GW * z)}:{round(GH * z)}:force_original_aspect_ratio=increase:flags=lanczos,"
                   f"crop={GW}:{GH}:(iw-ow)*{fx}:(ih-oh)*{fy},setsar=1" +
                   (f",split[m{i}][h{i}];[m{i}]trim=start={loop},setpts=PTS-STARTPTS,fps={FPS}[mm{i}];[h{i}]trim=end={loop},fps={FPS}[hh{i}];"
                    f"[mm{i}][hh{i}]xfade=duration={loop}:offset={cut['seconds'] - loop}" if loop else "") + f"[c{i}];")
    n_cuts = len(cuts)
    joined = "".join(f"[c{i}]" for i in range(n_cuts)) + f"concat=n={n_cuts}[g];"
    vf = (scaled + joined +
          f"color={PAGE}:s={W}x{H}:r={FPS}:d={secs}[bg];[bg][g]overlay={x}:{B}:shortest=1[a];"
          f"color={PAGE}:s={W}x{H}:r={FPS}:d={secs}[bg2];[a][{n_cuts}:v]alphamerge[am];[bg2][am]overlay=0:0:shortest=1[b];"
          f"[b][{n_cuts + 1}:v]overlay=0:0:format=auto,format=yuv420p[v]")
    base = ["ffmpeg", "-y", "-v", "error", *src, "-loop", "1", "-i", mask, "-loop", "1", "-i", frame,
            "-filter_complex", vf, "-map", "[v]", "-an", "-t", str(secs)]
    mp4 = os.path.join(OUT, name + ".mp4")
    subprocess.run(base + ["-c:v", "libx264", "-preset", "slow", "-crf", "20", "-movflags", "+faststart", mp4], check=True)
    if webm:
        subprocess.run(["ffmpeg", "-y", "-v", "error", "-i", mp4, "-c:v", "libvpx-vp9", "-crf", "32", "-b:v", "0", "-row-mt", "1",
                        os.path.join(OUT, name + ".webm")], check=True)
    subprocess.run(["ffmpeg", "-y", "-v", "error", "-ss", str(secs / 2), "-i", mp4, "-frames:v", "1",
                    os.path.join(OUT, "stills", name + ".png")], check=True)
    print(name, "mp4 %.1f MB" % (os.path.getsize(mp4) / 1e6), "webm %.1f MB" % (os.path.getsize(mp4[:-3] + "webm") / 1e6) if webm else "")


def main():
    for d in ("frames", "stills"):
        os.makedirs(os.path.join(OUT, d), exist_ok=True)
    cards = json.load(open(os.path.join(HERE, "cards.json"), encoding="utf8"))
    want = [int(a) for a in sys.argv[1:]] or range(1, len(cards) + 1)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        for n in want:
            build(n, cards[n - 1], tmp)


if __name__ == "__main__":
    main()
