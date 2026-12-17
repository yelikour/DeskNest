# Contributing to DeskNest

Thank you for helping. This page covers setting up a development environment, the everyday
commands, and the rules that keep the project healthy — including, importantly, what art may be
committed. The [architecture overview](docs/ARCHITECTURE.md) explains where things live; the
[art pack specification](docs/ASSET_PACK.md) is required reading for art work.

There are four ways to contribute, and all are welcome: **code**, **art**, **translations** and
**bug reports**.

## Development setup

You need:

| Tool | Version | Notes |
| --- | --- | --- |
| Windows | 10 or 11, x64 | The overlay uses Win32 APIs. |
| Godot | **4.8, .NET build** | The download's name ends in `mono_win64`; the plain build cannot run C#. |
| .NET SDK | **10** | Godot 4.8's C# bindings target .NET 10. |
| Git for Windows | any | Its Git Bash runs the helper scripts. |
| Python | 3.10 or newer | Only for the helper scripts (build, art generator, icon, store kit, trailer, release check). The build itself needs no packages; the others say what they need with each command. |

### Step by step

1. **Install Godot 4.8 .NET** anywhere. Nothing has to be on PATH: `tools/dev-env.sh` looks under
   `%LOCALAPPDATA%\Programs\Godot\*\` and `C:\Program Files\Godot*\`, or takes an explicit path
   from the `DESKNEST_GODOT` environment variable.
2. **Install the export templates** (only needed to build the Windows release). Install the
   matching `Godot_v4.8-stable_mono_export_templates.tpz` from the same release. If you extract it
   by hand, the files must end up directly in
   `%APPDATA%\Godot\export_templates\4.8.stable.mono\` — the archive contains a `templates\`
   folder, so move its *contents* up one level, otherwise exporting reports "No export template
   found".
3. **Install the .NET 10 SDK.** A per-user install under `%LOCALAPPDATA%\Microsoft\dotnet` is
   fine. If an older .NET runtime is also installed machine-wide, Godot may pick that one and
   fail to start the C# runtime (`hostfxr_initialize_for_runtime_config failed`);
   `tools/dev-env.sh` prevents this by putting the right `dotnet` first on PATH and setting
   `DOTNET_ROOT` — for the current shell only, nothing machine-wide is changed.
4. **Open a Git Bash shell in the repository** and run:

   ```bash
   source tools/dev-env.sh
   dotnet build DeskNest.sln -c Debug
   ```

   Both steps should end without errors or warnings.

### Notes for mainland China

These are what worked for the maintainers; use whatever is fastest for you.

- GitHub release assets (Godot, export templates) downloaded through `https://gh-proxy.com/`
  as a prefix to the original `github.com/.../releases/download/...` URL. Verify the SHA-256 of
  everything you download against the digests published with the release.
- nuget.org already redirects to its Azure China mirror, so `dotnet restore` works as is.
- The .NET SDK can be fetched from `https://builds.dotnet.microsoft.com/dotnet/Sdk/` (choose the
  `win-x64.zip` of the 10.0.x line you want) and unzipped into
  `%LOCALAPPDATA%\Microsoft\dotnet`.

## Everyday commands

All commands are run from the repository root in Git Bash, after `source tools/dev-env.sh`.

