# DeskNest art pack format (v1)

An **art pack** is a plain folder of images plus one `pack.json`. Drop it into
`assets/packs/` (bundled), `packs/` next to an exported `DeskNest.exe`, or
`%APPDATA%/DeskNest/packs/` and every character can wear it. No engine knowledge is
needed to make one, which is deliberate: the whole point is that art can be produced by
artists *or* by image models and swapped in without touching code.

The bundled pack, `assets/packs/default`, is original artwork released under **CC0-1.0**.
Every pack must declare its own `license`; only ship art you have the rights to.

> DeskNest ships no assets from any other game. Packs whose content you do not have the
> right to redistribute must stay out of the repository (see `CONTRIBUTING.md`).

---

## 1. Layout

```
<pack-id>/
├─ pack.json
├─ names.json                   display names per language (see §11)
├─ parts/<family>/<name>.svg      one file per wearable piece (png is fine too)
├─ expressions/<id>.svg           face overlays for emotes
├─ emotes/<id>.svg                64x64 floating icons
└─ props/<id>.svg                 desk, laptop, sign ...
```

A pack **id** must match `[a-z0-9][a-z0-9-_]{1,31}`. The id of the pack that defines
sprite space and palettes is the *base pack* (`default` unless configured otherwise).

## 2. `pack.json`

```jsonc
{
  "format": 1,                       // always 1 for this revision
  "id": "default",
  "name": "DeskNest Base Pack",
  "version": "0.1.0",                // semver, shown in the pack list
  "author": "DeskNest contributors",
  "license": "CC0-1.0",              // SPDX id or free text

  // Sprite space. Every part of this pack is drawn on this canvas.
  "width": 256,
  "height": 256,
  "origin":    { "x": 128, "y": 240 },   // where the feet touch the ground
  "faceAnchor":{ "x": 128, "y": 92 },    // centre of the face
  "neck":      { "x": 128, "y": 142 },   // head pivot for bob / tilt

  // Limb pivots in sprite space. armR is mirrored automatically from armL
  // when a look has no dedicated right-arm part.
  "pivots": { "armL": { "x": 92, "y": 152 }, "armR": { "x": 164, "y": 152 } },

  "palettes": {
    "skin":   ["#ffe9dc", "..."],
    "hair":   ["#6a5acd", "..."],
    "eye":    ["#3a2f5c", "..."],
    "accent": ["#7fd1ae", "..."]
  },

  "props":       { "desk": "props/desk.svg", "laptop": "props/laptop.svg", "sign": "props/sign.svg" },
  "expressions": { "happy": "expressions/happy.svg", "...": "..." },
  "emotes":      { "heart": "emotes/heart.svg", "...": "..." },

  "parts": [ /* see below */ ]
}
```

### Part entry

```jsonc
{
  "name": "hair-front/bob",   // unique inside the pack; "<family>/<piece>"
  "slot": "hairFront",        // see the slot table
  "file": "parts/hair-front/bob.svg",
  "rarity": "N",              // N | R | S | SS
  "tint": "hair",             // none | skin | hair | eye | accent  (which palette colours {{tint}})
  "layer": 80,                // draw order inside the slot group, higher is on top
  "starter": true,            // new characters wear exactly one starter part per required slot
  "set": "everyday",          // optional theme tag, used for set rewards in the collection book
  "source": "starter",        // starter | gacha | craft | reward   (omitted = gacha)
  "tintMask": "parts/x/y-mask.png"   // png parts only, see §6
}
```

A part's global id is `<pack-id>:<name>`, e.g. `default:hair-front/bob`.

## 3. Slots, groups and draw order

Parts are attached to **bones** so they move together. Groups are drawn in this order:

| # | Group   | Slots (and their default `layer`)                                                    |
|---|---------|--------------------------------------------------------------------------------------|
| 1 | `back`  | wings 10, tail 20, hairBack 30                                                        |
| 2 | `body`  | body 10, bottoms 20, tops 30, shoes 40                                                |
| 3 | `armL`  | armL 10, sleeves 20                                                                   |
| 4 | `armR`  | armR 10 (or the mirrored armL), mirrored sleeves 20                                   |
| 5 | `head`  | face 10, blush 20, mouth 30, eyes 40, brows 50, ears 60, sidelocks 70, hairFront 80, ahoge 85, glasses 90, hat 100, hairAccessory 110 |
| 6 | `front` | halo 10, custom 20                                                                    |

Within a group parts are sorted by `layer`. Use the defaults unless a piece has a reason
to differ (for example a hat that should sit *under* a veil-like hair piece).

Required slots — a look always has them: **body, face, eyes, mouth**. Everything else is
optional. Exactly one part per required slot must be marked `starter: true`; other slots
may also have a starter part (the bundled pack does, so a new character is fully dressed).

Slot names in JSON are camelCase: `body, armL, armR, face, eyes, brows, mouth, blush,
hairBack, hairFront, sidelocks, ahoge, ears, hat, glasses, hairAccessory, tops, sleeves,
bottoms, shoes, tail, wings, halo, custom`.

