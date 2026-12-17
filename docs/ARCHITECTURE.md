# Architecture

DeskNest is a Godot 4.8 (.NET) application written in C#. This document explains how the pieces
fit together and why they are split the way they are. It is meant to be read once before a first
change; each section points at the files it describes.

```
                ┌──────────────────────────── GameApp (src/App) ────────────────────────────┐
                │  owns everything, started from scenes/main.tscn                          │
                │                                                                          │
  user:// ───▶  │  SaveIO ──▶ GameState ◀── Catalog ◀── PackLoader ◀── assets/packs/*      │
  save.json     │              │  ▲         (core/DeskNest.Core, no Godot types)             │
                │              │  └── GameEvent[] ──┐                                     │
                │              ▼                    │                                     │
                │  PetOverlay (one per display) ◀───┘   StudioWindow (one)                  │
                │    PetView → CharacterRig ─ PetAnimator   └─ TabView × 9                   │
                │                                                                          │
                │  Platform: WindowChrome · KeyboardHook · TrayIcon · AutoStart (Win32)     │
                └──────────────────────────────────────────────────────────────────────────┘
```

## 1. Layers

### `core/DeskNest.Core` — the rules, with no engine

Everything that decides what the game *is* lives here and references no Godot type. It is plain C#
targeting .NET 10, which is what makes it testable with xUnit and portable if the presentation
layer is ever rewritten.

| File | Responsibility |
| --- | --- |
| `Models.cs` | Data shapes: `Oc` (a character), `PartDef`, `ArtPack`, `SaveData`, `Settings`, enums for slots, rarities, moods, acts, emotions. |
| `GameState.cs` | The single source of truth. Every change is a method on `GameState`; every method validates its preconditions, mutates `Data`, and reports what happened by emitting `GameEvent`s. |
| `Balance.cs` | All tuning numbers in one place (economy rates, pity counters, daily caps) plus `IClock` / `FakeClock`. |
| `Catalog.cs` | Static slot metadata and the merged index of every loaded pack plus custom pieces. |
| `Rng.cs` | Seeded generator; every random draw in the rules goes through it so a seed reproduces a session. |
| `SaveIO.cs` | Save serialisation, versioned migrations, atomic file writes. |
| `I18n.cs` | Key lookup with English fallback, numbered variants, mood-specific pools, placeholder filling. |

**Commands and events.** The UI never edits `SaveData` directly. It calls a command such as
`State.Equip(...)`; the command raises `GameRuleException` with an i18n key when a rule forbids
the change ("that unique piece is already worn"), otherwise mutates state, bumps `Revision`, and
queues events. Events are flushed once per command as a single `GameEvent[]`, so a listener sees
"three coins, one item, one level-up" as one batch.

**Two kinds of change.** `Touch()` means "the structure changed" (revision bump, UI rebuilds).
`Dirty()` means "a high-frequency counter changed" (keystrokes, idle drip): it is saved, but the
UI is not rebuilt for it.

**Time.** All time comes from `IClock`. `Tick(dt)` advances the simulation (idle income,
inspiration scheduling, guests leaving, focus completion); wall-clock time (`NowLocal`) drives
day boundaries and time-of-day windows. A gap of over two minutes between ticks is treated as
offline time and paid at the offline rate.

### `src/Art` — packs on disk to textures in memory

`PackLoader` finds pack folders (`res://assets/packs`, then `packs/` beside an exported
executable, then `user://packs`), reads each `pack.json`, and builds the `Catalog`. For every
(part, colour-combination) it rasterises the SVG with the colour tokens (`{{tint}}`, `{{skin}}`,
…) substituted, and caches the result with an LRU cap. `CustomPieces` imports a player's PNG into
the user folder and turns it into a `PartDef`. The pack format itself is specified in
[ASSET_PACK.md](ASSET_PACK.md).

### `src/Pet` — drawing and animating a character

`CharacterRig` is a `Node2D` with six bones (`back`, `body`, `armL`, `armR`, `head`, `front`).
`SetLook` attaches each worn part's texture to its bone. Nothing here is keyframed: `PetAnimator`
computes a `Pose` struct every frame from a small state (`PetAnimState`: walking, typing, last
key side, current act, squash, sleeping, blink) and `CharacterRig.Apply(pose)` turns the pose
into bone rotations, offsets and scales. Blinking squashes the eye sprites; hopping offsets the
whole rig. This is what lets any art pack animate without shipping animation data.

