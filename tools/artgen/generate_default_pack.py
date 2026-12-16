#!/usr/bin/env python3
"""Deterministic generator for the DeskNest bundled "default" art pack.

Writes every SVG under assets/packs/default (parts, expressions, emotes, props),
then rewrites pack.json (keeping the existing non-part fields untouched) and
names.json (display names, zh-CN + en).

Run from the project root:
    python tools/artgen/generate_default_pack.py

Style rules: 256x256 sprite space, feet at y=240, head circle centre (128, 92)
r=54, flat fills with a 2.5px outline in the channel's ...Dark token. Colour
tokens ({{tint}}, {{skin}}, ...) are emitted verbatim - DeskNest substitutes
them per character. No f-strings are used for SVG text so the double braces
survive (an f-string would collapse {{tint}} to {tint}).
"""

import json
import math
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PACK_DIR = ROOT / "assets" / "packs" / "default"

# ---------------------------------------------------------------------------
# SVG plumbing
# ---------------------------------------------------------------------------

TINT = "{{tint}}"
TDARK = "{{tintDark}}"
SKIN = "{{skin}}"
SKIND = "{{skinDark}}"
HAIR = "{{hair}}"
HAIRD = "{{hairDark}}"
EYE = "{{eye}}"
EYED = "{{eyeDark}}"
ACC = "{{accent}}"
ACCD = "{{accentDark}}"


def num(v):
    s = ("%.2f" % float(v)).rstrip("0").rstrip(".")
    return s if s else "0"


def fs(fill, stroke, sw=2.5):
    """fill + stroke presentation attributes, starter style."""
    return ('fill="%s" stroke="%s" stroke-width="%s" '
            'stroke-linejoin="round" stroke-linecap="round"' % (fill, stroke, num(sw)))


def so(stroke, sw=2.5, opacity=None):
    """stroke-only attributes (plain line art)."""
    out = ('fill="none" stroke="%s" stroke-width="%s" '
           'stroke-linecap="round" stroke-linejoin="round"' % (stroke, num(sw)))
    if opacity is not None:
        out += ' opacity="%s"' % num(opacity)
    return out


def P(d, fill, stroke=None, sw=2.5, opacity=None):
    op = "" if opacity is None else ' opacity="%s"' % num(opacity)
    st = "" if stroke is None else fs(fill, stroke, sw)
    if stroke is None:
        return '  <path d="%s" fill="%s"%s%s/>' % (d, fill, op, "")
    return '  <path d="%s" %s%s/>' % (d, st, op)


def PD(d, stroke, sw=2.5, opacity=None):
    """stroke-only path"""
    return '  <path d="%s" %s/>' % (d, so(stroke, sw, opacity))


def PF(d, fill, opacity=None):
    """plain filled path, no stroke"""
    op = "" if opacity is None else ' opacity="%s"' % num(opacity)
    return '  <path d="%s" fill="%s"%s/>' % (d, fill, op)


def C(cx, cy, r, fill, stroke=None, sw=2.5, opacity=None):
    op = "" if opacity is None else ' opacity="%s"' % num(opacity)
    st = "" if stroke is None else ' stroke="%s" stroke-width="%s"' % (stroke, num(sw))
    return '  <circle cx="%s" cy="%s" r="%s" fill="%s"%s%s/>' % (num(cx), num(cy), num(r), fill, st, op)


def EL(cx, cy, rx, ry, fill, stroke=None, sw=2.5, opacity=None):
    op = "" if opacity is None else ' opacity="%s"' % num(opacity)
    st = "" if stroke is None else ' stroke="%s" stroke-width="%s" stroke-linejoin="round"' % (stroke, num(sw))
    return '  <ellipse cx="%s" cy="%s" rx="%s" ry="%s" fill="%s"%s%s/>' % (
        num(cx), num(cy), num(rx), num(ry), fill, st, op)


def RC(x, y, w, h, rx, fill, stroke=None, sw=2.5, opacity=None):
    op = "" if opacity is None else ' opacity="%s"' % num(opacity)
    st = "" if stroke is None else (' stroke="%s" stroke-width="%s" stroke-linejoin="round" '
                                    'stroke-linecap="round"' % (stroke, num(sw)))
    return '  <rect x="%s" y="%s" width="%s" height="%s" rx="%s" fill="%s"%s%s/>' % (
        num(x), num(y), num(w), num(h), num(rx), fill, st, op)


def RCO(x, y, w, h, rx, stroke, sw=2.5, opacity=None):
    """stroke-only rect"""
    op = "" if opacity is None else ' opacity="%s"' % num(opacity)
    return ('  <rect x="%s" y="%s" width="%s" height="%s" rx="%s" fill="none" stroke="%s" '
            'stroke-width="%s" stroke-linejoin="round"%s/>' % (num(x), num(y), num(w), num(h), num(rx), stroke, num(sw), op))


def PL(points, stroke, sw=2.5, opacity=None):
    op = "" if opacity is None else ' opacity="%s"' % num(opacity)
    return '  <polyline points="%s" %s%s/>' % (points, so(stroke, sw), op)


def mirror(inner):
    """Reflect a left-side element to the right side around x = 128."""
    return '<g transform="translate(256,0) scale(-1,1)">' + inner + "</g>"


def star(cx, cy, r_out, r_in, points=5, rot=-90):
    pts = []
    for i in range(points * 2):
        r = r_out if i % 2 == 0 else r_in
        a = math.radians(rot + 180.0 * i / points)
        pts.append("%s %s" % (num(round(cx + r * math.cos(a), 2)), num(round(cy + r * math.sin(a), 2))))
    return "M" + " L".join(pts) + " Z"


def heart(cx, cy, s):
    """Heart path centred on (cx, cy), roughly s px wide half."""
    x = lambda dx: num(round(cx + dx * s, 2))
    y = lambda dy: num(round(cy + dy * s, 2))
    return ("M%s %s "
            "C%s %s %s %s %s %s "
            "C%s %s %s %s %s %s "
            "C%s %s %s %s %s %s "
            "C%s %s %s %s %s %s "
            "C%s %s %s %s %s %s Z") % (
        x(0), y(0.85),
        x(-1.2), y(0.15), x(-1.15), y(-0.9), x(-0.45), y(-0.9),
        x(-0.12), y(-0.9), x(0), y(-0.62), x(0), y(-0.5),
        x(0), y(-0.62), x(0.12), y(-0.9), x(0.45), y(-0.9),
        x(1.15), y(-0.9), x(1.2), y(0.15), x(0), y(0.85),
        x(0), y(0.85), x(0), y(0.85), x(0), y(0.85))


def sparkle4(cx, cy, s):
    """4-point sparkle (curved diamond star)."""
    x = lambda dx: num(round(cx + dx * s, 2))
    y = lambda dy: num(round(cy + dy * s, 2))
    return ("M%s %s Q%s %s %s %s Q%s %s %s %s Q%s %s %s %s Q%s %s %s %s Z") % (
        x(0), y(-1), x(0.22), y(-0.22), x(1), y(0),
        x(0.22), y(0.22), x(0), y(1),
        x(-0.22), y(0.22), x(-1), y(0),
        x(-0.22), y(-0.22), x(0), y(-1))


def spiral_pts(cx, cy, r0, r1, turns, steps=44):
    pts = []
    for i in range(steps + 1):
        t = float(i) / steps
        a = 2 * math.pi * turns * t
        r = r0 + (r1 - r0) * t
        pts.append("%s %s" % (num(round(cx + r * math.cos(a), 1)), num(round(cy + r * math.sin(a), 1))))
    return " ".join(pts)


def svg(body, w=256, h=256):
    return ('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %d %d">\n'
            % (w, h, w, h)) + body.rstrip("\n") + "\n</svg>\n"


# ---------------------------------------------------------------------------
# The 13 starter parts, carried over verbatim from the original pack.
# ---------------------------------------------------------------------------

STARTER_BODY_CHIBI = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <rect x="104" y="186" width="21" height="54" rx="10" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
  <rect x="131" y="186" width="21" height="54" rx="10" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
  <path d="M104 140 C112 134 144 134 152 140 L159 186 C160 196 155 201 146 201 L110 201 C101 201 96 196 97 186 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
</svg>
"""

STARTER_FACE_ROUND = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <circle cx="128" cy="92" r="54" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5"/>
</svg>
"""

STARTER_EYES_DOT = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <ellipse cx="106" cy="97" rx="7.5" ry="9.5" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="1.6"/>
  <ellipse cx="150" cy="97" rx="7.5" ry="9.5" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="1.6"/>
  <circle cx="108.4" cy="93.6" r="2.7" fill="#ffffff"/>
  <circle cx="152.4" cy="93.6" r="2.7" fill="#ffffff"/>
</svg>
"""

STARTER_BROWS_SOFT = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M97 79 Q106 74 115 77" fill="none" stroke="{{tintDark}}" stroke-width="2.8" stroke-linecap="round"/>
  <path d="M141 77 Q150 74 159 79" fill="none" stroke="{{tintDark}}" stroke-width="2.8" stroke-linecap="round"/>
</svg>
"""

STARTER_MOUTH_SMILE = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M117 119 Q128 128 139 119" fill="none" stroke="#8f4e58" stroke-width="2.8" stroke-linecap="round"/>
</svg>
"""

STARTER_HAIR_BACK_BOB = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M72 86 C70 44 96 30 128 30 C160 30 186 44 184 86 L186 116 C187 130 177 137 164 135 L92 135 C79 137 69 130 70 116 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
</svg>
"""

STARTER_HAIR_FRONT_BOB = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M73 100 C68 48 96 32 128 32 C160 32 188 48 183 100 C178 88 172 80 168 70 C166 80 160 90 152 96 C150 84 144 74 138 68 C134 78 130 90 126 98 C122 86 114 76 106 72 C104 82 100 92 96 98 C92 88 86 80 80 78 C78 86 75 92 73 100 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
</svg>
"""

STARTER_ARML_CHIBI = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M82 154 C82 144 102 144 102 154 L102 200 C102 211 82 211 82 200 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
</svg>
"""

STARTER_TOPS_TSHIRT = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M100 146 C106 138 150 138 156 146 L164 190 L92 190 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
  <path d="M114 140 Q128 152 142 140" fill="none" stroke="{{tintDark}}" stroke-width="2.4" stroke-linecap="round"/>
</svg>
"""

STARTER_SLEEVES_SHORT = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M77 148 C83 140 101 140 107 148 L108 178 L76 178 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
</svg>
"""

STARTER_BOTTOMS_SHORTS = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M95 188 L161 188 L163 215 L133 215 L128 206 L123 215 L93 215 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
</svg>
"""

STARTER_SHOES_SNEAKERS = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <path d="M101 223 L126 223 L128 234 C128.5 239 98 239 99 234 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
  <path d="M130 223 L155 223 L157 234 C158 239 127.5 239 128 234 Z" fill="{{tint}}" stroke="{{tintDark}}" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/>
</svg>
"""

STARTER_BLUSH_ROUND = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
  <ellipse cx="88" cy="112" rx="9" ry="4.5" fill="#ff9fb0" opacity="0.6"/>
  <ellipse cx="168" cy="112" rx="9" ry="4.5" fill="#ff9fb0" opacity="0.6"/>
