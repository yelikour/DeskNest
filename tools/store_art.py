#!/usr/bin/env python3
"""Build the Steam / itch.io store kit from the game's own art and type.

    python tools/store_art.py                 -> everything below, labelled as the demo edition
    python tools/store_art.py --edition full  -> the same set without the DEMO labels
    python tools/store_art.py --only logo     -> one group: logo, capsules, library, icons, page

What comes out (store/kit/common/ and store/kit/<edition>/):
  logo.png, logo-white.png    transparent wordmarks on a 1280x720 canvas (the library logo)
  header-capsule 920x430      small-capsule 462x174     main-capsule 1232x706
  vertical-capsule 748x896    library-capsule 600x900   library-header 920x430
  library-hero 3840x1240     page-background 1438x810   itch-cover 630x500
  client-icon.png / .ico      512x512                   community-icon.jpg 184x184

The characters are real outfits, rasterised by the game from its SVG pieces at four times their
in-game size (--render-looks), so the art always matches what ships. Capsules carry only the name
and the DEMO label, as Steam's asset rules ask. Needs Pillow 10 or newer, numpy and DESKNEST_GODOT
(tools/dev-env.sh sets it); the fonts are the ones Windows ships with.
"""

import argparse
import math
import struct
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[1]
KIT = ROOT / "store" / "kit"
LOOKS = ROOT / "build" / "store" / "looks"
FONT_DIR = Path("C:/Windows/Fonts")

PURPLE = (124, 108, 240)
DEEP = (74, 63, 181)
INK = (42, 35, 66)
LAVENDER = (239, 233, 255)
BLUSH_BG = (255, 228, 236)
CREAM = (255, 241, 221)
CREAM_EDGE = (233, 214, 190)
PINK = (255, 159, 176)
MINT = (127, 209, 174)
SKY = (142, 202, 232)
SUN = (255, 209, 102)
HAIR = (106, 90, 205)
SKIN = (255, 233, 220)
NEST = (201, 138, 75)
NEST_DARK = (168, 106, 48)

ROUNDED = "ARLRDBD.TTF"                # Arial Rounded MT Bold: the wordmark
LABEL = "HarmonyOS_Sans_SC_Bold.ttf"   # small labels


def font(name, size):
    return ImageFont.truetype(str(FONT_DIR / name), max(1, int(round(size))))