| To do this | Run |
| --- | --- |
| Compile | `dotnet build DeskNest.sln -c Debug` |
| Run the game from source | `"$DESKNEST_GODOT" --path .` |
| Run the unit tests | `dotnet test tests/DeskNest.Tests` |
| Open the game on a studio page | `"$DESKNEST_GODOT" --path . -- --studio=capsule` |
| Take a screenshot of the overlay | `"$DESKNEST_GODOT" --path . -- --smoke-test "--screenshot=shot.png\|150"` |
| Take a screenshot of a studio page | `"$DESKNEST_GODOT" --path . -- --smoke-test "--screenshot=shot.png\|150\|studio" --studio=buddies` |
| Preview an art pack as a contact sheet | `"$DESKNEST_GODOT" --headless --path . --script res://tools/preview_pack.gd -- --pack=res://assets/packs/default --out=preview.png` |
| Regenerate the bundled pack | `python tools/artgen/generate_default_pack.py` |
| Rebuild the icon | `python tools/make_icon.py` |
| Export the Windows build (+ zip) | `python tools/build.py --zip` |
| Export the demo edition as well | `python tools/build.py --edition all --zip` |
| Generate the Steam / itch.io store kit | `python tools/store_art.py --edition demo` (needs Pillow 10+ and numpy) |
| Record the trailer and the store screenshots | `python tools/trailer.py` (needs ffmpeg) |
| Prepare a SteamPipe upload | `python tools/steam/prepare.py --edition demo --app <App ID> --depot <Depot ID>` |
| Check that a release is complete | `python tools/release_check.py --tests --smoke` (Pillow and ffprobe optional) |

The quotation marks around `--screenshot=...` matter: its parts are separated by `|`, which the
shell would otherwise treat as a pipe.

### Command-line flags

Flags go **after** `--` so Godot does not try to interpret them.

| Flag | Effect |
| --- | --- |
| `--smoke-test` | Start, run 180 frames, print `SMOKE OK …` with what was loaded, and quit. Non-zero exit on failure. |
| `--screenshot=<path>` | Save a PNG. Optional `\|<frame>` (default 150) and `\|overlay` or `\|studio` (which window). The smoke test waits for the screenshot before quitting. |
| `--studio=<tab>` | Open the studio on that tab: `buddies`, `dressup`, `capsule`, `craft`, `inventory`, `collection`, `personality`, `visits`, `settings`. |
| `--mode=stand\|row\|corner` | Put the first buddy in that mode. |
| `--demo=<seconds>` | Scripted moment at that time: a pat, a line, a dance, rewards. |
| `--import-png=<path>` | Import an image as a custom piece, put it on the first buddy, open the dress-up page. |
| `--debug-layout` | At frame 150, print the studio's layout and list anything that sticks out of the page. |
| `--click=x,y\|frame\|studio\|left` | Post one click at a frame. The spot can also be `pet` or `welcome`, or `menu:<command>` for an entry of the open context menu; `desktop` targets the overlay. Repeatable. |
| `--edition=demo` | Run with the demo edition's limits and badge, as the "Windows Demo" export does. |
| `--trailer=<locale>` | Play the scripted trailer on a 1920×1080 stage (in a temporary profile; no tray icon, no hook). |
| `--capture=<seconds>\|<path>` | With `--trailer`: save a 1920×1080 still at that moment; the run ends one second after the last one. |
| `--render-looks=<folder>` | Rasterise the outfits in `store/looks.json` to large PNGs and exit. |
| `--export-music=<path>` | Write the synthesised music loop as a WAV and continue. |
| `DESKNEST_UI_SCALE=1.5` | Environment variable: pretend the monitor is scaled, to check the high-DPI layout. |
| `DESKNEST_USER_DIR=<folder>` | Environment variable, not a flag: redirects the whole save folder. **Always set it for automated runs** so they never touch a real save. |

## Code conventions

- Match the code around you. The codebase uses file-scoped namespaces, nullable reference types,
  expression-bodied members where they read well, and XML doc comments (`///`) that explain
  *why*, not what.
- `System.IO` is not imported in the Godot project: its `File`, `Path` and `Directory` clash with
  Godot's. Write `System.IO.Path.Combine(...)`.
- Names of things the player can see come from `I18n`; never build a player-facing string from
  literals.
- Keep `DeskNest.Core` free of Godot types. If a rule needs the engine, it is presentation.

### Changing game rules

Rules live in `core/DeskNest.Core/GameState.cs`, numbers in `Balance.cs`. A rule change is not
done until:

