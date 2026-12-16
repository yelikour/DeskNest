# Changelog

All notable changes to DeskNest are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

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
