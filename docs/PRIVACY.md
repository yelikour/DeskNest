# Privacy

DeskNest has no network code. Nothing is uploaded, telemetry does not exist, and there is no
account. This page lists everything the program does that touches anything outside its own
folder, so it can be checked rather than taken on trust.

## The keyboard hook

The "typing sync" feature — buddies that type along with you — needs to know *that* you are
typing. It uses a low-level Windows keyboard hook (`WH_KEYBOARD_LL`), which technically can see
every key. DeskNest deliberately throws that information away as early as possible:

- The hook callback reduces each key event to a single **`bool`**: whether the key lies on the
  left or the right half of the keyboard. The virtual-key code is read to compute that `bool`
  and is never stored, logged or passed on. See `src/Platform/KeyboardHook.cs`.
- The main thread only ever receives those `bool`s, plus their arrival time. The game state
  counts presses and their rhythm (`GameState.OnKeystroke`); it has no way to learn which key
  was pressed.
- Synthetic input (macro tools, on-screen keyboards) is ignored.
- The hook is removed completely when the feature is switched off (Settings → Typing sync, or
  the tray menu), and it is not installed at all if the feature was off at start-up.
- The hook is released when DeskNest exits.

The feature is on by default because it is the point of "row" mode. If you do not want it, turn
it off; everything else keeps working.

## What is stored on disk

Everything lives in `%APPDATA%\DeskNest\`:

| File | Contents |
| --- | --- |
| `save.json` (plus `.bak`) | Your buddies, their looks and progress, currencies, inventory, settings. No personal data beyond the names you type for your buddies. |
| `custom-parts/*.png` | Images you uploaded as custom pieces. |
| `packs/` | Extra art packs you installed yourself. |
| `logs/` | Engine logs from the last five runs: start-up lines, warnings, errors. They contain your user name (in the save path) and nothing about what you type. |

The background music is synthesised by the program itself when it starts; no audio is
downloaded or read. The `--trailer` recording mode plays in a temporary profile of its own and
never reads or writes your save.

Custom pieces are only created when you upload an image. Exporting a save (Settings → Export
save…) writes a copy wherever you choose; nothing is sent anywhere.

## The Start-with-Windows option

Enabling it writes one value under
`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`; disabling it removes that
value. Nothing else in the registry is touched.

## Visit cards

"Visits" produce a small JSON file containing one buddy's name, look, level and traits and the
message you typed. You share it however you like (chat, e-mail, a USB stick). It contains no
information about you beyond what you typed, and opening a card never executes anything: unknown
pieces are simply dropped.

## Verifying

The whole program is open source and builds from this repository with `python tools/build.py`.
The exported folder contains no updater and no network component; you can confirm with a
firewall that DeskNest never opens a connection.
