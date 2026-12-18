"""The store page in every language the game has: Steam's text files and the seven cards with translated titles.

    python tools/store-page/localize.py text            docs/.../text/localized/upload/storepage_1421499_<language>.json
    python tools/store-page/localize.py stills          one still per card and language, to check the titles
    python tools/store-page/localize.py cards [language...]   the card clips, ../StoreCards/localized/<language>

The words are in docs/steam-store/store-page/text/localized/store_page.txt. Upload the files on the Localization tab.
"""
import json, os, sys, tempfile
import cards
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.boundsPen import BoundsPen
from fontTools.ttLib import TTFont

TEXT = os.path.join(cards.ROOT, "docs/steam-store/store-page/text/localized")
CLIPS = os.path.join(cards.ROOT, "../StoreCards/localized")
ABOVE = {"caron": "ČčĎĚěŇňŘřŤŠšŽž", "breve": "ĂăĞğ", "dot": "Żżİ", "acute": "ĆćŃńŚśŹź", "ring": "Ůů", "double": "ŐőŰű"}
BELOW = {"ogonek": "ĄąĘę", "comma": "ȘșȚț", "cedilla": "Şş"}
BASE = str.maketrans("ČčĎďĚěŇňŘřŤťŠšŽžĂăĞğŻżİıĆćŃńŚśŹźŮůŐőŰűĄąĘęȘșȚțŞşŁł", "CcDdEeNnRrTtSsZzAaGgZzIICcNnSsZzUuOoUuAaEeSsTtSsLl")


def blocks():
    """{language: its 19 lines}"""
    out = {}
    for block in open(os.path.join(TEXT, "store_page.txt"), encoding="utf8").read().split("\n## ")[1:]:
        lines = block.strip().split("\n")
        assert len(lines) == 20, (lines[0], len(lines))
        out[lines[0]] = lines[1:]
    return out


def about(lines):
    slugs = [c["slug"] for c in json.load(open(os.path.join(cards.HERE, "cards.json"), encoding="utf8"))]
    body = "".join(f"[p][img src=&quot;{{STEAM_APP_IMAGE}}/extras/card_{n}_{slug}&quot;][/img][/p][p]{text}[/p]"
                   for n, (slug, text) in enumerate(zip(slugs, lines[1:8]), 1))
    return body + f"[p][b]{lines[8]}[/b][/p][p]{lines[9]}[/p][p][b]{lines[10]}[/b][/p][p]{lines[11]}[/p]"


