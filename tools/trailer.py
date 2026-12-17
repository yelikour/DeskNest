#!/usr/bin/env python3
"""Record the store trailer and the gameplay screenshots with the game's own trailer mode.

    python tools/trailer.py                        -> build/trailer/<lang>/DeskNest-trailer-<lang>.mp4, both languages
    python tools/trailer.py --lang zh-CN           -> one language
    python tools/trailer.py --stills-only          -> just the stills (store screenshots)
    python tools/trailer.py --force                -> render the frames again

Recording also needs Pillow (to check the frame size).

Godot renders the picture frame by frame as a PNG sequence at a fixed 30 fps (1920x1080: the movie
maker records at the project's viewport size, so the recorder raises it through a temporary
override.cfg for the length of a recording), with the mixed soundtrack in a WAV beside it, so
every run is identical; ffmpeg
marries the two into an H.264/AAC MP4. Still images for the store page are taken with --capture at
chosen moments of the same script, without the captions (they belong to the film). Needs
DESKNEST_GODOT (tools/dev-env.sh) and ffmpeg on PATH. The window is 1920x1080 and stays on top
while recording, so pick a quiet moment.
"""

import argparse
import contextlib
import os
import shutil
import subprocess
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "build" / "trailer"
KIT = ROOT / "store" / "kit"
FPS = 30
LENGTH = 56  # TrailerDirector.Length, in seconds

# Seconds into the run, and the name of the still taken there.
STILLS = [
    (5.2, "desktop-pat"),
    (13.0, "typing-row"),
    (20.2, "corner-peek"),
    (27.6, "capsule-machine"),
    (33.6, "dress-up"),
    (44.9, "growth"),
    (49.8, "taskbar-wave"),
]
LANGS = ["en", "zh-CN"]


def need(name, env=None):
    path = env or shutil.which(name)
    if not path:
        sys.exit(f"{env or name} is not set and {name} is not on PATH; source tools/dev-env.sh first")
    return path


def run(cmd, log=None):
    """Run a command, streaming its output into `log` (a file) when given, or to this console."""
    if log is not None:
        log.write("$ " + " ".join(str(c) for c in cmd) + "\n")
        log.flush()
    result = subprocess.run([str(c) for c in cmd], stdout=log, stderr=subprocess.STDOUT if log else None)
    if result.returncode != 0:
        sys.exit(f"exit {result.returncode} from {Path(str(cmd[0])).name}; see the log")


def trailer_args(edition, lang, extra=()):
    return ["--", f"--trailer={lang}", f"--edition={edition}", *extra]


@contextlib.contextmanager
def full_hd_recording():
    """
    Raise the project's viewport to 1920x1080 for one recording, through Godot's override.cfg.

    The movie maker captures at the project's viewport size. The project itself opens at 1280x720 on
    purpose: Godot treats a window that covers a whole screen as fullscreen and then refuses to resize
    it, which would pin the overlay over the taskbar on every 1080p desktop. The override file lives
    only inside this block and is git-ignored.
    """
    override = ROOT / "override.cfg"
    if override.exists():
        raise SystemExit(f"{override} already exists; remove it (it changes how the game opens)")
    override.write_text("[display]\nwindow/size/viewport_width=1920\nwindow/size/viewport_height=1080\n", encoding="utf-8")
    try:
        yield
    finally:
        override.unlink()


def record(godot, edition, lang, target, log):
    """One movie-maker pass: `target` is the PNG sequence stem; Godot puts the soundtrack in <stem>.wav."""
    cmd = [godot, "--path", ROOT, "--write-movie", target, "--fixed-fps", str(FPS),
           "--quit-after", str(LENGTH * FPS + 30), *trailer_args(edition, lang)]
    with full_hd_recording():
        run(cmd, log)
    first = sorted(target.parent.glob("f*.png"))[0]
    if Image.open(first).size != (1920, 1080):
        raise SystemExit(f"frames came out {Image.open(first).size}, expected (1920, 1080)")


def encode(ffmpeg, folder, mp4):
    run([ffmpeg, "-y", "-loglevel", "error", "-framerate", str(FPS), "-i", folder / "f%08d.png", "-i", folder / "f.wav",
         "-c:v", "libx264", "-preset", "slow", "-crf", "17", "-pix_fmt", "yuv420p", "-profile:v", "high",
         "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", "-shortest", mp4])


def frame_count(folder):
    return len(list(folder.glob("f*.png"))) if folder.exists() else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--lang", choices=[*LANGS, "all"], default="all")
    parser.add_argument("--edition", choices=["demo", "full"], default="demo", help="which build's studio to show")
    parser.add_argument("--stills-only", action="store_true")
    parser.add_argument("--no-stills", action="store_true")
    parser.add_argument("--force", action="store_true", help="render again even if the frames are already there")
    args = parser.parse_args()
    godot = need("godot", os.environ.get("DESKNEST_GODOT"))
    ffmpeg = need("ffmpeg")
    langs = LANGS if args.lang == "all" else [args.lang]
    OUT.mkdir(parents=True, exist_ok=True)

    if not args.stills_only:
        for lang in langs:
            folder = OUT / lang
            count = frame_count(folder)
            fresh = count >= LENGTH * FPS - 2 and (folder / "f.wav").exists()
            if args.force or not fresh:
                if folder.exists():
                    shutil.rmtree(folder)
                folder.mkdir(parents=True)
                print(f"[{lang}] rendering {LENGTH * FPS} frames", flush=True)
                with open(folder / "record.log", "w", encoding="utf-8") as log:
                    record(godot, args.edition, lang, folder / "f.png", log)
                count = frame_count(folder)
            else:
                print(f"[{lang}] {count} frames already rendered", flush=True)
            if count < LENGTH * FPS - 2:
                sys.exit(f"[{lang}] only {count} frames were written")
            mp4 = folder / f"DeskNest-trailer-{lang}.mp4"
            encode(ffmpeg, folder, mp4)
            print(f"[{lang}] {mp4}  ({mp4.stat().st_size / 1_048_576:.0f} MB, {count} frames)")

    if not args.no_stills:
        for lang in langs:
            target = KIT / "screenshots" / lang
            target.mkdir(parents=True, exist_ok=True)
            extra = [f"--capture={t}|{(target / f'{i + 1:02d}-{name}.png').as_posix()}" for i, (t, name) in enumerate(STILLS)]
            print(f"[{lang}] stills -> {target}", flush=True)
            with open(OUT / f"stills-{lang}.log", "w", encoding="utf-8") as log:
                run([godot, "--path", ROOT, *trailer_args(args.edition, lang, extra)], log)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