### `src/Overlay` — the desktop itself

`PetOverlay` is one transparent, always-on-top window per display. Each frame it:

1. lays pets out for their mode (stand / row at a desk with a laptop / corner peek),
2. runs behaviour (wandering, idle lines, acts, sleeping at night, pending-inspiration markers),
3. advances each `PetView` and its animator,
4. polls the cursor and toggles the `WS_EX_TRANSPARENT` style so the window is click-through
   everywhere except on a pet, its bubble or a dialog.

Input: click the head to pat, the body to poke, hold on the head to stroke, drag to move,
right-click for the native popup menu. Menu and tray commands arrive as integers and are
dispatched on the main thread.

### `src/Studio` — the management window

A normal OS window. `StudioWindow` builds the chrome (currency chips, tab strip, scrolling
content, toasts) and hosts nine `TabView` pages. A `TabView` is rebuilt from scratch whenever
`State.Revision` changes (checked a few times per second, never while a text field has focus or
the mouse button is held). Because pages are pure functions of state, no page keeps its own copy
of anything; `RefreshLight()` exists for the few values that change faster than rebuilds
(timers, counters). `PreviewRig` renders a live character into a `SubViewport`.

### `src/App` — composition root

`GameApp` is the main scene. Its start-up order is deliberate: load packs → load (or create) the
save → load strings → build `GameState` → apply offline gain → create the overlay windows →
create the studio → tray icon → keyboard hook. If no art pack can be found it shows a native
message box explaining where packs must live and exits. It also owns saving (every five seconds
when dirty), tray refresh, and the command-line automation flags listed in
[CONTRIBUTING.md](../CONTRIBUTING.md#command-line-flags).

### `src/Platform` — the Win32 layer

| File | What it does |
| --- | --- |
| `Win32.cs` | P/Invoke declarations only. |
| `WindowChrome.cs` | Tool-window style (no taskbar button, no activation), always-on-top, click-through, bring-to-front, hide from screen capture. |
| `KeyboardHook.cs` | A `WH_KEYBOARD_LL` hook on its own thread with its own message loop. **Privacy by construction**: the callback reduces each event to a `bool` (left or right half of the keyboard) plus its timing, and pushes that into a queue. The virtual-key code is never written anywhere. Injected events are ignored. |
| `TrayIcon.cs` | `Shell_NotifyIconW` with a hidden message-only window on its own thread; menu choices are queued and drained on the main thread. |
| `AutoStart.cs` | The per-user Run registry key. |
| `SingleInstance.cs` | A named mutex per profile and edition; the key hashes the profile folder so test profiles do not block the real one. |

## 2. Threading

Three threads, one direction of flow. The main thread runs Godot and all game logic. The hook
thread only ever enqueues `bool`s into a `ConcurrentQueue`. The tray thread only ever enqueues
command ids into a queue. Neither touches `GameState`. No locking is needed beyond the queues.

## 3. Data formats

**Save** (`%APPDATA%\DeskNest\save.json`): camelCase JSON, `"format": "desknest-save"`,
`"version": 1`. `SaveIO.Deserialize` upgrades older versions through an ordered migration table,
refuses newer ones (so a save from a newer build is never silently downgraded — it is kept as
`save.broken.json`), and `Normalize` fills in any collection an older or hand-edited file left
out. Writes go to a temp file and are swapped in; the previous save is kept as `.bak`.

**Strings**: one flat JSON file per language in `i18n/` (`key → text`), plus optional page
fragments in `i18n/pages/` (`key → { locale: text }`) so a feature can carry its own strings, plus
each pack's `names.json` for part names. Lookup order is the current language, then English, then
the key itself. Numbered variants (`line.idle.0 … n`) are picked at random; mood-specific pools
(`line.idle.happy.0`) are preferred 60 % of the time. `{name} {claim} {prefix} {suffix} {user}`
are filled from the character and its "setting card".

**Inspirations** (`data/inspirations.json`): event definitions with weight, cooldown, optional
time-of-day window, level/friendship requirements and two to four options with rewards.

**Art packs**: see [ASSET_PACK.md](ASSET_PACK.md).

## 4. Exported build

Godot's exporter cannot see into `assets/packs/` (the folder is `.gdignore`d so the editor never
imports a few hundred SVGs), so `tools/build.py` exports the executable and then copies the packs
beside it:

```
DeskNest.exe
DeskNest.pck
data_DeskNest_windows_x86_64/   (the game's assemblies and the .NET runtime)
packs/default/                  (plain files: replace them to reskin the game)
```

`PackLoader.FindPackDirs` looks in `packs/` next to the executable when not running from the
editor, which is also how players install extra packs.

## 5. Testing

- `tests/DeskNest.Tests` (xUnit) covers the core: economy, gacha rates and pity, merging and
  dismantling, equipment rules, save round-trips and failure modes, inspiration scheduling,
  offline income, string lookup, and the integrity of the shipped data files (every inspiration
  has text in every language, every language covers exactly the same keys).
- The application has automation flags (`--smoke-test`, `--screenshot`, `--studio`, `--mode`,
  `--demo`, `--import-png`, `--debug-layout`, `--click`) used to verify the real windows without
  touching the mouse; `DESKNEST_USER_DIR` redirects the save so these runs never touch a real one.
  `--click` posts real Win32 mouse messages, so the context menu and the welcome card are
  checked through the same path a pointer takes.

## 5.1 Editions

`GameState.Edition` is `Full` or `Demo`. The demo is the same binary with one feature switch
(`demo` in the export preset, or `--edition=demo`): `LevelCap`, `IsAvailable` and the capsule
pool narrow to `Balance.DemoMaxLevel`, `DemoMaxOcs` and pieces up to Rare, and `CheckMilestones`
ends with a finish line. Both editions read the same save, so the full game picks up where the
demo stopped.

## 5.2 Windows, density and scale

Godot reports a monitor's scale but scales nothing by itself. `Ui.ScaleContent` therefore lays
every window out in design pixels and sets `ContentScaleFactor` to the monitor's scale (overridden
by `DESKNEST_UI_SCALE` for tests), so text stays crisp and layouts never change. The studio and
the overlays are native windows of their own (the overlay must be click-through except on the
characters, which an embedded window could never be); the context menu is embedded in its
overlay, and while it is open the overlay takes clicks everywhere, or its lower entries would
fall through to the desktop.

## 5.3 Music

`src/App/Music.cs` synthesises an eight-bar lo-fi loop (chords, bass, a pentatonic melody,
drums, vinyl noise) on a worker thread into one 16-bit stereo buffer with every tail wrapped
around the loop point, then plays it as a forward-looping `AudioStreamWav`. Nothing is read from
disk and no audio file ships. `--export-music=<path>` writes the loop as a WAV so it can be
measured.

## 5.4 Trailer mode and store art

`--trailer=<locale>` replaces the desktop with a painted 1920×1080 stage and hands control to
`src/Trailer/TrailerDirector.cs`: a list of cues at fixed times that pat the buddy, switch
modes, type, open the studio (embedded in the stage for the recording) and press its buttons
by finding them by text. A scripted pointer stands in for the player's hand; it is drawn in a
canvas layer that moves into whichever window is on top (the studio's own while the studio is
open), because embedded windows are drawn above every canvas layer of the stage. Dice are
seeded, idle behaviour is switched off and the run plays in a
temporary profile, so every recording is identical. `tools/trailer.py` drives Godot's movie
maker (PNG frames plus a WAV) and encodes the result. `--render-looks` goes through
`PackLoader.Compose` at four times the in-game resolution to give `tools/store_art.py` the
characters it composes the store capsules from.

## 6. Known limitations

- Windows only. The core, the art loader and the studio are engine-portable; the overlay's
  window styles, hook, tray and auto-start are Win32.
- One art pack is bundled, and it is a deliberately simple placeholder set.
- Animation is procedural, so packs cannot ship their own keyframes yet.
- "Visits" exchange files by hand; there is no networking by design.