def extended_font(path):
    """The card font plus the letters it lacks, each its plain letter with a mark. The font in the repo is not touched"""
    font = TTFont(cards.FONT)
    glyphs, cmap = font.getGlyphSet(), font.getBestCmap()

    def shape(char, pen, flip=None, dx=0, dy=0, scale=1):
        rec = DecomposingRecordingPen(glyphs)
        glyphs[cmap[ord(char)]].draw(rec)
        rec.replay(TransformPen(pen, (scale, 0, 0, -scale if flip else scale, dx, dy)))

    def bounds(char):
        b = BoundsPen(glyphs)
        glyphs[cmap[ord(char)]].draw(b)
        return b.bounds

    def mark(char, pen, cx, bottom, flip=False, scale=1):
        x0, y0, x1, y1 = bounds(char)
        shape(char, pen, flip, cx - scale * (x0 + x1) / 2, bottom + scale * (y1 if flip else -y0), scale)

    def poly(pen, points):
        pen.moveTo(points[0])
        for p in points[1:]:
            pen.lineTo(p)
        pen.closePath()

    def ring(pen, cx, cy, r, inner):
        import math
        turn = [2 * math.pi * i / 24 for i in range(24)]
        poly(pen, [(cx + r * math.cos(-a), cy + r * math.sin(-a)) for a in turn])
        if inner:
            poly(pen, [(cx + inner * math.cos(a), cy + inner * math.sin(a)) for a in turn])

    def breve(pen, cx, y):
        import math
        arc = [math.pi * (1 + i / 12) for i in range(13)]
        poly(pen, ([(cx + 150 * math.cos(a), y + 125 + 125 * math.sin(a)) for a in arc] +
                   [(cx + 90 * math.cos(a), y + 135 + 70 * math.sin(a)) for a in reversed(arc)])[::-1])

    made = {}
    for kind, letters in {**ABOVE, **BELOW, "stroke": "Łł", "apostrophe": "ďť", "plain": "ı"}.items():
        for letter in letters:
            if ord(letter) in cmap:
                continue
            base = letter.translate(BASE)
            pen = TTGlyphPen(None)
            shape(base, pen)
            x0, _, x1, _ = bounds(base)
            cx, top = (x0 + x1) / 2 + 45, 755
            if kind == "caron": mark("ˆ", pen, cx, top, flip=True)
            if kind == "acute": mark("´", pen, cx + 20, top)
            if kind == "double": mark("´", pen, cx - 75, top); mark("´", pen, cx + 110, top)
            if kind == "dot": ring(pen, cx, top + 75, 75, 0)
            if kind == "ring": ring(pen, cx, top + 95, 95, 48)
            if kind == "breve": breve(pen, cx, top)
            if kind == "cedilla": mark("¸", pen, cx - 95, -125)
            if kind == "comma": mark(",", pen, cx - 100, -235, scale=.7)
            if kind == "ogonek": poly(pen, [(x1 - 210, 20), (x1 - 250, -90), (x1 - 190, -170), (x1 - 70, -165), (x1 - 80, -105), (x1 - 160, -105), (x1 - 170, -60), (x1 - 110, 20)][::-1])
            if kind == "stroke": poly(pen, [(x0 - 5, 285), (x0 + 15, 375), (x0 + 345, 515), (x0 + 325, 425)])
            if kind == "apostrophe": mark("'", pen, x1 + 20, 520, scale=.8)
            made[letter] = (pen.glyph(), glyphs[cmap[ord(base)]].width + (90 if kind == "apostrophe" else 0))
    order = font.getGlyphOrder()
    for letter, (glyph, width) in made.items():
        name = "uni%04X" % ord(letter)
        order.append(name)
        font["glyf"][name] = glyph
        glyph.recalcBounds(font["glyf"])
        font["hmtx"][name] = (width, getattr(glyph, "xMin", 0))
        for table in font["cmap"].tables:
            if table.isUnicode():
                table.cmap[ord(letter)] = name
    font.setGlyphOrder(order)
    for extra in ("VDMX", "kern"):
        if extra in font:
            del font[extra]
    font.save(path)


def titled(language, lines):
    for n, card in enumerate(json.load(open(os.path.join(cards.HERE, "cards.json"), encoding="utf8")), 1):
        title = lines[11 + n]
        if language == "turkish":  # the font draws every letter as a capital, and a Turkish i keeps its dot
            title = title.replace("i", "İ")
        yield n, {**card, "title": title, "fit": True}


def main():
    what, every = sys.argv[1], blocks()
    if what == "text":
        os.makedirs(os.path.join(TEXT, "upload"), exist_ok=True)
        for language, lines in every.items():
            with open(os.path.join(TEXT, "upload", f"storepage_1421499_{language}.json"), "w", encoding="utf8", newline="\n") as f:
                json.dump({"itemid": "1421499", "language": language, "app[content][about]": about(lines),
                           "app[content][short_description]": lines[0]}, f, ensure_ascii=False, indent=1)
            print(language, "short", len(lines[0]), "about", len(about(lines)))
        return
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        cards.FONT = os.path.join(tmp, "card.ttf").replace("\\", "/")
        extended = cards.FONT
        cards.FONT = os.path.join(cards.HERE, "jcandlestickbold.ttf")
        extended_font(extended)
        cards.FONT = extended
        for language in sys.argv[2:] or [l for l in every if l != "english"]:
            cards.OUT = os.path.join(CLIPS, language)
            for d in ("frames", "stills"):
                os.makedirs(os.path.join(cards.OUT, d), exist_ok=True)
            for n, card in titled(language, every[language]):
                if what == "stills":
                    cards.shoot(cards.frame_html(card), os.path.join(cards.OUT, "frames", f"card_{n}.png"), tmp)
                else:
                    cards.build(n, card, tmp, webm=False)
            print(language, "done", flush=True)


if __name__ == "__main__":
    main()