## 4. Sprite space and anatomy

All coordinates are pixels on the pack canvas (256x256 unless the pack says otherwise),
origin at the top-left. The character stands centred on `x = 128` with the feet at
`origin.y`. Parts from different families are designed to overlap exactly, so keep to the
guide below. The starter parts of the `default` pack are a worked example of every rule.

```
        y=38   ┌───────────────┐          head circle: centre (128, 92), radius 54
               │    hairFront  │          hair cap spans roughly x 70..186, y 30..100
      y=74-79  │  brows        │          brow arcs above the eyes
       y=97    │  eyes (106/150)│         eye centres at x = 106 and x = 150
      y=112    │ blush 88 / 168 │
      y=123    │    mouth      │          mouth centre (128, 123)
      y=142    ├───────┬───────┤          neck / head pivot
       y=138   │ ╲    tops    ╱ │          torso: shoulders x 104..152, hips x 97..159
   shoulders   │arm╲         ╱arm│         arm pivots (92,152) and (164,152)
   (92/164,152)│L   │ body  │  R│          arm: 20 wide, hangs to y ≈ 206
      y=190    │    ┌───────┐   │          hips: bottoms cover y 178..215 (pants to 225)
      y=201    │    │bottoms│   │
      y=223    │   shoes       │          feet y 223..240
      y=240    └────┴─────────┴──┘          ground (origin)
```

- **body**: torso plus two legs (x 104..125 and 131..152, y 186..240). Skin tinted.
- **armL**: the arm on the *viewer's left*. The right arm mirrors it around x = 128.
- **sleeves**: drawn once for the left arm, in the same space as `armL`; mirrored for the right.
- **hairBack** sits behind the body and head; **hairFront** covers the top of the head with
  bangs reaching roughly y 70..100; **sidelocks** hang in front of the face sides;
  **ahoge** pokes up from (128, 38).
- **ears** (animal) poke out above the hair at roughly (92, 44) and (164, 44).
- **hat** sits on the crown (y 10..60); **glasses** frame the eyes; **hairAccessory**
  is usually near (166, 62).
- **tail** attaches behind the hips at (128, 185); **wings** behind the shoulders at
  (96, 150) / (160, 150); **halo** floats above the head around (128, 20).
- Bottoms and tops must cover the torso fully so the body underneath never peeks out
  (except skin on purpose, e.g. a crop top).

## 5. Colour tokens

SVG parts may contain tokens instead of hard-coded colours; DeskNest substitutes them
per character, which is how one hair file serves every hair colour.

| Token                     | Replaced by                                                   |
|---------------------------|---------------------------------------------------------------|
| `{{tint}}` `{{tintDark}}` | the part's `tint` channel and its darker outline shade         |
| `{{skin}}` `{{hair}}` `{{eye}}` `{{accent}}` | that palette channel of the character            |
| `{{skinDark}}` `{{hairDark}}` `{{eyeDark}}` `{{accentDark}}` | the same, darkened by 28 % |

Tokens go wherever a colour goes: `fill="{{tint}}" stroke="{{tintDark}}"`. Unresolved
tokens render black, so the preview tool (§9) is the quickest check.

