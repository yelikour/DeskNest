# Changelog

All notable changes to DeskNest are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## 0.2.0 - 2026-12-17

Release-ready demo.

### Added

- Demo edition: the "Windows Demo" export preset (or `--edition=demo` from source) caps the game
  at 4 buddies, level 12 and the N / R capsule pool, marks the studio with a DEMO badge and
  greets a complete demo collection with a finish-line toast. The save is shared with the full
  edition, so progress carries over.
- Background music: a seamless lo-fi loop synthesised at start-up from oscillators and noise, so
  the build ships no audio files. A Music setting, a tray toggle and a settings switch; it
  follows the Mute setting.
- First-run welcome card with the basics ("Got it", or straight into the studio).
- One instance per desktop: a second launch points to the notification-area icon and exits.
- High-DPI support: every window lays out in design pixels and scales with its monitor (125 %,
  150 % ...), with crisp text; `DESKNEST_UI_SCALE` previews other densities on a 100 % screen.
- Settings: confirm-before-quit, show in taskbar, music.
- File logging to `%APPDATA%\DeskNest\logs\` (the five most recent runs are kept), and a
  plain-language dialog when start-up fails instead of a silent exit.
- Trailer mode (`--trailer=<locale>`): a 1920×1080 stage on which a deterministic 56-second
  play-through is scripted (pat, typing, corner peek, capsule machine, dress-up, growth, title
  card) with captions in five languages and stills at chosen moments (`--capture`).
  `tools/trailer.py` records it with Godot's movie maker into an H.264/AAC MP4.
- Store kit: `tools/store_art.py` renders every Steam and itch.io asset — capsules, library
  assets, logos, icons, page background, itch cover — in demo and full editions, using outfits
  the game rasterises itself (`--render-looks`, `store/looks.json`). Copy in `store/copy/`,
  the runbook in `docs/RELEASE.md`, a SteamPipe helper in `tools/steam/prepare.py` and a pre-flight
  check, `tools/release_check.py`, that re-verifies a finished release (versions, builds, trailers,
  screenshots, art sizes, tests, a smoke start) before anything is uploaded.
- Save migrations: saves without a version number are migrated; saves from a newer version are
  rejected with a clear error instead of crashing.
- Locale codes such as `ko_KR` and `en_US` are understood.
- Nine tests for the demo edition's limits (111 in total).

### Fixed

- The first speech bubble of a session kept the height it had at zero width and stretched up
  the screen.
- The right-click menu stopped taking clicks as soon as the pointer left the buddy; the overlay
  now stays interactive while the menu is open.
- `WM_RBUTTONUP` held the wrong value (0x0204); it is now `WM_RBUTTONDOWN = 0x0204` and
  `WM_RBUTTONUP = 0x0205`, with the tray menu opening on the press it always used.
- The dress-up page was taller than a studio of the default size, leaving the custom-piece
  upload (and the footer's Random look / Reset) below the fold; the preview is shorter and
  eight colour swatches fit a line, so the whole page is on screen.

## 0.1.0 - 2026-12-17

First public release.

### Added

- Desktop overlay with three modes: stand, row (types along with your keystrokes, with a daily
  keystroke counter) and corner peek; transparent, always-on-top, click-through outside the
  characters, multi-monitor aware.
- Interaction: pat, poke, stroke, drag to move, right-click menu, system-tray menu.
- Progression: levels up to 60, friendship, five personality traits, moods, 16 inspiration
  events with time windows and requirements.
- Economy: coins, gems, skill points, shards and treats; idle income, keystroke drops, offline
  earnings, focus timer, daily gift, discovery milestones.
- Capsule machine with published rates (N 80 % / R 16 % / S 3.4 % / SS 0.6 %), pity at 50 pulls
  for S and 150 for SS, guaranteed Rare in a ten-pull; merge three duplicates into the next
  rarity; dismantle spares into shards; exchange shards for specific pieces.
- Dress up: 24 part slots, four colour channels, random looks, custom pieces from your own PNGs.
- Twelve expressions and six acts, unlocked with gems and skill points.
- Visits: export a buddy as a visit-card file, welcome friends' buddies as guests.
- Studio with nine pages: buddies, dress up, capsules, merge, wardrobe, collection, personality,
  visits, settings.
- Settings: language, always on top, displays, typing sync, keystroke counter, start with Windows,
  sound, text size, frame-rate cap, reduce motion, opacity, offline cap, export save, reset.
- Languages: Simplified Chinese, Traditional Chinese, English, Japanese, Korean.
- Art pack format v1 with a generated original placeholder pack (98 parts), documented in
  `docs/ASSET_PACK.md`.
- Unit tests for the game logic (`tests/DeskNest.Tests`, 102 tests) and automation flags for
  screenshot-based checks of the real windows.