def save(im, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    if path.suffix.lower() == ".jpg":
        im.convert("RGB").save(path, quality=92, optimize=True)
    else:
        im.save(path, optimize=True)
    print(f"  {path.relative_to(ROOT).as_posix()}  {im.size[0]}x{im.size[1]}")


# ---- brand -------------------------------------------------------------------------------

def mark(size):
    """The buddy-in-a-nest head from the app icon, drawn on a 400-unit grid with 4x oversampling."""
    s = size * 4
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)

    def box(x0, y0, x1, y1):
        return [x0 * s / 400, y0 * s / 400, x1 * s / 400, y1 * s / 400]

    d.pieslice(box(30, 246, 370, 398), 0, 180, fill=NEST)
    d.rounded_rectangle(box(30, 250, 370, 296), 13 * s / 400, fill=NEST)
    d.arc(box(52, 284, 348, 372), 15, 165, fill=NEST_DARK, width=9 * s // 400)
    d.arc(box(78, 298, 322, 372), 15, 165, fill=NEST_DARK, width=9 * s // 400)
    d.ellipse(box(50, 190, 118, 262), fill=SKIN)
    d.ellipse(box(282, 190, 350, 262), fill=SKIN)
    d.ellipse(box(70, 52, 330, 312), fill=SKIN)
    d.pieslice(box(62, 40, 338, 316), 180, 360, fill=HAIR)
    for cx, cy, r in ((104, 200, 50), (168, 194, 52), (236, 196, 52), (298, 204, 48)):
        d.ellipse(box(cx - r, cy - r, cx + r, cy + r), fill=HAIR)
    d.ellipse(box(186, 6, 214, 64), fill=HAIR)
    d.ellipse(box(144, 170, 180, 228), fill=INK)
    d.ellipse(box(220, 170, 256, 228), fill=INK)
    d.ellipse(box(152, 178, 166, 192), fill=(255, 255, 255))
    d.ellipse(box(228, 178, 242, 192), fill=(255, 255, 255))
    blush = Image.new("RGBA", im.size, (0, 0, 0, 0))
    bd = ImageDraw.Draw(blush)
    bd.ellipse(box(108, 212, 152, 236), fill=PINK + (190,))
    bd.ellipse(box(248, 212, 292, 236), fill=PINK + (190,))
    im.alpha_composite(blush)
    d.arc(box(174, 204, 226, 250), 15, 165, fill=INK, width=9 * s // 400)
    return im.resize((size, size), Image.LANCZOS)


def wordmark(height, white=False):
    """Mark plus "DeskNest" set in Arial Rounded MT Bold; `height` is the word's cap height."""
    size = height * 1.42
    f = font(ROUNDED, size)
    desk_col = (255, 255, 255) if white else INK
    nest_col = (255, 255, 255) if white else PURPLE
    w_desk = f.getlength("Desk")
    w_nest = f.getlength("Nest")
    mark_size = int(height * 1.24)
    gap = int(height * 0.26)
    width = mark_size + gap + int(w_desk + w_nest) + 8
    top = int(size * 0.30)
    im = Image.new("RGBA", (width, mark_size + top + 6), (0, 0, 0, 0))
    im.alpha_composite(mark(mark_size), (0, top + 2))
    d = ImageDraw.Draw(im)
    baseline = top + mark_size - 5
    d.text((mark_size + gap, baseline), "Desk", font=f, fill=desk_col, anchor="ls")
    d.text((mark_size + gap + w_desk, baseline), "Nest", font=f, fill=nest_col, anchor="ls")
    bbox = im.getbbox()
    return im.crop((max(0, bbox[0] - 4), max(0, bbox[1] - 4), min(im.width, bbox[2] + 4), min(im.height, bbox[3] + 4)))


def pill(text, height, fill=PURPLE, colour=(255, 255, 255)):
    """A rounded label, drawn at 4x and reduced so its edge stays smooth at any size."""
    k = 4
    f = font(ROUNDED, height * 0.74)
    w = f.getlength(text)
    pad_x = height * 0.62
    width = int(w + 2 * pad_x)
    im = Image.new("RGBA", (width * k, int(height * k)), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([k, k, im.width - k - 1, im.height - k - 1], (height / 2 - 0.5) * k, fill=fill)
    im = im.resize((width, int(height)), Image.LANCZOS)
    d = ImageDraw.Draw(im)
    d.text((im.width / 2, im.height / 2 + 1), text, font=f, fill=colour, anchor="mm")
    return im


def logo_library(white=False):
    """The 1280x720 transparent library logo: the lockup, as wide as allowed."""
    wm = wordmark(300, white)
    scale = 1270 / wm.width
    wm = wm.resize((1270, int(wm.height * scale)), Image.LANCZOS)
    im = Image.new("RGBA", (1280, 720), (0, 0, 0, 0))
    im.alpha_composite(wm, (5, (720 - wm.height) // 2))
    return im


# ---- backgrounds -------------------------------------------------------------------------

def glow(w, h, cx, cy, r, soft=0.6):
    """Smooth radial falloff, 1 in the core and 0 outside `r`."""
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float32)
    dist = np.sqrt((xs - cx) ** 2 + (ys - cy) ** 2) / r
    a = np.clip(1 - (dist - (1 - soft)) / soft, 0, 1)
    return a * a * (3 - 2 * a)


def wallpaper(w, h, blobs=None, seed=3):
    """Lavender-to-blush gradient with soft pastel blobs: the trailer's desktop, without the windows."""
    top, bottom = np.array(LAVENDER, np.float32), np.array(BLUSH_BG, np.float32)
    t = np.linspace(0, 1, h, dtype=np.float32)[:, None, None]
    img = top * (1 - t) + bottom * t
    img = np.repeat(img, w, axis=1)
    if blobs is None:
        blobs = [(0.16, 0.30, 0.42, PURPLE, 0.20), (0.88, 0.22, 0.38, PINK, 0.22), (0.62, 0.86, 0.46, MINT, 0.17)]
    for fx, fy, fr, colour, alpha in blobs:
        a = glow(w, h, fx * w, fy * h, fr * min(w, h))[..., None] * alpha
        img = img * (1 - a) + np.array(colour, np.float32) * a
    return Image.fromarray(np.clip(img, 0, 255).astype(np.uint8), "RGB")


def sparkle(draw, x, y, r, colour=(255, 255, 255, 230)):
    k = r * 0.30
    draw.polygon([(x, y - r), (x + k, y - k), (x + r, y), (x + k, y + k), (x, y + r), (x - k, y + k), (x - r, y), (x - k, y - k)], fill=colour)


class Scene:
    """A capsule under construction: wallpaper, then characters, a desk strip, decorations, logo, label."""

    def __init__(self, w, h, blobs=None):
        self.w, self.h = w, h
        self.im = wallpaper(w, h, blobs).convert("RGBA")
        self.chars = []   # (look, height, x of the feet, y of the feet, flip)
        self.sparkles = []
        self.desk = 0

    def character(self, look, height, x, y, flip=False):
        self.chars.append((look, height, x, y, flip))
        return self

    def star(self, x, y, r):
        self.sparkles.append((x, y, r))
        return self

    def render(self):
        w, h = self.w, self.h
        deco = Image.new("RGBA", (w * 2, h * 2), (0, 0, 0, 0))
        dd = ImageDraw.Draw(deco)
        if self.desk:
            top = h - self.desk
            dd.rectangle([0, top * 2, w * 2, h * 2], fill=CREAM + (255,))
            dd.rectangle([0, top * 2, w * 2, top * 2 + 5], fill=CREAM_EDGE + (255,))
        for x, y, r in self.sparkles:
            sparkle(dd, x * 2, y * 2, r * 2)
        shadows = Image.new("RGBA", (w * 2, h * 2), (0, 0, 0, 0))
        sd = ImageDraw.Draw(shadows)
        for look, height, x, y, _ in self.chars:
            rx = height * 0.24
            sd.ellipse([(x - rx) * 2, (y - rx * 0.28) * 2, (x + rx) * 2, (y + rx * 0.28) * 2], fill=(70, 40, 110, 110))
        shadows = shadows.filter(ImageFilter.GaussianBlur(radius=max(2, h / 160)))
        deco.alpha_composite(shadows)
        self.im.alpha_composite(deco.resize((w, h), Image.LANCZOS))
        for look, height, x, y, flip in self.chars:
            char = character(look, height, flip)
            self.im.alpha_composite(char, (int(x - char.width / 2), int(y - char.height + 2)))
        return self.im

    def paste(self, layer, x, y):
        self.im.alpha_composite(layer, (int(x), int(y)))
        return self


_cache = {}


def character(look, height, flip=False):
    """A rendered outfit scaled so the character stands `height` pixels tall, feet on the bottom edge."""
    if look not in _cache:
        path = LOOKS / f"{look}.png"
        if not path.exists():
            sys.exit(f"{path} is missing; run with --render first")
        _cache[look] = Image.open(path).convert("RGBA")
    src = _cache[look]
    body = src.crop(src.getbbox())
    scale = height / body.height
    im = body.resize((max(1, int(body.width * scale)), max(1, int(height))), Image.LANCZOS)
    return im.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if flip else im


# ---- pieces ------------------------------------------------------------------------------

def render_looks(godot):
    """Ask the game to rasterise store/looks.json at 4x into build/store/looks."""
    out = LOOKS.as_posix()
    run = subprocess.run([godot, "--headless", "--path", str(ROOT), "--", f"--render-looks={out}"],
                         capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
    lines = [ln for ln in (run.stdout + run.stderr).splitlines() if "looks exported" in ln or "ERROR" in ln]
    print("\n".join(lines) or run.stdout[-300:] + run.stderr[-300:])
    if not lines or "ERROR" in lines[-1]:
        sys.exit("rendering the outfits failed")


def framed_logo(scene, x, y, height, demo):
    """Wordmark at (x, y) with the DEMO pill under its left end, clear of the cast on the right."""
    wm = wordmark(height)
    scene.paste(wm, x, y)
    if demo:
        p = pill("DEMO", height * 0.62)
        scene.paste(p, x + height * 0.9, y + wm.height + height * 0.16)


def centred_logo(scene, y, height, demo):
    wm = wordmark(height)
    x = (scene.w - wm.width) / 2
    scene.paste(wm, x, y)
    if demo:
        p = pill("DEMO", height * 0.56)
        scene.paste(p, (scene.w - p.width) / 2, y + wm.height + height * 0.22)


def capsules(edition, demo):
    out = KIT / edition
    # Header 920x430: name top-left, three buddies on a desk to the right.
    s = Scene(920, 430).character("sunny", 236, 566, 392).character("hero", 318, 690, 396).character("bunny", 272, 852, 394, flip=True)
    s.desk, s.sparkles = 40, [(520, 120, 13), (872, 70, 10), (612, 250, 8)]
    framed_logo(s, 44, 44, 66, demo)
    save(s.render().convert("RGB"), out / "header-capsule.png")

    # Small 462x174: shown at a few hundred pixels wide, so the logo nearly fills it and nothing else competes.
    s = Scene(462, 174)
    s.sparkles = [(44, 40, 9), (418, 136, 8)]
    wm = wordmark(40)
    s.paste(wm, (462 - wm.width) / 2, 26 if demo else 52)
    if demo:
        p = pill("DEMO", 27)
        s.paste(p, (462 - p.width) / 2, 26 + wm.height + 2)
    save(s.render().convert("RGB"), out / "small-capsule.png")

    # Main 1232x706: room for four.
    s = Scene(1232, 706).character("scholar", 380, 640, 640).character("sunny", 430, 790, 652).character("hero", 548, 968, 660).character("bunny", 468, 1150, 654, flip=True)
    s.desk, s.sparkles = 66, [(700, 190, 17), (1180, 120, 13), (860, 330, 11), (1130, 300, 9)]
    framed_logo(s, 58, 56, 96, demo)
    save(s.render().convert("RGB"), out / "main-capsule.png")

    # Vertical 748x896.
    s = Scene(748, 896).character("bunny", 450, 172, 812).character("fox", 460, 584, 814, flip=True).character("hero", 590, 374, 830)
    s.desk, s.sparkles = 84, [(110, 330, 16), (650, 300, 13), (84, 560, 10), (668, 590, 10)]
    centred_logo(s, 64, 74, demo)
    save(s.render().convert("RGB"), out / "vertical-capsule.png")

    # Library capsule 600x900.
    s = Scene(600, 900).character("sunny", 400, 136, 820).character("bunny", 420, 470, 824, flip=True).character("hero", 540, 302, 840)
    s.desk, s.sparkles = 60, [(80, 380, 13), (530, 350, 11), (92, 620, 9)]
    centred_logo(s, 70, 60, demo)
    save(s.render().convert("RGB"), out / "library-capsule.png")


def library(demo_unused=None):
    out = KIT / "common"
    # Library header 920x430: no text, the client's logo sits over the left half.
    s = Scene(920, 430).character("sunny", 250, 540, 400).character("hero", 330, 700, 404).character("bunny", 286, 852, 402, flip=True)
    s.desk, s.sparkles = 40, [(500, 110, 13), (872, 70, 10), (612, 240, 8)]
    save(s.render().convert("RGB"), out / "library-header.png")

    # Library hero 3840x1240: the centre 860x380 is covered by the logo, so the cast stands to the sides.
    s = Scene(3840, 1240).character("sunny", 740, 300, 1136).character("scholar", 860, 720, 1140).character("bunny", 960, 1160, 1144) \
                           .character("hero", 1000, 2800, 1150).character("fox", 920, 3360, 1140, flip=True)
    s.desk, s.sparkles = 120, [(1100, 220, 24), (2680, 220, 24), (560, 480, 17), (3220, 480, 17), (3640, 200, 15), (180, 230, 14)]
    save(s.render().convert("RGB"), out / "library-hero.png")

    save(logo_library(False), out / "logo.png")
    save(logo_library(True), out / "logo-white.png")


def icons(edition):
    out = KIT / edition
    # Client icon: the app icon's gradient tile with the buddy, at 2x then downsampled.
    for side in (512,):
        tile = Image.new("RGBA", (side * 2, side * 2), (0, 0, 0, 0))
        d = ImageDraw.Draw(tile)
        d.rounded_rectangle([0, 0, side * 2 - 1, side * 2 - 1], side * 2 * 0.235, fill=PURPLE)
        grad = Image.new("RGBA", (1, side * 2))
        for y in range(side * 2):
            k = y / (side * 2)
            grad.putpixel((0, y), tuple(int(PURPLE[i] * (1 - k) + DEEP[i] * k) for i in range(3)) + (255,))
        grad = grad.resize((side * 2, side * 2))
        mask = Image.new("L", (side * 2, side * 2), 0)
        ImageDraw.Draw(mask).rounded_rectangle([0, 0, side * 2 - 1, side * 2 - 1], side * 2 * 0.235, fill=255)
        tile.paste(grad, (0, 0), mask)
        tile.alpha_composite(mark(int(side * 2 * 0.84)), (int(side * 2 * 0.08), int(side * 2 * 0.07)))
        dec = Image.new("RGBA", tile.size, (0, 0, 0, 0))
        sparkle(ImageDraw.Draw(dec), side * 1.82, side * 0.30, side * 0.12)
        sparkle(ImageDraw.Draw(dec), side * 0.22, side * 1.60, side * 0.08)
        tile.alpha_composite(dec)
        big = tile.resize((side, side), Image.LANCZOS)
        save(big, out / "client-icon.png")
        # ICO: PNG payloads for 16..256, Windows picks the best fit.
        sizes = [16, 24, 32, 48, 64, 128, 256]
        payloads = []
        for n in sizes:
            from io import BytesIO
            buf = BytesIO()
            big.resize((n, n), Image.LANCZOS).save(buf, "PNG")
            payloads.append(buf.getvalue())
        header = struct.pack("<HHH", 0, 1, len(sizes))
        entries, blob, offset = b"", b"", 6 + 16 * len(sizes)
        for n, data in zip(sizes, payloads):
            entries += struct.pack("<BBBBHHII", 0 if n >= 256 else n, 0 if n >= 256 else n, 0, 0, 1, 32, len(data), offset)
            blob += data
            offset += len(data)
        (out / "client-icon.ico").write_bytes(header + entries + blob)
        print(f"  {(out / 'client-icon.ico').relative_to(ROOT).as_posix()}  {len(sizes)} sizes")
        # Community icon 184x184 JPG: same tile, full-bleed so JPEG's lack of alpha does not show.
        bg = Image.new("RGB", (side, side), LAVENDER)
        bg.paste(big, (0, 0), big)
        save(bg.resize((184, 184), Image.LANCZOS), out / "community-icon.jpg")


def page_and_itch(edition, demo):
    out = KIT / edition
    # Page background 1438x810: calm wallpaper with two buddies in the corners, clear of the centre.
    s = Scene(1438, 810, blobs=[(0.20, 0.35, 0.45, PURPLE, 0.16), (0.85, 0.30, 0.42, PINK, 0.16)]).character("fox", 300, 150, 800, flip=True).character("bunny", 300, 1300, 800)
    s.sparkles = [(380, 160, 12), (1080, 150, 12)]
    save(s.render().convert("RGB"), out / "page-background.png")

    # itch.io cover 630x500.
    s = Scene(630, 500).character("bunny", 250, 160, 456).character("fox", 250, 474, 456, flip=True).character("hero", 330, 316, 470)
    s.desk, s.sparkles = 46, [(90, 230, 10), (548, 230, 10)]
    centred_logo(s, 44, 48, demo)
    save(s.render().convert("RGB"), out / "itch-cover.png")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--edition", choices=["demo", "full"], default="demo")
    parser.add_argument("--only", default="all", help="logo, capsules, library, icons, page or all")
    parser.add_argument("--render", action="store_true", help="re-rasterise the outfits with the game first")
    args = parser.parse_args()
    godot = None
    if args.render or not (LOOKS / "hero.png").exists():
        import os
        godot = os.environ.get("DESKNEST_GODOT") or shutil_which()
        if not godot:
            sys.exit("DESKNEST_GODOT is not set; source tools/dev-env.sh first")
        render_looks(godot)
    demo = args.edition == "demo"
    groups = {
        "capsules": lambda: capsules(args.edition, demo),
        "library": library,
        "icons": lambda: icons(args.edition),
        "page": lambda: page_and_itch(args.edition, demo),
    }
    for name, run in groups.items():
        if args.only in ("all", name):
            print(f"[{args.edition}] {name}")
            run()
    # A transparent logo for docs and the README, in the branding folder the game and trailer read.
    branding = ROOT / "assets" / "branding"
    branding.mkdir(parents=True, exist_ok=True)
    save(wordmark(300, True), branding / "logo-white.png")
    save(wordmark(300, False), branding / "logo.png")


def shutil_which():
    import shutil
    return shutil.which("godot") or shutil.which("godot4")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