1. it validates its preconditions and throws `GameRuleException` with an i18n key that exists in
   every language when refused;
2. it emits the `GameEvent`s the overlay needs to react;
3. it has a unit test in `tests/DeskNest.Tests` (use `TestWorld.State(...)` for a deterministic
   world, and advance the `FakeClock` — `Tick` alone does not move time);
4. a save format change comes with a migration step in `SaveIO` and a test for it.

### Studio pages

A page is a `TabView` that is rebuilt from state whenever `State.Revision` changes, so `Build()`
must be a pure function of state: no timers, no cached UI. Things that change faster than
rebuilds go in `RefreshLight()`. Use `L()` for one-line labels and `Hint()` for sentences — a
`Hint` wraps, so a long sentence in another language widens the window instead of vanishing past
its edge. Run `--debug-layout` in the widest language (Japanese) after touching a page.

## Translations

Strings live in `i18n/<locale>.json` (flat `key → text`, one entry per line) plus page fragments
in `i18n/pages/*.json` (`key → { "en": …, "zh-CN": … }`). Part names live with the pack in
`names.json`, and additional languages for them in `tools/artgen/names.<locale>.json`.

- `en.json` and `zh-CN.json` are the reference; the unit tests require **every** language file to
  cover exactly the same keys, so add a new key to both and run `dotnet test`.
- Placeholders such as `{name}`, `{claim}`, `{user}`, `{n}` must survive translation untouched.
  `{claim}` and `{user}` are words the *player* can type, so in languages with particles
  (Japanese, Korean) avoid grammar that depends on their ending; put the particle on a fixed
  word or use a comma.
- Keep UI labels short; keep character lines warm and brief. Lines must read well with
  `{prefix}` and `{suffix}` empty.
- To add a language: create `i18n/<code>.json` with every key, add the code to the `Locale` enum
  and `I18n.LocaleCode`/`FromCode`, make sure a font in `assets/ui/system_font.tres` covers its
  script, and add a chip on the Settings page.

## Art contributions

The bundled art is a placeholder on purpose; replacing it with something lovelier is the project's
main goal right now. To keep the project safe to share, **all art must be original or freely
licensed**:

1. **Only submit art you made, or that was made for this project.** Never commit anything
   extracted from another game, ripped from a commercial product, or traced from someone else's
   character — not "for reference", not "temporarily".
2. **Do not imitate existing copyrighted characters.** A style (chibi, flat colours, thick
   outlines) is fine; a specific character from an existing game, anime or brand is not.
3. **AI-generated art is welcome, with three conditions:** the model's terms allow its use
   (including commercially); you note which model made each piece in your pull request; and you
   look at every image before submitting. [ASSET_PACK.md §10](docs/ASSET_PACK.md) explains how to
   produce pieces that drop straight into the format.
4. **By submitting art to the bundled pack you agree to it being released under CC0 1.0**, like
   the rest of `assets/packs/default`. If you want to keep rights, ship it as a separate pack
   with its own licence file instead.
5. Keep to the format: 256×256 sprite space, feet at the origin, colour tokens left as
   `{{tint}}`-style placeholders. Run the preview tool and look at your pieces on the starter
   character before submitting.

## Pull requests

- Keep one change per pull request; describe *why* in the description.
- `dotnet build` and `dotnet test` must pass with no new warnings.
- If you touched a window, include a screenshot made with `--screenshot` (with
  `DESKNEST_USER_DIR` set).
- By contributing you agree that your code is licensed under the repository's MIT licence, and
  your art under the terms above.

## Bug reports

Please include: the DeskNest version, Windows version, what you did, what you expected, and what
happened. `%APPDATA%\DeskNest\save.json` is usually useful for reproduction problems — remove
buddy names you would rather not share first. For crashes while running from source, the Godot
console output is the most helpful thing you can attach.

## Conduct

Be kind and assume good faith. The [Code of Conduct](CODE_OF_CONDUCT.md) applies in every
project space.