SVG support is the [ThorVG](https://github.com/thorvg/thorvg) subset: paths, the basic
shape elements, groups, `linearGradient` / `radialGradient`, `clipPath`, `opacity` and
`transform`. Use inline presentation attributes only — no CSS blocks, classes, filters,
text, embedded images or animation elements. Line art should be a plain stroke.

Style of the bundled pack: flat fills, 2.5 px outline in `{{...Dark}}`, rounded joins.
A replacement pack may use any style as long as it follows the space, slots and layers.

## 6. PNG parts

PNGs work for any part: same 256x256 canvas, transparent background, straight (unpremultiplied)
alpha. They cannot be recoloured by tokens, so a tintable PNG part needs a **tint mask**:
a second PNG with the same dimensions whose **alpha** marks the recoloured area and whose
grey level is a shading multiplier (50 % grey = the palette colour unchanged, lighter =
brighter, darker = darker). Declare it as `tintMask`.

This is the format image models should produce: the base render plus a neutral shading
mask for whichever region should follow the palette (usually hair, eyes or the main fabric).

## 7. Expressions, emotes and props

- `expressions/<id>.svg` — a 256x256 overlay containing *only* eyes, brows and mouth for
  one emotion. While an expression is active the character's own eyes, brows and mouth
  are hidden and this file is drawn in their place. `{{eye}}` is allowed. Required ids:
  `happy, smile, wink, shy, angry, sad, surprise, confused, proud, sleepy, dizzy, starstruck`.
- `emotes/<id>.svg` — 64x64 icons that float up in a bubble: `heart, sparkle, zzz, anger,
  sweat, music, exclamation, question, star, drop, idea`.
- `props/<id>.svg` — drawn in the **same 256x256 sprite space and origin as the parts**,
  so they line up with a character without offsets. The engine positions them itself; a
  pack may omit any of them and the engine draws a plain fallback.
  - `desk`: top surface on the line `y = 182`, spanning the full width `x = 0..256` so
    desks tile seamlessly in a row. Apron and legs reach down to `y = 240`. Nothing above
    `y = 176`: the character's head and shoulders must stay visible.
  - `laptop`: open laptop seen from the front, lid facing the viewer, `x = 80..176`,
    `y = 138..182`, resting on the desk top. It must not rise above `y = 138`, so the
    character's mouth (y = 123) stays visible.
  - `sign`: a small counter board, about 160x64 around the centre (the engine overlays a
    number on it).

## 8. Rarity, sets and where parts come from

- `source: "starter"` parts are free and unlimited. `gacha` parts come from the capsule
  machine and can be synthesised upward. `craft` / `reward` parts are handed out by
  milestones and events.
- Aim for roughly 55 % N, 30 % R, 15 % S+SS across a pack so early pulls feel varied.
- `set` groups parts into themes (e.g. `everyday`, `sailor`, `witch`). A set with at
  least three gacha parts pays a gem reward when the player discovers all of them.

## 9. Previewing

```bash
# from the project root, with the Godot 4.8 .NET build on PATH
godot --headless --path . --script res://tools/preview_pack.gd -- \
  --pack=res://assets/packs/default --out=preview.png --scale=1
```

Tile 0 is the starter look. Every other tile shows one part on top of the starter look,
then expressions, emotes and props. The legend is printed to the terminal. Open the PNG
and check three things: each part sits on the anatomy, nothing required peeks out, and
colours resolved (black = a token was misspelled).

## 10. Making art with image models

The engine was built so that generated art is a drop-in replacement.

1. **Start from the guide.** Give the model the anatomy in §4 as a transparent template
   (export the starter look with everything but the target slot hidden) and ask for one
   slot at a time on a 256x256 transparent canvas.
2. **Ask for the pair.** For tintable regions request a second image: "a neutral grey
   shading map on transparent background, covering only the hair" — that is the `tintMask`.
3. **Cut on transparent background.** If the model cannot output alpha, render on pure
   magenta `#ff00ff` and key it out; keep anti-aliased edges by despilling.
4. **Register it.** Add the entry to `pack.json` with the right slot and layer, run the
   preview, fix alignment.
5. **Name it.** Add its display name to the pack's `names.json` (§11) — at least `en` and
   `zh-CN`.

Suggested prompt skeleton:

> Cute chibi desktop-pet asset, flat vector style, thick soft outline, front view,
> centered on a 256x256 transparent canvas. **Only** the `<slot>` for a character whose
> head is a circle centred at (128, 92) r=54, body below it, feet at y=240. Pure flat
> colors, no shading gradients, no background, no text. Slot: `<description>`.

Keep a record of which model and licence produced each pack, in the pack's `license`.

## 11. Names (`names.json`)

Players see names, not ids, so every part, expression, emote and prop should have one,
in as many languages as you can offer:

```json
{
  "part.body.chibi": { "en": "Chibi Body", "zh-CN": "团子身体", "ja": "ちびボディ" },
  "expr.happy":      { "en": "Happy", "zh-CN": "开心" },
  "emote.heart":     { "en": "Heart", "zh-CN": "爱心" },
  "prop.desk":       { "en": "Desk", "zh-CN": "书桌" }
}
```

The key is the part's `name` from `pack.json` with `/` turned into `.`, prefixed by
`part.`, `expr.`, `emote.` or `prop.`. Each entry maps a locale code to its text. Lookup
uses the player's language, then `en`, and finally the id itself with dashes turned into
spaces. Pack names never override strings of the application itself.

Locale codes match the files in `i18n/`: `zh-CN`, `zh-TW`, `en`, `ja`, `ko`.

For the **bundled** pack, `names.json` is generated: Simplified Chinese and English names
live in the `NAMES` table of `tools/artgen/generate_default_pack.py`, and each other
language lives in its own flat file beside it, `tools/artgen/names.<locale>.json`
(`{ "part.body.chibi": "團子身體", ... }`). The generator merges them, and refuses
unknown keys, so adding a language for the bundled art is just a matter of adding a file
and re-running the generator.

## 12. Player-uploaded pieces

Besides packs, players can upload their own PNG on the studio's dress-up page. These are
stored per user, never in the repository:

- the image is copied to `%APPDATA%/DeskNest/custom-parts/<name>.png`;
- a part entry is appended to `save.json` (`customParts`) with the source `custom`, and
  indexed as if it belonged to a pack with the id `custom`;
- an image that is exactly the base pack's canvas size (256x256) is used pixel for pixel,
  positioned as drawn; any other size is treated as a *sticker*: scaled down to fit and
  set down with its bottom edge on the character's origin;
- only optional slots accept uploads, so a look always has a body and a face;
- uploaded pieces are always owned, can never come out of the capsule machine, and do not
  count towards discovery milestones.

They can be worn like any other piece and deleted again from the same card.