</svg>
"""

# ---------------------------------------------------------------------------
# Part registry. body holds the inner SVG markup (without the <svg> wrapper);
# starters carry their full document (wrap=False).
# ---------------------------------------------------------------------------

PARTS = []


def reg(name, slot, rarity, tint, layer, body, starter=None, set_=None, wrap=True):
    PARTS.append({
        "name": name, "slot": slot, "rarity": rarity, "tint": tint,
        "layer": layer, "body": body, "starter": starter, "set": set_, "wrap": wrap,
    })


# Shared silhouette helpers -------------------------------------------------

# Torso block slightly wider than the skin body so clothes never show skin.
TOP_TORSO = ("M102 142 C111 134 145 134 154 142 L161 188 C162 197 156 202 147 202 "
             "L109 202 C100 202 94 197 95 188 Z")

# --- body ------------------------------------------------------------------

reg("body/chibi", "body", "N", "skin", 10, STARTER_BODY_CHIBI, starter=True, set_="everyday", wrap=False)
reg("body/slim", "body", "R", "skin", 10, "\n".join([
    RC(106, 186, 18, 54, 9, TINT, SKIND),
    RC(132, 186, 18, 54, 9, TINT, SKIND),
    P("M106 141 C114 135 142 135 150 141 C147 153 147 162 148 171 L157 187 "
      "C158 196 153 201 145 201 L111 201 C103 201 98 196 99 187 L108 171 "
      "C109 162 109 153 106 141 Z", TINT, SKIND),
]), set_="everyday")

# --- armL ------------------------------------------------------------------

reg("armL/chibi", "armL", "N", "skin", 10, STARTER_ARML_CHIBI, starter=True, set_="everyday", wrap=False)
reg("armL/slender", "armL", "R", "skin", 10, P(
    "M84 155 C84 147 100 147 100 155 L100 198 C100 208 84 208 84 199 Z", TINT, SKIND), set_="everyday")

# --- face ------------------------------------------------------------------

reg("face/round", "face", "N", "skin", 10, STARTER_FACE_ROUND, starter=True, set_="everyday", wrap=False)
reg("face/oval", "face", "R", "skin", 10,
    '<ellipse cx="128" cy="92" rx="51" ry="55" ' + fs(TINT, SKIND) + "/>", set_="everyday")
reg("face/squishy", "face", "R", "skin", 10, RC(76, 42, 104, 100, 32, TINT, SKIND), set_="everyday")

# --- eyes ------------------------------------------------------------------

reg("eyes/dot", "eyes", "N", "eye", 40, STARTER_EYES_DOT, starter=True, set_="everyday", wrap=False)
reg("eyes/oval", "eyes", "N", "eye", 40, "\n".join([
    EL(106, 97, 9.5, 12, TINT, TDARK, 1.8),
    EL(150, 97, 9.5, 12, TINT, TDARK, 1.8),
    C(108.8, 92.4, 3.4, "#ffffff"),
    C(152.8, 92.4, 3.4, "#ffffff"),
    C(103, 102, 1.9, "#ffffff", opacity=0.85),
    C(147, 102, 1.9, "#ffffff", opacity=0.85),
]), set_="everyday")
reg("eyes/sleepy", "eyes", "N", "eye", 40, "\n".join([
    PD("M96 96 Q106 103 116 96", TDARK, 3.2),
    PD("M140 96 Q150 103 160 96", TDARK, 3.2),
    PD("M97 89 Q106 86 115 89", TDARK, 1.8, opacity=0.5),
    PD("M141 89 Q150 86 159 89", TDARK, 1.8, opacity=0.5),
    PD("M96 96 L92 93", TDARK, 2.2),
    PD("M116 96 L120 93", TDARK, 2.2),
    PD("M140 96 L136 93", TDARK, 2.2),
    PD("M160 96 L164 93", TDARK, 2.2),
]), set_="everyday")
reg("eyes/cat", "eyes", "R", "eye", 40, "\n".join([
    EL(106, 97, 9, 10.5, TINT, TDARK, 1.8),
    EL(150, 97, 9, 10.5, TINT, TDARK, 1.8),
    EL(106, 97, 2.6, 7, TDARK),
    EL(150, 97, 2.6, 7, TDARK),
    C(108.5, 92.5, 2.6, "#ffffff"),
    C(152.5, 92.5, 2.6, "#ffffff"),
    C(103, 103.5, 1.5, "#ffffff", opacity=0.8),
    C(147, 103.5, 1.5, "#ffffff", opacity=0.8),
]), set_="animal")
reg("eyes/star", "eyes", "S", "eye", 40, "\n".join([
    P(star(106, 97, 11.5, 4.8), TINT, TDARK, 1.8),
    P(star(150, 97, 11.5, 4.8), TINT, TDARK, 1.8),
    C(103.5, 94, 2.3, "#ffffff"),
    C(147.5, 94, 2.3, "#ffffff"),
]), set_="celestial")
reg("eyes/sparkle", "eyes", "SS", "eye", 40, "\n".join([
    EL(106, 97, 11, 13, TINT, TDARK, 2),
    EL(150, 97, 11, 13, TINT, TDARK, 2),
    EL(106, 100, 6.5, 8, "#ffffff", opacity=0.25),
    EL(150, 100, 6.5, 8, "#ffffff", opacity=0.25),
    C(102, 91, 4.4, "#ffffff"),
    C(146, 91, 4.4, "#ffffff"),
    C(111, 104, 2.2, "#ffffff", opacity=0.9),
    C(155, 104, 2.2, "#ffffff", opacity=0.9),
    '  <path d="%s" fill="#ffffff"/>' % sparkle4(91, 85, 4.5),
    '  <path d="%s" fill="#ffffff"/>' % sparkle4(165, 85, 4.5),
]), set_="celestial")

# --- brows -----------------------------------------------------------------

reg("brows/soft", "brows", "N", "hair", 50, STARTER_BROWS_SOFT, starter=True, set_="everyday", wrap=False)
reg("brows/worried", "brows", "N", "hair", 50, "\n".join([
    PD("M98 81 Q106 78 113 73", TDARK, 2.8),
    PD("M143 73 Q150 78 158 81", TDARK, 2.8),
]), set_="everyday")
reg("brows/angry", "brows", "N", "hair", 50, "\n".join([
    PD("M97 73 Q106 75 115 80", TDARK, 3.2),
    PD("M141 80 Q150 75 159 73", TDARK, 3.2),
]), set_="everyday")
reg("brows/thick", "brows", "R", "hair", 50, "\n".join([
    PD("M97 78 Q106 72.5 115 76.5", TDARK, 4.6),
    PD("M141 76.5 Q150 72.5 159 78", TDARK, 4.6),
]), set_="everyday")

# --- mouth -----------------------------------------------------------------

MOUTH_FILL = "#a1455c"
MOUTH_LINE = "#8a3a50"
MOUTH_STROKE = "#8f4e58"
TONGUE = "#ff8fa3"
TONGUE_DARK = "#e07089"

reg("mouth/smile", "mouth", "N", "none", 30, STARTER_MOUTH_SMILE, starter=True, set_="everyday", wrap=False)
reg("mouth/open-laugh", "mouth", "N", "none", 30, "\n".join([
    P("M114 117 Q128 112 142 117 Q141 132 128 133 Q115 132 114 117 Z", MOUTH_FILL, MOUTH_LINE, 2),
    P("M119 125.5 Q128 121.5 137 125.5 Q135 133 128 133 Q121 133 119 125.5 Z", TONGUE, TONGUE_DARK, 1.8),
]), set_="everyday")
reg("mouth/cat", "mouth", "N", "none", 30, PD(
    "M116 120 Q122 127 128 120 Q134 127 140 120", MOUTH_STROKE, 2.6), set_="animal")
reg("mouth/flat", "mouth", "N", "none", 30, PD("M119 124 L137 124", MOUTH_STROKE, 2.8), set_="everyday")
reg("mouth/grin", "mouth", "R", "none", 30, "\n".join([
    P("M111 118 Q128 113 145 118 Q144 131 128 132 Q112 131 111 118 Z", MOUTH_FILL, MOUTH_LINE, 2),
    P("M113 118.5 Q128 114.5 143 118.5 L141 122.5 Q128 118.8 115 122.5 Z", "#ffffff"),
    PD("M143 117 Q147 115 150 117", MOUTH_LINE, 2),
]), set_="everyday")
reg("mouth/tongue", "mouth", "R", "none", 30, "\n".join([
    PD("M115 118 Q128 128 141 118", MOUTH_STROKE, 2.8),
    P("M127 122 C133 119 139 122 139 128 C139 134 133 136 129 133 C126 130 125 124 127 122 Z",
      TONGUE, TONGUE_DARK, 1.8),
]), set_="everyday")

# --- blush -----------------------------------------------------------------

BLUSH_PINK = "#ff9fb0"

reg("blush/round", "blush", "N", "none", 20, STARTER_BLUSH_ROUND, starter=False, set_="everyday", wrap=False)
reg("blush/lines", "blush", "N", "none", 20, "\n".join([
    PD("M79 116 L85 108", BLUSH_PINK, 2.4, opacity=0.8),
    PD("M84 118 L90 110", BLUSH_PINK, 2.4, opacity=0.8),
    PD("M89 120 L95 112", BLUSH_PINK, 2.4, opacity=0.8),
    mirror("\n".join([
        '  <path d="M79 116 L85 108" ' + so(BLUSH_PINK, 2.4, 0.8) + "/>",
        '  <path d="M84 118 L90 110" ' + so(BLUSH_PINK, 2.4, 0.8) + "/>",
        '  <path d="M89 120 L95 112" ' + so(BLUSH_PINK, 2.4, 0.8) + "/>",
    ])),
]), set_="everyday")
reg("blush/hearts", "blush", "R", "none", 20, "\n".join([
    '  <path d="%s" fill="%s" opacity="0.75"/>' % (heart(88, 111, 7.5), BLUSH_PINK),
    '  <path d="%s" fill="%s" opacity="0.75"/>' % (heart(168, 111, 7.5), BLUSH_PINK),
]), set_="everyday")

# --- hair-back (behind the head, group "back") -----------------------------

HAIR_BACK_SHORT = ("M76 88 C74 46 98 32 128 32 C158 32 182 46 180 88 L181 104 "
                   "C182 118 173 124 161 122 L95 122 C83 124 74 118 75 104 Z")

reg("hair-back/bob-back", "hairBack", "N", "hair", 30, STARTER_HAIR_BACK_BOB,
    starter=True, set_="everyday", wrap=False)
reg("hair-back/short-back", "hairBack", "N", "hair", 30,
    P(HAIR_BACK_SHORT, HAIR, HAIRD), set_="everyday")
reg("hair-back/long", "hairBack", "N", "hair", 30, "\n".join([
    P("M74 92 C72 44 98 30 128 30 C158 30 184 44 182 92 L188 148 C190 160 182 168 171 167 "
      "L85 167 C74 168 66 160 68 148 Z", HAIR, HAIRD),
    PD("M80 98 C78 118 79 140 84 158", HAIRD, 2, opacity=0.5),
    PD("M176 98 C178 118 177 140 172 158", HAIRD, 2, opacity=0.5),
]), set_="everyday")
reg("hair-back/twintails", "hairBack", "R", "hair", 30, "\n".join([
    P("M82 66 C64 62 52 76 54 96 C56 114 66 126 78 124 C71 110 71 90 82 76 Z", HAIR, HAIRD, 2.4),
    mirror('  <path d="M82 66 C64 62 52 76 54 96 C56 114 66 126 78 124 C71 110 71 90 82 76 Z" '
           + fs(HAIR, HAIRD, 2.4) + "/>"),
    P(HAIR_BACK_SHORT, HAIR, HAIRD),
    '<g transform="rotate(-30 81 68)">' + EL(81, 68, 6, 4.5, ACC, ACCD, 2) + "</g>",
    '<g transform="rotate(30 175 68)">' + EL(175, 68, 6, 4.5, ACC, ACCD, 2) + "</g>",
]), set_="everyday")
reg("hair-back/ponytail", "hairBack", "R", "hair", 30, "\n".join([
    P("M150 44 C172 32 192 40 197 62 C202 84 197 110 184 128 C186 108 184 90 176 76 "
      "C168 62 158 52 146 52 Z", HAIR, HAIRD, 2.4),
    P(HAIR_BACK_SHORT, HAIR, HAIRD),
    '<g transform="rotate(-25 150 50)">' + EL(150, 50, 6, 4.5, ACC, ACCD, 2) + "</g>",
]), set_="everyday")
reg("hair-back/fluffy", "hairBack", "S", "hair", 30, "\n".join([
    P("M74 88 C72 46 98 32 128 32 C158 32 184 46 182 88 L184 110 C185 122 177 128 166 126 "
      "L90 126 C79 128 71 122 72 110 Z", HAIR, HAIRD, 2.4),
    C(60, 78, 12, HAIR, HAIRD, 2.4),
    C(56, 100, 12, HAIR, HAIRD, 2.4),
    C(62, 122, 11, HAIR, HAIRD, 2.4),
    C(80, 134, 10, HAIR, HAIRD, 2.4),
    C(196, 78, 12, HAIR, HAIRD, 2.4),
    C(200, 100, 12, HAIR, HAIRD, 2.4),
    C(194, 122, 11, HAIR, HAIRD, 2.4),
    C(176, 134, 10, HAIR, HAIRD, 2.4),
]), set_="animal")
reg("hair-back/floor-length", "hairBack", "SS", "hair", 30, "\n".join([
    P("M70 92 C68 44 96 30 128 30 C160 30 188 44 186 92 L196 168 C200 194 192 218 178 226 "
      "C170 230 86 230 78 226 C64 218 56 194 60 168 Z", HAIR, HAIRD),
    PD("M78 108 C74 140 76 180 84 212", HAIRD, 2, opacity=0.5),
    PD("M178 108 C182 140 180 180 172 212", HAIRD, 2, opacity=0.5),
    PD("M104 120 C102 150 104 180 110 206", HAIRD, 2, opacity=0.35),
    PD("M152 120 C154 150 152 180 146 206", HAIRD, 2, opacity=0.35),
]), set_="royal")

# --- hair-front ------------------------------------------------------------

reg("hair-front/bob", "hairFront", "N", "hair", 80, STARTER_HAIR_FRONT_BOB,
    starter=True, set_="everyday", wrap=False)
reg("hair-front/straight-bangs", "hairFront", "N", "hair", 80, P(
    "M76 95 C71 46 97 32 128 32 C159 32 185 46 180 95 L168 95 L165 87 L155 87 L152 95 "
    "L104 95 L101 87 L91 87 L88 95 Z", HAIR, HAIRD), set_="everyday")
reg("hair-front/side-swept", "hairFront", "N", "hair", 80, P(
    "M76 98 C71 46 97 32 128 32 C159 32 185 46 180 98 C172 92 162 84 154 74 "
    "C152 86 142 95 126 99 C108 103 90 102 76 98 Z", HAIR, HAIRD), set_="everyday")
reg("hair-front/spiky", "hairFront", "N", "hair", 80, P(
    "M74 96 C70 44 96 32 128 32 C160 32 186 44 182 96 L170 80 L162 100 L150 76 "
    "L138 100 L126 78 L114 100 L102 78 L92 100 L84 82 Z", HAIR, HAIRD), set_="sporty")
reg("hair-front/short-crop", "hairFront", "N", "hair", 80, P(
    "M78 84 C74 42 98 30 128 30 C158 30 182 42 178 84 C173 78 167 72 161 70 L157 84 "
    "C151 76 145 72 139 74 C135 84 129 89 123 88 C119 80 113 76 107 78 "
    "C103 86 95 88 89 84 C85 80 80 81 78 84 Z", HAIR, HAIRD), set_="everyday")
reg("hair-front/curly", "hairFront", "R", "hair", 80, P(
    "M76 96 C71 46 97 32 128 32 C159 32 185 46 180 96 "
    "A9.5 9.5 0 0 1 161 95 A9.5 9.5 0 0 1 142 95 A9.5 9.5 0 0 1 123 96 "
    "A9.5 9.5 0 0 1 104 95 A9.5 9.5 0 0 1 85 95 A9 9 0 0 1 76 96 Z", HAIR, HAIRD), set_="everyday")
reg("hair-front/hime-cut", "hairFront", "R", "hair", 80, P(
    "M74 124 L74 96 C70 46 97 32 128 32 C159 32 186 46 182 96 L182 124 "
    "C182 129 175 129 175 124 L175 96 L170 96 L165 89 L147 89 L144 96 "
    "L112 96 L109 89 L91 89 L88 96 L81 96 L81 124 C81 129 74 129 74 124 Z", HAIR, HAIRD),
    set_="royal")
reg("hair-front/flame-mohawk", "hairFront", "S", "hair", 80, P(
    "M88 66 C88 48 94 38 102 32 L108 8 L120 26 L128 2 L138 24 L148 8 L154 32 "
    "C162 40 168 50 168 64 C144 54 112 54 88 66 Z", HAIR, HAIRD), set_="sporty")

# --- sidelocks -------------------------------------------------------------

SIDELOCK_LONG = ("M82 72 C75 84 74 108 79 134 C81 146 88 150 92 144 C87 122 87 98 93 78 "
                 "C89 72 85 70 82 72 Z")
SIDELOCK_SHORT = ("M83 72 C76 82 75 98 80 114 C82 120 89 122 91 116 C87 100 88 84 93 74 "
                  "C89 70 86 70 83 72 Z")

reg("sidelocks/long", "sidelocks", "N", "hair", 70, "\n".join([
    P(SIDELOCK_LONG, HAIR, HAIRD, 2.4),
    mirror('  <path d="%s" %s/>' % (SIDELOCK_LONG, fs(HAIR, HAIRD, 2.4))),
]), set_="everyday")
reg("sidelocks/short", "sidelocks", "N", "hair", 70, "\n".join([
    P(SIDELOCK_SHORT, HAIR, HAIRD, 2.4),
    mirror('  <path d="%s" %s/>' % (SIDELOCK_SHORT, fs(HAIR, HAIRD, 2.4))),
]), set_="everyday")

# --- ahoge -----------------------------------------------------------------

reg("ahoge/curl", "ahoge", "N", "hair", 85, PD(
    "M127 44 C118 26 126 10 140 12 C150 14 152 24 144 28 C138 31 133 26 136 21",
    HAIRD, 3), set_="everyday")
reg("ahoge/heart", "ahoge", "R", "hair", 85, "\n".join([
    PD("M128 44 C127 37 127 32 128 27", HAIRD, 2.4),
    P(heart(128, 18, 8), HAIR, HAIRD, 2),
]), set_="everyday")
reg("ahoge/lightning", "ahoge", "S", "hair", 85, P(
    "M124 46 L133 30 L127 27 L141 6 L136 23 L143 25 Z", HAIR, HAIRD, 2), set_="sporty")

# --- ears ------------------------------------------------------------------

EAR_INNER = "#ffb0c0"
EAR_CAT = "M78 58 C80 44 84 32 89 26 C96 32 102 40 106 47 C97 50 87 53 78 58 Z"
EAR_CAT_INNER = "M84 50 C86 42 88 36 90 32 C94 37 98 43 100 46 C95 47 89 48 84 50 Z"
EAR_FOX = "M74 62 C78 44 84 28 90 20 C98 30 105 40 108 50 C96 53 84 57 74 62 Z"
EAR_FOX_INNER = "M81 52 C84 42 87 34 90 29 C95 36 99 43 101 48 C94 49 87 50 81 52 Z"

reg("ears/cat", "ears", "N", "hair", 60, "\n".join([
    P(EAR_CAT, HAIR, HAIRD, 2.4),
    PF(EAR_CAT_INNER, EAR_INNER),
    mirror('  <path d="%s" %s/>' % (EAR_CAT, fs(HAIR, HAIRD, 2.4))),
    mirror('  <path d="%s" fill="%s"/>' % (EAR_CAT_INNER, EAR_INNER)),
]), set_="animal")
reg("ears/bear", "ears", "N", "hair", 60, "\n".join([
    C(88, 40, 13.5, HAIR, HAIRD, 2.4),
    C(88, 41.5, 6.5, EAR_INNER),
    C(168, 40, 13.5, HAIR, HAIRD, 2.4),
    C(168, 41.5, 6.5, EAR_INNER),
]), set_="animal")
reg("ears/fox", "ears", "N", "hair", 60, "\n".join([
    P(EAR_FOX, HAIR, HAIRD, 2.4),
    PF(EAR_FOX_INNER, EAR_INNER),
    mirror('  <path d="%s" %s/>' % (EAR_FOX, fs(HAIR, HAIRD, 2.4))),
    mirror('  <path d="%s" fill="%s"/>' % (EAR_FOX_INNER, EAR_INNER)),
]), set_="animal")
reg("ears/bunny", "ears", "R", "hair", 60, "\n".join([
    '<g transform="rotate(-8 91 48)">' + EL(91, 26, 9.5, 24, HAIR, HAIRD, 2.4) + "</g>",
    '<g transform="rotate(-8 91 48)">' + EL(91, 29, 4.5, 16, EAR_INNER) + "</g>",
    '<g transform="rotate(8 165 48)">' + EL(165, 26, 9.5, 24, HAIR, HAIRD, 2.4) + "</g>",
    '<g transform="rotate(8 165 48)">' + EL(165, 29, 4.5, 16, EAR_INNER) + "</g>",
]), set_="animal")
reg("ears/elf", "ears", "R", "skin", 60, "\n".join([
    P("M80 64 C68 60 54 62 46 76 C54 84 68 90 80 92 C75 83 75 73 80 64 Z", SKIN, SKIND, 2.2),
    PD("M76 70 C68 70 61 73 56 78", SKIND, 1.8, opacity=0.7),
    mirror('  <path d="M80 64 C68 60 54 62 46 76 C54 84 68 90 80 92 C75 83 75 73 80 64 Z" '
           + fs(SKIN, SKIND, 2.2) + "/>"),
    mirror('  <path d="M76 70 C68 70 61 73 56 78" ' + so(SKIND, 1.8, 0.7) + "/>"),
]), set_="everyday")
reg("ears/dragon-horn", "ears", "S", "accent", 60, "\n".join([
    P("M82 54 C76 40 80 22 96 12 C102 8 108 12 104 18 C94 26 92 40 96 54 C91 57 85 57 82 54 Z",
      ACC, ACCD, 2.2),
    PD("M88 40 C90 30 94 22 100 17", ACCD, 1.8, opacity=0.7),
    mirror('  <path d="M82 54 C76 40 80 22 96 12 C102 8 108 12 104 18 C94 26 92 40 96 54 '
           'C91 57 85 57 82 54 Z" ' + fs(ACC, ACCD, 2.2) + "/>"),
    mirror('  <path d="M88 40 C90 30 94 22 100 17" ' + so(ACCD, 1.8, 0.7) + "/>"),
]), set_="celestial")

# --- hats ------------------------------------------------------------------

reg("hat/beanie", "hat", "N", "accent", 100, "\n".join([
    P("M78 56 C78 28 100 14 128 14 C156 14 178 28 178 56 Z", ACC, ACCD),
    RC(74, 50, 108, 14, 7, ACC, ACCD),
    PD("M100 53 L100 61", ACCD, 2, opacity=0.6),
    PD("M128 53 L128 61", ACCD, 2, opacity=0.6),
    PD("M156 53 L156 61", ACCD, 2, opacity=0.6),
    C(128, 11, 9, "#ffffff", ACCD, 2.2),
]), set_="everyday")
reg("hat/bucket", "hat", "N", "accent", 100, "\n".join([
    P("M86 50 C86 28 102 18 128 18 C154 18 170 28 170 50 Z", ACC, ACCD),
    PD("M88 40 C102 46 154 46 168 40", ACCD, 2, opacity=0.6),
    P("M62 52 C62 42 194 42 194 52 C194 61 62 61 62 52 Z", ACC, ACCD),
]), set_="everyday")
reg("hat/beret", "hat", "R", "accent", 100, "\n".join([
    '<g transform="rotate(8 128 40)">',
    "  " + P("M84 50 C78 30 102 16 130 18 C158 20 176 34 172 48 C160 42 148 44 142 48 "
             "C130 44 112 44 102 50 C94 53 88 53 84 50 Z", ACC, ACCD),
    "  " + C(138, 15, 4, ACC, ACCD, 2),
    "</g>",
]), set_="scholar")
reg("hat/straw", "hat", "R", "none", 100, "\n".join([
    P("M94 44 C94 22 108 12 128 12 C148 12 162 22 162 44 Z", "#e6bd60", "#8f6f33"),
    P("M94 36 C104 43 152 43 162 36 L162 44 C152 50 104 50 94 44 Z", "#d95f5f", "#a83e46", 2),
    P("M58 46 C58 36 88 30 128 30 C168 30 198 36 198 46 C198 54 168 58 128 58 "
      "C88 58 58 54 58 46 Z", "#ecc86e", "#8f6f33"),
    PD("M72 47 C92 52 164 52 184 47", "#8f6f33", 1.6, opacity=0.5),
]), set_="everyday")
reg("hat/witch", "hat", "S", "none", 100, "\n".join([
    P("M60 50 C60 40 90 34 128 34 C166 34 196 40 196 50 C196 60 166 66 128 66 "
      "C90 66 60 60 60 50 Z", "#6d55b0", "#4a3a80"),
    P("M100 48 C102 30 112 16 130 4 C132 16 134 26 140 34 C146 28 152 22 158 20 "
      "C162 32 162 42 158 48 Z", "#6d55b0", "#4a3a80"),
    P("M100 44 C112 50 146 50 158 44 L158 48 C146 54 112 54 100 48 Z", "#4a3a80", "#39296a", 2),
    RC(124, 44, 11, 9, 2, "#ffd166", "#c9962e", 1.8),
]), set_="witch")
reg("hat/headphones", "hat", "S", "accent", 100, "\n".join([
    PD("M68 92 C68 36 188 36 188 92", ACCD, 10),
    PD("M68 92 C68 36 188 36 188 92", ACC, 5.5),
    RC(62, 82, 22, 32, 10, ACC, ACCD),
    EL(73, 98, 5.5, 10, ACCD, opacity=0.45),
    RC(172, 82, 22, 32, 10, ACC, ACCD),
    EL(183, 98, 5.5, 10, ACCD, opacity=0.45),
]), set_="everyday")
reg("hat/crown", "hat", "SS", "none", 100, "\n".join([
    P("M84 60 L82 30 L102 44 L116 20 L128 38 L140 20 L154 44 L174 30 L172 60 Z",
      "#ffd166", "#c9962e"),
    RC(82, 54, 92, 10, 5, "#ffd166", "#c9962e"),
    C(82, 28, 4, "#ffffff", "#c9962e", 1.8),
    C(116, 18, 4, "#ffffff", "#c9962e", 1.8),
    C(140, 18, 4, "#ffffff", "#c9962e", 1.8),
    C(174, 28, 4, "#ffffff", "#c9962e", 1.8),
    C(104, 59, 3.2, "#6fb7e8"),
    C(128, 59, 3.2, "#ff8fa3"),
    C(152, 59, 3.2, "#7fd1ae"),
]), set_="royal")

# --- glasses ---------------------------------------------------------------

def glasses_pair(left_lines):
    """Repeat a list of left-eye element strings for the right eye via mirror."""
    out = []
    for line in left_lines:
        stripped = line.strip()
        out.append(line)
        out.append("  " + mirror(stripped))
    return out

reg("glasses/round", "glasses", "N", "none", 90, "\n".join(glasses_pair([
    '  <circle cx="106" cy="97" r="14.5" fill="#ffffff" opacity="0.25"/>',
    '  <circle cx="106" cy="97" r="15" ' + so(EYED, 2.6) + "/>",
    '  <path d="M91 92 L79 88" ' + so(EYED, 2.2) + "/>",
]) + [
    PD("M121 93 Q128 88 135 93", EYED, 2.6),
]), set_="scholar")
reg("glasses/half-moon", "glasses", "N", "none", 90, "\n".join(glasses_pair([
    '  <path d="M91 97 A15 15 0 0 0 121 97 Z" fill="#ffffff" opacity="0.25"/>',
    '  <path d="M91 97 A15 15 0 0 0 121 97 Z" ' + so(EYED, 2.4) + "/>",
    '  <path d="M91 99 L79 96" ' + so(EYED, 2.2) + "/>",
]) + [
    PD("M121 95 Q128 90 135 95", EYED, 2.4),
]), set_="scholar")
reg("glasses/sunglasses", "glasses", "R", "accent", 90, "\n".join([
    P("M82 88 C82 84 92 82 128 82 C164 82 174 84 174 88 L172 100 C170 106 160 108 150 105 "
      "L140 102 Q128 99 116 102 L106 105 C96 108 86 106 84 100 Z", ACC, ACCD),
    PD("M94 87 L98 94", "#ffffff", 2, opacity=0.55),
    PD("M102 87 L106 94", "#ffffff", 2, opacity=0.55),
]), set_="sporty")
reg("glasses/star", "glasses", "S", "accent", 90, "\n".join(glasses_pair([
    '  <path d="%s" fill="#ffffff" opacity="0.3" %s/>' % (star(106, 97, 17, 7.2), so(ACCD, 2.2)),
    '  <path d="%s" %s/>' % (star(106, 97, 8.5, 3.6), fs(ACC, ACCD, 1.8)),
]) + [
    PD("M121 90 Q128 85 135 90", ACCD, 2.2),
]), set_="celestial")

# --- hair accessory --------------------------------------------------------

reg("hair-accessory/clip", "hairAccessory", "N", "accent", 110, "\n".join([
    '<g transform="translate(166,62) rotate(-28)">',
    "  " + RC(-12, -4, 24, 8, 4, ACC, ACCD, 2),
    "  " + PD("M-4 -4 L-4 4", ACCD, 1.6, opacity=0.7),
    "  " + PD("M4 -4 L4 4", ACCD, 1.6, opacity=0.7),
    "</g>",
]), set_="everyday")
reg("hair-accessory/flower", "hairAccessory", "N", "accent", 110, "\n".join(
    ['<g transform="translate(166,62)">'] + [
        "  " + '<g transform="rotate(%d)">' % (i * 72) + EL(0, -8.5, 5, 8, ACC, ACCD, 2) + "</g>"
        for i in range(5)
    ] + ["  " + C(0, 0, 4.5, "#ffd166", "#c9962e", 1.8), "</g>"]), set_="everyday")
reg("hair-accessory/ribbon", "hairAccessory", "R", "accent", 110, "\n".join([
    '<g transform="translate(166,60) rotate(-10)">',
    "  " + P("M-6 4 L-11 14 L-4 12 Z", ACC, ACCD, 2),
    "  " + P("M6 4 L11 14 L4 12 Z", ACC, ACCD, 2),
    "  " + P("M-3 0 C-10 -9 -20 -10 -22 -4 C-24 3 -15 7 -7 4 Z", ACC, ACCD, 2.2),
    "  " + P("M3 0 C10 -9 20 -10 22 -4 C24 3 15 7 7 4 Z", ACC, ACCD, 2.2),
    "  " + C(0, 0, 4.5, ACC, ACCD, 2),
    "</g>",
]), set_="everyday")
reg("hair-accessory/orb-pair", "hairAccessory", "R", "accent", 110, "\n".join([
    C(159, 52, 7.5, ACC, ACCD, 2),
    C(156.5, 49.5, 2.2, "#ffffff"),
    C(173, 66, 6, ACC, ACCD, 2),
    C(171, 63.8, 1.8, "#ffffff"),
    PF(sparkle4(166, 44, 4), "#ffffff"),
    C(152, 70, 1.6, ACCD),
]), set_="celestial")

# --- tops ------------------------------------------------------------------

reg("tops/tshirt", "tops", "N", "accent", 30, STARTER_TOPS_TSHIRT, starter=True, set_="everyday", wrap=False)
reg("tops/hoodie", "tops", "N", "accent", 30, "\n".join([
    P("M102 150 C98 118 158 118 154 150 Z", ACC, ACCD),
    P(TOP_TORSO, ACC, ACCD),
    RC(112, 168, 32, 22, 6, ACC, ACCD, 2.2),
    PD("M120 148 L118 162", ACCD, 2.2),
    PD("M136 148 L138 162", ACCD, 2.2),
    C(118, 163, 1.8, ACCD),
    C(138, 163, 1.8, ACCD),
]), set_="everyday")
reg("tops/sweater", "tops", "N", "accent", 30, "\n".join([
    P(TOP_TORSO, ACC, ACCD),
    PL("104,162 112,170 120,162 128,170 136,162 144,170 152,162", ACCD, 1.8, opacity=0.5),
    RC(95, 189, 66, 12, 6, ACC, ACCD, 2.2),
    PD("M105 191 L105 199", ACCD, 1.8, opacity=0.6),
    PD("M115 191 L115 199", ACCD, 1.8, opacity=0.6),
    PD("M128 191 L128 199", ACCD, 1.8, opacity=0.6),
    PD("M141 191 L141 199", ACCD, 1.8, opacity=0.6),
    PD("M151 191 L151 199", ACCD, 1.8, opacity=0.6),
    PD("M108 142 Q128 154 148 142", ACCD, 2.6),
]), set_="everyday")
reg("tops/sailor", "tops", "R", "none", 30, "\n".join([
    P(TOP_TORSO, "#f8fafd", "#8d9bc0"),
    P("M104 142 C104 133 112 129 128 129 C144 129 152 133 152 142 L128 172 Z",
      "#3d5a98", "#2c4070", 2.4),
    PD("M108 144 L125 165", "#f8fafd", 2, opacity=0.85),
    PD("M148 144 L131 165", "#f8fafd", 2, opacity=0.85),
    P("M120 167 L128 182 L136 167 Q128 173 120 167 Z", "#e05a6d", "#b53f52", 2),
    P("M128 182 L122 198 L128 193 L134 198 Z", "#e05a6d", "#b53f52", 1.8),
]), set_="sailor")
reg("tops/suit", "tops", "R", "none", 30, "\n".join([
    P(TOP_TORSO, "#4a5568", "#323b4c"),
    P("M116 141 L128 158 L140 141 C136 135 132 133 128 133 C124 133 120 135 116 141 Z",
      "#f2f5fa", "#323b4c", 2),
    PD("M114 141 L122 152 L118 164", "#323b4c", 2),
    PD("M142 141 L134 152 L138 164", "#323b4c", 2),
    P("M128 151 L117 145 L117 157 Z", "#e05a6d", "#b53f52", 1.8),
    P("M128 151 L139 145 L139 157 Z", "#e05a6d", "#b53f52", 1.8),
    RC(125, 147, 6, 8, 2, "#e05a6d", "#b53f52", 1.5),
    C(128, 180, 1.8, "#23293a"),
    C(128, 190, 1.8, "#23293a"),
]), set_="scholar")
reg("tops/kimono-style", "tops", "S", "accent", 30, "\n".join([
    P(TOP_TORSO, ACC, ACCD),
    P("M150 146 C146 138 138 133 128 133 L108 176 L118 181 Z", "#f4ead8", "#b9a27e", 2),
    P("M106 146 C110 138 118 133 128 133 L148 176 L138 181 Z", "#f4ead8", "#b9a27e", 2),
    RC(96, 172, 64, 15, 3, "#9a5f8e", "#6f4266", 2.2),
    RC(121, 170, 14, 12, 3, "#7c4f78", "#5d3a5a", 2),
]), set_="everyday")
reg("tops/capelet", "tops", "S", "accent", 30, "\n".join([
    P(TOP_TORSO, "#556080", "#3d465e"),
    P("M96 150 C92 138 106 130 128 130 C150 130 164 138 160 150 C167 157 170 168 164 174 "
      "C157 179 148 175 147 167 C145 158 138 153 128 153 C118 153 111 158 109 167 "
      "C108 175 99 179 92 174 C86 168 89 157 96 150 Z", ACC, ACCD),
    PD("M100 158 C104 166 110 170 118 171", "#ffffff", 2, opacity=0.5),
    PD("M156 158 C152 166 146 170 138 171", "#ffffff", 2, opacity=0.5),
    C(128, 154, 4, "#ffd166", "#c9962e", 1.8),
]), set_="royal")

# --- sleeves ---------------------------------------------------------------

reg("sleeves/short", "sleeves", "N", "accent", 20, STARTER_SLEEVES_SHORT,
    starter=True, set_="everyday", wrap=False)
reg("sleeves/long", "sleeves", "N", "accent", 20, "\n".join([
    P("M77 148 C83 140 101 140 107 148 L106 200 C106 209 78 209 78 200 Z", ACC, ACCD),
    PD("M79 195 L105 195", ACCD, 2, opacity=0.6),
]), set_="everyday")
reg("sleeves/puff", "sleeves", "R", "accent", 20, "\n".join([
    RC(83, 158, 18, 20, 7, ACC, ACCD, 2.2),
    P("M74 152 C71 138 82 130 92 130 C102 130 113 138 110 152 C109 161 102 166 92 166 "
      "C82 166 75 161 74 152 Z", ACC, ACCD),
]), set_="everyday")

# --- bottoms ---------------------------------------------------------------

reg("bottoms/shorts", "bottoms", "N", "hair", 20, STARTER_BOTTOMS_SHORTS,
    starter=True, set_="everyday", wrap=False)
reg("bottoms/skirt", "bottoms", "N", "accent", 20, "\n".join([
    P("M97 186 L159 186 L169 212 C170 217 164 220 156 219 L100 219 C92 220 86 217 87 212 Z",
      ACC, ACCD),
    PD("M106 190 L100 213", ACCD, 1.8, opacity=0.5),
    PD("M128 190 L128 214", ACCD, 1.8, opacity=0.5),
    PD("M150 190 L156 213", ACCD, 1.8, opacity=0.5),
]), set_="everyday")
reg("bottoms/pants", "bottoms", "N", "eye", 20, "\n".join([
    P("M95 186 L161 186 L163 224 L134 224 L130 208 L126 208 L122 224 L93 224 Z", EYE, EYED),
    PD("M100 190 L109 199", EYED, 1.8, opacity=0.6),
    PD("M156 190 L147 199", EYED, 1.8, opacity=0.6),
]), set_="sporty")
reg("bottoms/pleated", "bottoms", "R", "accent", 20, "\n".join([
    P("M97 192 L159 192 L170 214 L157 210 L145 217 L133 212 L121 217 L109 212 L97 217 L86 214 Z",
      ACC, ACCD),
    RC(96, 183, 64, 9, 3, ACC, ACCD, 2.2),
    PD("M110 194 L109 209", ACCD, 1.6, opacity=0.55),
    PD("M122 194 L121 214", ACCD, 1.6, opacity=0.55),
    PD("M134 194 L133 209", ACCD, 1.6, opacity=0.55),
    PD("M146 194 L145 214", ACCD, 1.6, opacity=0.55),
]), set_="sailor")
reg("bottoms/overalls", "bottoms", "S", "accent", 20, "\n".join([
    # bib + straps (visible when the look has no top)
    RC(110, 148, 36, 38, 5, ACC, ACCD, 2.4),
    RC(111, 140, 7, 12, 2, ACC, ACCD, 2.2),
    RC(138, 140, 7, 12, 2, ACC, ACCD, 2.2),
    C(114.5, 152, 2.2, "#ffd166"),
    C(141.5, 152, 2.2, "#ffd166"),
    # hip/leg block; detail sits below a tucked-in top's hem (y 190) so the
    # overalls still read as overalls when a shirt covers the bib
    P("M95 182 L161 182 L163 224 L134 224 L130 208 L126 208 L122 224 L93 224 Z", ACC, ACCD),
    C(97, 193, 2.6, "#ffd166", ACCD, 1.5),
    C(159, 193, 2.6, "#ffd166", ACCD, 1.5),
    PD("M116 190 L114 202", ACCD, 2, opacity=0.6),
    PD("M140 190 L142 202", ACCD, 2, opacity=0.6),
    RCO(112, 196, 18, 12, 4, ACCD, 2, opacity=0.8),
    PD("M104 218 L122 218", ACCD, 2, opacity=0.6),
    PD("M134 218 L152 218", ACCD, 2, opacity=0.6),
]), set_="everyday")

# --- shoes -----------------------------------------------------------------

reg("shoes/sneakers", "shoes", "N", "accent", 40, STARTER_SHOES_SNEAKERS,
    starter=True, set_="everyday", wrap=False)
reg("shoes/sandals", "shoes", "N", "none", 40, "\n".join([
    P("M100 230 L125 230 L127 234 C128 239 99 239 100 234 Z", "#c9a06a", "#8f6f3f", 2.2),
    PD("M101 228 Q113 223 125 229", "#8f6f3f", 2.4),
    mirror('  <path d="M100 230 L125 230 L127 234 C128 239 99 239 100 234 Z" '
           + fs("#c9a06a", "#8f6f3f", 2.2) + "/>"),
    mirror('  <path d="M101 228 Q113 223 125 229" ' + so("#8f6f3f", 2.4) + "/>"),
]), set_="everyday")
reg("shoes/mary-janes", "shoes", "N", "accent", 40, "\n".join([
    P("M100 226 C101 222 106 221 111 221 L121 221 C125 222 127 226 127 231 "
      "C127 238 100 238 100 232 Z", ACC, ACCD, 2.4),
    PD("M101 228 L126 228", ACCD, 2),
    C(124, 228, 1.6, "#ffd166"),
    mirror('  <path d="M100 226 C101 222 106 221 111 221 L121 221 C125 222 127 226 127 231 '
           'C127 238 100 238 100 232 Z" ' + fs(ACC, ACCD, 2.4) + "/>"),
    mirror('  <path d="M101 228 L126 228" ' + so(ACCD, 2) + "/>"),
    mirror('  <circle cx="124" cy="228" r="1.6" fill="#ffd166"/>'),
]), set_="everyday")
reg("shoes/boots", "shoes", "R", "eye", 40, "\n".join([
    P("M101 200 L123 200 L123 226 C126 229 128 232 128 236 C128 240 99 240 99 235 "
      "C99 230 101 227 101 222 Z", EYE, EYED, 2.4),
    RC(99, 197, 26, 8, 4, EYE, EYED, 2.2),
    PD("M104 210 L120 210", EYED, 1.6, opacity=0.6),
    PD("M104 217 L120 217", EYED, 1.6, opacity=0.6),
    mirror('  <path d="M101 200 L123 200 L123 226 C126 229 128 232 128 236 C128 240 99 240 99 235 '
           'C99 230 101 227 101 222 Z" ' + fs(EYE, EYED, 2.4) + "/>"),
    mirror('  <rect x="99" y="197" width="26" height="8" rx="4" ' + fs(EYE, EYED, 2.2) + "/>"),
    mirror('  <path d="M104 210 L120 210" ' + so(EYED, 1.6, 0.6) + "/>"),
    mirror('  <path d="M104 217 L120 217" ' + so(EYED, 1.6, 0.6) + "/>"),
]), set_="everyday")
reg("shoes/roller-skates", "shoes", "S", "accent", 40, "\n".join([
    P("M100 212 C100 209 104 208 108 208 L119 208 C123 209 124 213 124 217 L124 227 L100 227 Z",
      ACC, ACCD, 2.4),
    PD("M102 217 L122 217", ACCD, 2),
    C(103, 224, 2, ACCD),
    C(107, 233, 5.5, "#ffd166", "#c9962e", 2),
    C(107, 233, 1.7, "#c9962e"),
    C(119, 233, 5.5, "#ffd166", "#c9962e", 2),
    C(119, 233, 1.7, "#c9962e"),
    mirror('  <path d="M100 212 C100 209 104 208 108 208 L119 208 C123 209 124 213 124 217 '
           'L124 227 L100 227 Z" ' + fs(ACC, ACCD, 2.4) + "/>"),
    mirror('  <path d="M102 217 L122 217" ' + so(ACCD, 2) + "/>"),
    mirror('  <circle cx="103" cy="224" r="2" fill="' + ACCD + '"/>'),
    mirror('  <circle cx="107" cy="233" r="5.5" ' + fs("#ffd166", "#c9962e", 2) + "/>"),
    mirror('  <circle cx="107" cy="233" r="1.7" fill="#c9962e"/>'),
    mirror('  <circle cx="119" cy="233" r="5.5" ' + fs("#ffd166", "#c9962e", 2) + "/>"),
    mirror('  <circle cx="119" cy="233" r="1.7" fill="#c9962e"/>'),
]), set_="sporty")

# --- tails (back group) ----------------------------------------------------

reg("tail/cat", "tail", "N", "hair", 20, "\n".join([
    PD("M148 194 C180 202 200 186 198 158 C196 144 180 140 174 150", HAIRD, 15),
    PD("M148 194 C180 202 200 186 198 158 C196 144 180 140 174 150", HAIR, 10),
]), set_="animal")
reg("tail/fox", "tail", "N", "hair", 20, "\n".join([
    P("M158 192 C180 198 198 188 204 168 C207 156 200 146 190 148 C182 150 180 158 184 164 "
      "C188 170 184 178 174 182 C168 184 162 186 158 184 Z", HAIR, HAIRD),
    P("M190 148 C200 146 207 156 204 168 C202 158 196 152 188 155 Z", "#f7efe2", HAIRD, 2),
]), set_="animal")
reg("tail/pony", "tail", "R", "hair", 20, "\n".join([
    P("M144 188 C164 192 178 202 181 220 C183 231 175 238 168 231 C173 226 173 217 167 209 "
      "C161 201 152 195 144 194 Z", HAIR, HAIRD),
    PD("M160 198 C168 206 171 216 170 226", HAIRD, 1.8, opacity=0.6),
    PD("M151 194 C157 201 160 208 159 215", HAIRD, 1.6, opacity=0.5),
]), set_="animal")
reg("tail/devil", "tail", "R", "accent", 20, "\n".join([
    PD("M148 192 C168 192 180 182 181 166 C182 156 176 149 168 151", ACCD, 13),
    PD("M148 192 C168 192 180 182 181 166 C182 156 176 149 168 151", ACC, 8),
    P("M156 151 L168 143 L165 151 L168 159 Z", ACC, ACCD, 1.8),
]), set_="witch")
reg("tail/fish", "tail", "S", "accent", 20, "\n".join([
    P("M148 188 C158 184 168 185 176 190 L190 178 C188 190 188 200 190 212 L176 198 "
      "C168 203 158 202 148 192 Z", ACC, ACCD, 2.4),
    PD("M180 191 L187 185", ACCD, 1.6, opacity=0.6),
    PD("M179 196 L187 203", ACCD, 1.6, opacity=0.6),
]), set_="celestial")
reg("tail/shooting-star", "tail", "SS", "accent", 20, "\n".join([
    P("M148 192 C168 196 182 186 188 168 L181 165 C176 180 164 188 148 186 Z", ACC, ACCD, 2.4),
    P(star(192, 154, 13, 5.5), "#ffd166", "#d29a2b", 2.2),
    PF(sparkle4(172, 142, 4), "#ffd166"),
    PF(sparkle4(200, 178, 3), "#ffd166"),
]), set_="celestial")

# --- wings (back group) ----------------------------------------------------

reg("wings/angel", "wings", "R", "none", 10, "\n".join([
    P("M100 146 C88 128 68 118 54 126 C62 130 68 136 70 142 C60 144 54 150 52 158 "
      "C60 156 68 158 72 164 C64 168 60 176 60 184 C74 180 90 168 100 156 Z",
      "#fdfcff", "#a79ddb", 2.4),
    PD("M66 142 L84 152", "#a79ddb", 1.6, opacity=0.6),
    PD("M64 156 L82 164", "#a79ddb", 1.6, opacity=0.6),
    mirror('  <path d="M100 146 C88 128 68 118 54 126 C62 130 68 136 70 142 C60 144 54 150 52 158 '
           'C60 156 68 158 72 164 C64 168 60 176 60 184 C74 180 90 168 100 156 Z" '
           + fs("#fdfcff", "#a79ddb", 2.4) + "/>"),
    mirror('  <path d="M66 142 L84 152" ' + so("#a79ddb", 1.6, 0.6) + "/>"),
    mirror('  <path d="M64 156 L82 164" ' + so("#a79ddb", 1.6, 0.6) + "/>"),
]), set_="celestial")
reg("wings/devil", "wings", "R", "none", 10, "\n".join([
    P("M100 150 C90 140 76 134 64 138 L72 148 C64 150 58 156 56 163 L66 165 "
      "C61 171 59 177 60 183 C74 178 90 166 100 156 Z", "#a84a5e", "#7e3244", 2.4),
    PD("M70 150 L92 154", "#7e3244", 1.6, opacity=0.6),
    PD("M66 165 L90 160", "#7e3244", 1.6, opacity=0.6),
    mirror('  <path d="M100 150 C90 140 76 134 64 138 L72 148 C64 150 58 156 56 163 L66 165 '
           'C61 171 59 177 60 183 C74 178 90 166 100 156 Z" ' + fs("#a84a5e", "#7e3244", 2.4) + "/>"),
    mirror('  <path d="M70 150 L92 154" ' + so("#7e3244", 1.6, 0.6) + "/>"),
    mirror('  <path d="M66 165 L90 160" ' + so("#7e3244", 1.6, 0.6) + "/>"),
]), set_="witch")
reg("wings/fairy", "wings", "S", "accent", 10, "\n".join([
    '  <path d="M100 146 C92 118 74 98 50 94 C36 92 30 102 34 114 C40 130 60 144 84 150 '
    'C90 151 96 149 100 146 Z" fill="%s" fill-opacity="0.55" %s/>' % (ACC, so(ACCD, 2.2)),
    '  <path d="M100 154 C92 164 80 176 74 192 C70 204 80 212 92 206 C104 200 108 180 106 162 Z" '
    'fill="%s" fill-opacity="0.55" %s/>' % (ACC, so(ACCD, 2.2)),
    PD("M92 138 L58 106", ACCD, 1.6, opacity=0.6),
    PD("M96 160 L82 192", ACCD, 1.6, opacity=0.6),
    mirror('  <path d="M100 146 C92 118 74 98 50 94 C36 92 30 102 34 114 C40 130 60 144 84 150 '
           'C90 151 96 149 100 146 Z" fill="%s" fill-opacity="0.55" %s/>' % (ACC, so(ACCD, 2.2))),
    mirror('  <path d="M100 154 C92 164 80 176 74 192 C70 204 80 212 92 206 C104 200 108 180 106 162 Z" '
           'fill="%s" fill-opacity="0.55" %s/>' % (ACC, so(ACCD, 2.2))),
    mirror('  <path d="M92 138 L58 106" ' + so(ACCD, 1.6, 0.6) + "/>"),
    mirror('  <path d="M96 160 L82 192" ' + so(ACCD, 1.6, 0.6) + "/>"),
]), set_="celestial")

# --- halo (front group) ----------------------------------------------------

reg("halo/ring", "halo", "S", "none", 10, "\n".join([
    '<ellipse cx="128" cy="20" rx="26" ry="8" ' + so("#ffd166", 5.5) + "/>",
    '<ellipse cx="128" cy="20" rx="26" ry="8" ' + so("#fff2c0", 2, 0.8) + "/>",
]), set_="celestial")
reg("halo/heart-halo", "halo", "SS", "none", 10, "\n".join([
    '  <path d="%s" fill="#fff3c8" fill-opacity="0.55" stroke="#ffcf4d" stroke-width="4" '
    'stroke-linejoin="round" stroke-linecap="round"/>' % heart(128, 20, 15),
]), set_="celestial")

# ---------------------------------------------------------------------------
# Expressions: 256x256 overlays that replace the character's eyes, brows and
# mouth while active. {{eye}} for irises, {{hairDark}} for brows.
# ---------------------------------------------------------------------------

EXPRESSIONS = []


def expr(eid, body):
    EXPRESSIONS.append((eid, body))


def brows(**kw):
    """Return a brow pair; kw picks a shape: soft / worried / angry / raised / droopy."""
    if kw.get("soft"):
        l, r = "M97 77 Q106 72 115 76", "M141 76 Q150 72 159 77"
        sw = 2.8
    elif kw.get("worried"):
        l, r = "M98 81 Q106 78 113 73", "M143 73 Q150 78 158 81"
        sw = 2.8
    elif kw.get("angry"):
        l, r = "M95 71 Q106 74 116 81", "M140 81 Q150 74 161 71"
        sw = 3.4
    elif kw.get("raised"):
        l, r = "M96 71 Q106 66 116 71", "M140 71 Q150 66 160 71"
        sw = 2.8
    elif kw.get("droopy"):
        l, r = "M97 80 Q106 78 114 80", "M141 80 Q150 78 159 80"
        sw = 2.6
    else:
        raise ValueError("brow shape needed")
    return PD(l, HAIRD, sw) + "\n" + PD(r, HAIRD, sw)


def smile_mouth():
    return PD("M117 119 Q128 128 139 119", MOUTH_STROKE, 2.8)


def open_mouth(w, tongue=False, teeth=False):
    x0, x1 = 128 - w, 128 + w
    out = [P("M%d 116 Q128 111 %d 116 Q%d 132 128 133 Q%d 132 %d 116 Z" % (x0, x1, x1 - 1, x0 + 1, x0),
             MOUTH_FILL, MOUTH_LINE, 2)]
    if teeth:
        out.append(P("M%d 117.5 Q128 114.5 %d 117.5 L%d 121.5 Q128 118 %d 121.5 Z"
                     % (x0 + 2, x1 - 2, x1 - 4, x0 + 4), "#ffffff"))
    if tongue:
        out.append(P("M119 125.5 Q128 121.5 137 125.5 Q135 133 128 133 Q121 133 119 125.5 Z", TONGUE))
    return "\n".join(out)


def eye_arcs_up(sw=3.2):
    """happy closed eyes (∩ arcs)"""
    return (PD("M96 98 Q106 88 116 98", EYE, sw) + "\n" +
            PD("M140 98 Q150 88 160 98", EYE, sw))


def eye_arcs_down(sw=3.2):
    """sleepy closed eyes (∪ arcs) with outer lashes"""
    return "\n".join([
        PD("M96 98 Q106 104 116 98", EYE, sw),
        PD("M140 98 Q150 104 160 98", EYE, sw),
        PD("M96 98 L92 101", EYE, 2.2),
        PD("M160 98 L164 101", EYE, 2.2),
    ])


def eye_open(rx=7.5, ry=9.5, cx_l=106, cx_r=150):
    return "\n".join([
        EL(cx_l, 97, rx, ry, EYE, EYED, 1.6),
        EL(cx_r, 97, rx, ry, EYE, EYED, 1.6),
        C(cx_l + 2.5, 93.5, 2.6, "#ffffff"),
        C(cx_r + 2.5, 93.5, 2.6, "#ffffff"),
    ])


# 1. happy - closed joyful eyes + big open smile
expr("happy", "\n".join([brows(soft=True), eye_arcs_up(),
                         open_mouth(15, tongue=True)]))

# 2. smile - open oval eyes + gentle smile curve
expr("smile", "\n".join([brows(soft=True), eye_open(), smile_mouth()]))

# 3. wink - left eye closed with a lash flick, right eye open, cheeky mouth
expr("wink", "\n".join([
    brows(soft=True),
    PD("M97 96 Q106 92 115 97", EYE, 3),
    PD("M115 97 L119 94", EYE, 2.2),
    EL(150, 97, 7.5, 9.5, EYE, EYED, 1.6),
    C(152.5, 93.5, 2.6, "#ffffff"),
    P("M118 118 Q129 115 138 119 Q136 129 127 129 Q119 128 118 118 Z", MOUTH_FILL, MOUTH_LINE, 2),
    P("M130 123 Q136 122 137 127 Q137 132 131 131 Z", TONGUE, TONGUE_DARK, 1.8),
]))

# 4. shy - averted lowered eyes, worried brows, small wavy mouth
expr("shy", "\n".join([
    brows(worried=True),
    EL(109, 100, 5.5, 6.5, EYE),
    EL(147, 100, 5.5, 6.5, EYE),
    PD("M98 91 Q108 87 118 92", EYE, 2.4),
    PD("M138 92 Q148 87 158 92", EYE, 2.4),
    PD("M120 123 Q124 120 128 123 Q132 126 136 123", MOUTH_STROKE, 2.4),
]))

# 5. angry - slanted brows, narrowed eyes, open frown
expr("angry", "\n".join([
    brows(angry=True),
    EL(106, 100, 8, 6, EYE),
    EL(150, 100, 8, 6, EYE),
    PD("M97 95 Q106 93 115 95", EYE, 2.8),
    PD("M141 95 Q150 93 159 95", EYE, 2.8),
    P("M115 127 Q128 120 141 127 Q139 136 128 136 Q117 136 115 127 Z", MOUTH_FILL, MOUTH_LINE, 2),
]))

# 6. sad - worried brows, teary droopy eyes, downturned mouth, one tear
expr("sad", "\n".join([
    brows(worried=True),
    EL(106, 99, 7, 8, EYE, EYED, 1.6),
    EL(150, 99, 7, 8, EYE, EYED, 1.6),
    C(108.5, 95.5, 2.4, "#ffffff"),
    C(152.5, 95.5, 2.4, "#ffffff"),
    PD("M98 104 Q106 107 114 104", "#7fc8f0", 2, opacity=0.8),
    PD("M142 104 Q150 107 158 104", "#7fc8f0", 2, opacity=0.8),
    PD("M118 127 Q128 120 138 127", MOUTH_STROKE, 2.8),
    P("M94 108 C92 112 92 115 94 116 C96 115 96 112 94 108 Z", "#7fc8f0", "#5b9bc9", 1.6),
]))

# 7. surprise - high brows, huge round eyes, small o mouth
expr("surprise", "\n".join([
    brows(raised=True),
    C(106, 97, 10.5, EYE, EYED, 1.6),
    C(150, 97, 10.5, EYE, EYED, 1.6),
    C(103, 93, 3.4, "#ffffff"),
    C(147, 93, 3.4, "#ffffff"),
    C(110, 102, 1.6, "#ffffff", opacity=0.9),
    C(154, 102, 1.6, "#ffffff", opacity=0.9),
    C(128, 125, 6.5, MOUTH_FILL, MOUTH_LINE, 2),
]))

# 8. confused - uneven brows and eyes, squiggle mouth
expr("confused", "\n".join([
    PD("M96 72 Q105 68 114 73", HAIRD, 2.8),
    PD("M141 79 Q150 77 159 76", HAIRD, 2.8),
    EL(104, 96, 9, 10, EYE, EYED, 1.6),
    C(107, 92, 2.8, "#ffffff"),
    EL(150, 99, 6, 7, EYE, EYED, 1.6),
    C(152.5, 96, 2.2, "#ffffff"),
    PD("M116 124 Q120 120 124 124 Q128 128 132 124 Q136 120 140 124", MOUTH_STROKE, 2.6),
]))

# 9. proud - raised brows, closed happy eyes, big grin with teeth
expr("proud", "\n".join([
    brows(raised=True),
    eye_arcs_up(),
    open_mouth(18, teeth=True),
]))

# 10. sleepy - droopy brows, closed sagging eyes, tiny open mouth
expr("sleepy", "\n".join([brows(droopy=True), eye_arcs_down(),
                          C(128, 125, 4, MOUTH_FILL, MOUTH_LINE, 2)]))

# 11. dizzy - spiral eyes, wavy brows, wobbly mouth
expr("dizzy", "\n".join([
    PD("M97 77 Q102 74 106 77 Q110 80 115 77", HAIRD, 2.4),
    PD("M141 77 Q146 74 150 77 Q154 80 159 77", HAIRD, 2.4),
    PL(spiral_pts(106, 97, 9.5, 1.4, 2.2), EYE, 2.6),
    PL(spiral_pts(150, 97, 9.5, 1.4, 2.2), EYE, 2.6),
    PD("M116 124 Q120 120 124 124 Q128 128 132 124 Q136 120 140 124", MOUTH_STROKE, 2.6),
]))

# 12. starstruck - star eyes, high brows, huge sparkling grin
expr("starstruck", "\n".join([
    brows(raised=True),
    P(star(106, 97, 12, 5), EYE, EYED, 1.6),
    P(star(150, 97, 12, 5), EYE, EYED, 1.6),
    C(103.5, 93.5, 2.2, "#ffffff"),
    C(147.5, 93.5, 2.2, "#ffffff"),
    open_mouth(20, tongue=True, teeth=True),
]))

# ---------------------------------------------------------------------------
# Emotes: 64x64 floating icons, fixed colours (their tint channel is "none").
# ---------------------------------------------------------------------------

EMOTES = []


def emote(eid, body):
    EMOTES.append((eid, body))


emote("heart", "\n".join([
    P(heart(32, 30, 16), "#ff6f91", "#d94f70", 3),
    C(25, 22, 3.5, "#ffffff", opacity=0.8),
]))
emote("sparkle", "\n".join([
    P(sparkle4(32, 32, 17), "#ffd166", "#e0a93a", 3),
    P(sparkle4(47, 15, 6), "#ffd166", "#e0a93a", 2),
    C(16, 46, 3, "#ffd166"),
]))
emote("zzz", "\n".join([
    PD("M10 36 L24 36 L10 52 L24 52", "#7f9bd9", 5),
    PD("M30 22 L42 22 L30 38 L42 38", "#7f9bd9", 4),
    PD("M44 8 L54 8 L44 22 L54 22", "#7f9bd9", 3.2),
]))
emote("anger", "\n".join([
    P(star(32, 32, 19, 8, points=8, rot=-90), "#e0484f", "#b93240", 2.5),
    PF(star(32, 32, 9, 4, points=8, rot=-67.5), "#ff9f9f", opacity=0.9),
]))
emote("sweat", "\n".join([
    P("M36 14 C31 22 27 28 27 34 A9 9 0 1 0 45 34 C45 28 41 22 36 14 Z", "#6fb7e8", "#4a90c9", 3),
    P("M20 34 C17 38 15 41 15 44 A5.5 5.5 0 1 0 26 44 C26 41 23 38 20 34 Z", "#6fb7e8", "#4a90c9", 2.2),
    P("M49 42 C47.5 44.5 46 46.5 46 48.5 A4 4 0 1 0 54 48.5 C54 46.5 51 44.5 49 42 Z",
      "#6fb7e8", "#4a90c9", 2),
    C(32, 36, 3, "#ffffff", opacity=0.8),
]))
emote("music", "\n".join([
    PD("M25.5 44 L25.5 18", "#4a3f8f", 3.5),
    PD("M49.5 40 L49.5 14", "#4a3f8f", 3.5),
    P("M25.5 18 L49.5 14 L49.5 21 L25.5 25 Z", "#6a5acd", "#4a3f8f", 2),
    '<g transform="rotate(-20 20 46)">' + EL(20, 46, 6, 4.5, "#6a5acd", "#4a3f8f", 2.5) + "</g>",
    '<g transform="rotate(-20 44 42)">' + EL(44, 42, 6, 4.5, "#6a5acd", "#4a3f8f", 2.5) + "</g>",
]))
emote("exclamation", "\n".join([
    P("M28 10 C28 7 36 7 36 10 L34.5 40 C34.5 44 29.5 44 29.5 40 Z", "#ff8c42", "#d1662a", 2.5),
    C(32, 52, 4.5, "#ff8c42", "#d1662a", 2.5),
]))
emote("question", "\n".join([
    PD("M20 22 C20 10 44 10 44 22 C44 30 34 31 32 38", "#7f9bd9", 6),
    C(32, 52, 5, "#7f9bd9"),
]))
emote("star", "\n".join([
    P(star(32, 32, 18, 7.5), "#ffd166", "#e0a93a", 3),
    C(26, 26, 3, "#ffffff", opacity=0.8),
]))
emote("drop", "\n".join([
    P("M32 8 C40 20 46 28 46 38 A14 14 0 1 1 18 38 C18 28 24 20 32 8 Z", "#8ecae6", "#5b9bc9", 3),
    C(26, 38, 3.5, "#ffffff", opacity=0.8),
    PD("M22 26 C24 22 26 19 29 16", "#ffffff", 2.5, opacity=0.7),
]))
emote("idea", "\n".join([
    PD("M13 18 L8 13", "#e0a93a", 3),
    PD("M51 18 L56 13", "#e0a93a", 3),
    PD("M32 8 L32 2", "#e0a93a", 3),
    C(32, 29, 13, "#ffd166", "#e0a93a", 3),
    PD("M27 29 Q32 24 37 29", "#e0a93a", 2),
    RC(26, 42, 12, 7, 3, "#9aa3b5", "#6f7787", 2.5),
    RC(28, 51, 8, 4, 2, "#9aa3b5", "#6f7787", 2),
]))

# ---------------------------------------------------------------------------
# Props. CORRECTED geometry (supersedes doc §7): all three are 256x256 in the
# same sprite space, feet origin (128, 240), so they line up with the character.
#   desk   - full width 0..256 so desks tile; top board y 176..187, legs to 240,
#            everything above y=176 transparent.
#   laptop - x 80..176, y 138..182, lid facing the viewer with a sticker.
#   sign   - plain hanging board x 48..208, y 60..124 (number overlaid in-game).
# ---------------------------------------------------------------------------

PROPS = []


def prop(pid, body):
    PROPS.append((pid, body))


prop("desk", "\n".join([
    # legs (bottom at y = 240)
    RC(10, 186, 16, 54, 4, "#b5793f", "#8a5c2e"),
    RC(230, 186, 16, 54, 4, "#b5793f", "#8a5c2e"),
    # front apron / panel
    RC(14, 186, 228, 40, 8, "#c2874f", "#96683f"),
    RC(104, 196, 48, 22, 5, "#b5793f", "#8a5c2e", 2.2),
    C(128, 207, 4.5, "#e8c88f", "#8a5c2e", 2),
    # top board: full width so desks tile side by side; top surface at y = 176
    RC(0, 176, 256, 12, 0, "#d29a62", "#96683f"),
]))
prop("laptop", "\n".join([
    # hinge / base resting on the desk top (bottom edge = y 182)
    RC(74, 178, 108, 4, 2, "#3d465c", "#2b3247", 2),
    # lid facing the viewer
    RC(81, 139, 94, 42, 7, "#4a5568", "#323b4c"),
    # sticker logo
    C(128, 161, 8, "#8ecae6", "#2b3247", 2),
    PF(sparkle4(128, 161, 4.5), "#ffffff"),
]))
prop("sign", "\n".join([
    RC(48, 60, 160, 64, 10, "#f7f1e3", "#b9a27e"),
    RCO(58, 70, 140, 44, 6, "#b9a27e", 2, opacity=0.5),
]))

# ---------------------------------------------------------------------------
# Display names (names.json)
# ---------------------------------------------------------------------------

NAMES = {
    # body / arms / face
    "part.body.chibi": {"zh-CN": "团子身体", "en": "Chibi Body"},
    "part.body.slim": {"zh-CN": "纤细身体", "en": "Slim Body"},
    "part.armL.chibi": {"zh-CN": "团子手臂", "en": "Chibi Arm"},
    "part.armL.slender": {"zh-CN": "纤细手臂", "en": "Slender Arm"},
    "part.face.round": {"zh-CN": "圆圆脸", "en": "Round Face"},
    "part.face.oval": {"zh-CN": "鹅蛋脸", "en": "Oval Face"},
    "part.face.squishy": {"zh-CN": "软软脸", "en": "Squishy Face"},
    # eyes
    "part.eyes.dot": {"zh-CN": "豆豆眼", "en": "Dot Eyes"},
    "part.eyes.oval": {"zh-CN": "椭圆眼", "en": "Oval Eyes"},
    "part.eyes.sleepy": {"zh-CN": "睡眼", "en": "Sleepy Eyes"},
    "part.eyes.cat": {"zh-CN": "猫猫眼", "en": "Cat Eyes"},
    "part.eyes.star": {"zh-CN": "星星眼", "en": "Star Eyes"},
    "part.eyes.sparkle": {"zh-CN": "亮晶晶眼", "en": "Sparkle Eyes"},
    # brows
    "part.brows.soft": {"zh-CN": "温柔眉", "en": "Soft Brows"},
    "part.brows.worried": {"zh-CN": "苦恼眉", "en": "Worried Brows"},
    "part.brows.angry": {"zh-CN": "生气眉", "en": "Angry Brows"},
    "part.brows.thick": {"zh-CN": "粗粗眉", "en": "Thick Brows"},
    # mouth
    "part.mouth.smile": {"zh-CN": "微笑", "en": "Smile"},
    "part.mouth.open-laugh": {"zh-CN": "哈哈嘴", "en": "Open Laugh"},
    "part.mouth.cat": {"zh-CN": "猫猫嘴", "en": "Cat Mouth"},
    "part.mouth.flat": {"zh-CN": "抿抿嘴", "en": "Flat Mouth"},
    "part.mouth.grin": {"zh-CN": "咧嘴笑", "en": "Grin"},
    "part.mouth.tongue": {"zh-CN": "吐舌头", "en": "Tongue Out"},
    # blush
    "part.blush.round": {"zh-CN": "圆圆腮红", "en": "Round Blush"},
    "part.blush.lines": {"zh-CN": "线条腮红", "en": "Line Blush"},
    "part.blush.hearts": {"zh-CN": "爱心腮红", "en": "Heart Blush"},
    # hair back
    "part.hair-back.bob-back": {"zh-CN": "波波头内层", "en": "Bob Underlayer"},
    "part.hair-back.short-back": {"zh-CN": "短发内层", "en": "Short Underlayer"},
    "part.hair-back.long": {"zh-CN": "长直发内层", "en": "Long Underlayer"},
    "part.hair-back.twintails": {"zh-CN": "双马尾", "en": "Twintails"},
    "part.hair-back.ponytail": {"zh-CN": "马尾辫", "en": "Ponytail"},
    "part.hair-back.fluffy": {"zh-CN": "蓬蓬发", "en": "Fluffy Mane"},
    "part.hair-back.floor-length": {"zh-CN": "及地长发", "en": "Floor Length"},
    # hair front
    "part.hair-front.bob": {"zh-CN": "波波头", "en": "Bob"},
    "part.hair-front.straight-bangs": {"zh-CN": "齐刘海", "en": "Straight Bangs"},
    "part.hair-front.side-swept": {"zh-CN": "斜刘海", "en": "Side Swept"},
    "part.hair-front.spiky": {"zh-CN": "刺刺头", "en": "Spiky"},
    "part.hair-front.short-crop": {"zh-CN": "小小短发", "en": "Short Crop"},
    "part.hair-front.curly": {"zh-CN": "卷卷刘海", "en": "Curly Bangs"},
    "part.hair-front.hime-cut": {"zh-CN": "公主切", "en": "Hime Cut"},
    "part.hair-front.flame-mohawk": {"zh-CN": "火焰莫西干", "en": "Flame Mohawk"},
    # sidelocks / ahoge
    "part.sidelocks.long": {"zh-CN": "长鬓发", "en": "Long Sidelocks"},
    "part.sidelocks.short": {"zh-CN": "短鬓发", "en": "Short Sidelocks"},
    "part.ahoge.curl": {"zh-CN": "呆毛", "en": "Ahoge Curl"},
    "part.ahoge.heart": {"zh-CN": "爱心呆毛", "en": "Heart Ahoge"},
    "part.ahoge.lightning": {"zh-CN": "闪电呆毛", "en": "Lightning Ahoge"},
    # ears
    "part.ears.cat": {"zh-CN": "猫耳", "en": "Cat Ears"},
    "part.ears.bear": {"zh-CN": "熊耳", "en": "Bear Ears"},
    "part.ears.fox": {"zh-CN": "狐耳", "en": "Fox Ears"},
    "part.ears.bunny": {"zh-CN": "兔耳", "en": "Bunny Ears"},
    "part.ears.elf": {"zh-CN": "精灵耳", "en": "Elf Ears"},
    "part.ears.dragon-horn": {"zh-CN": "龙角", "en": "Dragon Horns"},
    # hats
    "part.hat.beanie": {"zh-CN": "毛线帽", "en": "Beanie"},
    "part.hat.bucket": {"zh-CN": "渔夫帽", "en": "Bucket Hat"},
    "part.hat.beret": {"zh-CN": "贝雷帽", "en": "Beret"},
    "part.hat.straw": {"zh-CN": "草帽", "en": "Straw Hat"},
    "part.hat.witch": {"zh-CN": "魔女帽", "en": "Witch Hat"},
    "part.hat.headphones": {"zh-CN": "耳机", "en": "Headphones"},
    "part.hat.crown": {"zh-CN": "王冠", "en": "Crown"},
    # glasses
    "part.glasses.round": {"zh-CN": "圆框眼镜", "en": "Round Glasses"},
    "part.glasses.half-moon": {"zh-CN": "老花镜", "en": "Half-Moon Glasses"},
    "part.glasses.sunglasses": {"zh-CN": "墨镜", "en": "Sunglasses"},
    "part.glasses.star": {"zh-CN": "星星眼镜", "en": "Star Glasses"},
    # hair accessory
    "part.hair-accessory.clip": {"zh-CN": "小发夹", "en": "Hair Clip"},
    "part.hair-accessory.flower": {"zh-CN": "小花饰", "en": "Flower Pin"},
    "part.hair-accessory.ribbon": {"zh-CN": "蝴蝶结", "en": "Ribbon Bow"},
    "part.hair-accessory.orb-pair": {"zh-CN": "星辉宝珠", "en": "Orb Pair"},
    # tops
    "part.tops.tshirt": {"zh-CN": "T恤", "en": "T-Shirt"},
    "part.tops.hoodie": {"zh-CN": "连帽衫", "en": "Hoodie"},
    "part.tops.sweater": {"zh-CN": "毛衣", "en": "Sweater"},
    "part.tops.sailor": {"zh-CN": "水手服", "en": "Sailor Top"},
    "part.tops.suit": {"zh-CN": "小西装", "en": "Suit"},
    "part.tops.kimono-style": {"zh-CN": "和风浴衣", "en": "Kimono Style"},
    "part.tops.capelet": {"zh-CN": "小披肩", "en": "Capelet"},
    # sleeves
    "part.sleeves.short": {"zh-CN": "短袖", "en": "Short Sleeves"},
    "part.sleeves.long": {"zh-CN": "长袖", "en": "Long Sleeves"},
    "part.sleeves.puff": {"zh-CN": "泡泡袖", "en": "Puff Sleeves"},
    # bottoms
    "part.bottoms.shorts": {"zh-CN": "短裤", "en": "Shorts"},
    "part.bottoms.skirt": {"zh-CN": "A字裙", "en": "Skirt"},
    "part.bottoms.pants": {"zh-CN": "长裤", "en": "Pants"},
    "part.bottoms.pleated": {"zh-CN": "百褶裙", "en": "Pleated Skirt"},
    "part.bottoms.overalls": {"zh-CN": "背带裤", "en": "Overalls"},
    # shoes
    "part.shoes.sneakers": {"zh-CN": "运动鞋", "en": "Sneakers"},
    "part.shoes.sandals": {"zh-CN": "凉鞋", "en": "Sandals"},
    "part.shoes.mary-janes": {"zh-CN": "玛丽珍鞋", "en": "Mary Janes"},
    "part.shoes.boots": {"zh-CN": "小靴子", "en": "Boots"},
    "part.shoes.roller-skates": {"zh-CN": "轮滑鞋", "en": "Roller Skates"},
    # tail / wings / halo
    "part.tail.cat": {"zh-CN": "猫尾巴", "en": "Cat Tail"},
    "part.tail.fox": {"zh-CN": "狐尾巴", "en": "Fox Tail"},
    "part.tail.pony": {"zh-CN": "小马尾巴", "en": "Pony Tail"},
    "part.tail.devil": {"zh-CN": "恶魔尾巴", "en": "Devil Tail"},
    "part.tail.fish": {"zh-CN": "鱼尾巴", "en": "Fish Tail"},
    "part.tail.shooting-star": {"zh-CN": "流星尾巴", "en": "Shooting Star"},
    "part.wings.angel": {"zh-CN": "天使翅膀", "en": "Angel Wings"},
    "part.wings.devil": {"zh-CN": "恶魔翅膀", "en": "Devil Wings"},
    "part.wings.fairy": {"zh-CN": "妖精翅膀", "en": "Fairy Wings"},
    "part.halo.ring": {"zh-CN": "光环", "en": "Halo Ring"},
    "part.halo.heart-halo": {"zh-CN": "爱心光环", "en": "Heart Halo"},
    # expressions
    "expr.happy": {"zh-CN": "开心", "en": "Happy"},
    "expr.smile": {"zh-CN": "微笑", "en": "Smile"},
    "expr.wink": {"zh-CN": "眨眼", "en": "Wink"},
    "expr.shy": {"zh-CN": "害羞", "en": "Shy"},
    "expr.angry": {"zh-CN": "生气", "en": "Angry"},
    "expr.sad": {"zh-CN": "难过", "en": "Sad"},
    "expr.surprise": {"zh-CN": "惊讶", "en": "Surprise"},
    "expr.confused": {"zh-CN": "困惑", "en": "Confused"},
    "expr.proud": {"zh-CN": "骄傲", "en": "Proud"},
    "expr.sleepy": {"zh-CN": "打瞌睡", "en": "Sleepy"},
    "expr.dizzy": {"zh-CN": "晕晕", "en": "Dizzy"},
    "expr.starstruck": {"zh-CN": "崇拜", "en": "Starstruck"},
    # emotes
    "emote.heart": {"zh-CN": "爱心", "en": "Heart"},
    "emote.sparkle": {"zh-CN": "闪闪", "en": "Sparkle"},
    "emote.zzz": {"zh-CN": "呼噜", "en": "Zzz"},
    "emote.anger": {"zh-CN": "怒气", "en": "Anger"},
    "emote.sweat": {"zh-CN": "汗滴", "en": "Sweat"},
    "emote.music": {"zh-CN": "音符", "en": "Music"},
    "emote.exclamation": {"zh-CN": "叹号", "en": "Exclamation"},
    "emote.question": {"zh-CN": "问号", "en": "Question"},
    "emote.star": {"zh-CN": "星星", "en": "Star"},
    "emote.drop": {"zh-CN": "水滴", "en": "Drop"},
    "emote.idea": {"zh-CN": "灵感", "en": "Idea"},
    # props
    "prop.desk": {"zh-CN": "小书桌", "en": "Desk"},
    "prop.laptop": {"zh-CN": "小笔电", "en": "Laptop"},
    "prop.sign": {"zh-CN": "小告示牌", "en": "Sign"},
}

# ---------------------------------------------------------------------------
# Manifest + file writing
# ---------------------------------------------------------------------------

DEFAULT_HEADER = {
    "format": 1,
    "id": "default",
    "name": "DeskNest Base Pack",
    "version": "0.1.0",
    "author": "DeskNest contributors",
    "license": "CC0-1.0",
    "width": 256,
    "height": 256,
    "origin": {"x": 128, "y": 240},
    "faceAnchor": {"x": 128, "y": 92},
    "neck": {"x": 128, "y": 142},
    "pivots": {"armL": {"x": 92, "y": 152}, "armR": {"x": 164, "y": 152}},
    "palettes": {
        "skin": ["#ffe9dc", "#f6d0b5", "#e5b38f", "#c98a62", "#9c6644", "#6f4a2f"],
        "hair": ["#6a5acd", "#3a2f5c", "#8a5a3c", "#e9c46a", "#f28c5b", "#ff7fa8",
                 "#9b5de5", "#4ea8de", "#e9ecef", "#2ec4b6"],
        "eye": ["#3a2f5c", "#7a1f2b", "#1f6f8b", "#3a7d44", "#6a4c93", "#b5541c"],
        "accent": ["#7fd1ae", "#ff9fb0", "#8ecae6", "#ffd166", "#c77dff", "#f4a261",
                   "#9fd356", "#e0aaff"],
    },
}

VALID_SLOTS = {
    "body", "armL", "armR", "face", "eyes", "brows", "mouth", "blush", "hairBack",
    "hairFront", "sidelocks", "ahoge", "ears", "hat", "glasses", "hairAccessory",
    "tops", "sleeves", "bottoms", "shoes", "tail", "wings", "halo", "custom",
}

SUSPECT_TOKEN = re.compile(r"(^|[^{])\{[a-zA-Z]+\}")


def part_entry(p):
    e = {
        "name": p["name"],
        "slot": p["slot"],
        "file": "parts/%s.svg" % p["name"],
        "rarity": p["rarity"],
        "tint": p["tint"],
        "layer": p["layer"],
    }
    if p["starter"] is True:
        e["starter"] = True
        e["source"] = "starter"
    elif p["starter"] is False:
        e["starter"] = False
        e["source"] = "gacha"
    if p["set"]:
        e["set"] = p["set"]
    return e


def check_tokens(text, rel):
    for line in text.splitlines():
        if SUSPECT_TOKEN.search(line):
            raise SystemExit("unresolved single-brace token in %s: %s" % (rel, line.strip()))


def merged_names(base):
    """names.json carries zh-CN and en from this script; names.<locale>.json beside it add other languages."""
    names = {key: dict(by_locale) for key, by_locale in base.items()}
    for extra in sorted(Path(__file__).resolve().parent.glob("names.*.json")):
        locale = extra.name[len("names."):-len(".json")]
        if locale in ("zh-CN", "en"):
            raise SystemExit(extra.name + ": zh-CN and en names live in this script, edit NAMES instead")
        table = json.loads(extra.read_text(encoding="utf-8"))
        unknown = [key for key in table if key not in names]
        if unknown:
            raise SystemExit(extra.name + ": unknown keys: " + ", ".join(unknown[:8]))
        for key, text in table.items():
            names[key][locale] = text
    return names


def write(rel, text):
    path = PACK_DIR / rel
    path.parent.mkdir(parents=True, exist_ok=True)
    check_tokens(text, rel)
    path.write_text(text, encoding="utf-8", newline="\n")


def main():
    manifest_path = PACK_DIR / "pack.json"
    existing = {}
    if manifest_path.exists():
        existing = json.loads(manifest_path.read_text(encoding="utf-8"))

    pack = {k: v for k, v in existing.items()
            if k not in ("parts", "expressions", "emotes", "props")}
    for k, v in DEFAULT_HEADER.items():
        pack.setdefault(k, v)

    # sanity checks on the registry
    seen = set()
    for p in PARTS:
        if p["name"] in seen:
            raise SystemExit("duplicate part name: " + p["name"])
        seen.add(p["name"])
        if p["slot"] not in VALID_SLOTS:
            raise SystemExit("bad slot %r for %s" % (p["slot"], p["name"]))
    starters = {}
    for p in PARTS:
        if p["starter"] is True:
            if p["slot"] in starters:
                raise SystemExit("two starters for slot " + p["slot"])
            starters[p["slot"]] = p["name"]
    for required in ("body", "face", "eyes", "mouth"):
        if required not in starters:
            raise SystemExit("no starter part for required slot " + required)

    # write part svgs
    for p in PARTS:
        write("parts/%s.svg" % p["name"], p["body"] if not p["wrap"] else svg(p["body"]))

    # expressions / emotes / props
    expr_map = {}
    for eid, body in EXPRESSIONS:
        rel = "expressions/%s.svg" % eid
        write(rel, svg(body))
        expr_map[eid] = rel
    emote_map = {}
    for eid, body in EMOTES:
        rel = "emotes/%s.svg" % eid
        write(rel, svg(body, 64, 64))
        emote_map[eid] = rel
    prop_map = {}
    for pid, body in PROPS:
        rel = "props/%s.svg" % pid
        write(rel, svg(body))
        prop_map[pid] = rel

    pack["props"] = prop_map
    pack["expressions"] = expr_map
    pack["emotes"] = emote_map
    pack["parts"] = [part_entry(p) for p in PARTS]

    manifest_path.write_text(json.dumps(pack, indent=2, ensure_ascii=False) + "\n",
                             encoding="utf-8", newline="\n")
    (PACK_DIR / "names.json").write_text(
        json.dumps(merged_names(NAMES), indent=2, ensure_ascii=False) + "\n",
        encoding="utf-8", newline="\n")

    # report
    by_slot = {}
    for p in PARTS:
        by_slot.setdefault(p["slot"], []).append(p["rarity"])
    print("wrote %d parts, %d expressions, %d emotes, %d props" %
          (len(PARTS), len(EXPRESSIONS), len(EMOTES), len(PROPS)))
    for slot in sorted(by_slot):
        rar = by_slot[slot]
        counts = {r: rar.count(r) for r in ("N", "R", "S", "SS") if r in rar}
        print("  %-14s %2d  %s" % (slot, len(rar), counts))
    rar_all = [p["rarity"] for p in PARTS]
    total = len(rar_all)
    print("rarity mix: " + ", ".join(
        "%s %d (%.0f%%)" % (r, rar_all.count(r), 100.0 * rar_all.count(r) / total)
        for r in ("N", "R", "S", "SS")))
    missing_names = [p["name"] for p in PARTS
                     if "part." + p["name"].replace("/", ".") not in NAMES]
    if missing_names:
        raise SystemExit("missing names for: " + ", ".join(missing_names))


if __name__ == "__main__":
    main()
