#!/usr/bin/env python3
"""Release pre-flight: is everything a Steam, itch.io or GitHub release needs actually there?

    python tools/release_check.py              # files, sizes and versions; nothing is built or started
    python tools/release_check.py --tests      # also run the unit tests and compare the README's badge
    python tools/release_check.py --smoke      # also start the exported demo once (--smoke-test, a few seconds)

Every line is PASS, FAIL, WARN or SKIP, with the reason for anything that is not a pass. A WARN
never fails the run; a FAIL does (exit code 1). Pillow and ffprobe are optional: the checks that
need one of them are skipped without it. --tests and --smoke need the environment that
tools/dev-env.sh sets up. The checks are about the release a store or a player receives; whether
the game itself behaves is what the test suite, the smoke run and a look at the trailer are for.
"""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from fractions import Fraction
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
KIT = ROOT / "store" / "kit"
LANGS = ["en", "zh-CN"]

# Steam's own pixel sizes for store, library and community graphics; itch.io's for its cover.
ART = {
    "header-capsule.png": (920, 430),
    "small-capsule.png": (462, 174),
    "main-capsule.png": (1232, 706),
    "vertical-capsule.png": (748, 896),
    "library-capsule.png": (600, 900),
    "page-background.png": (1438, 810),
    "client-icon.png": (512, 512),
    "itch-cover.png": (630, 500),
}
COMMON_ART = {
    "library-header.png": (920, 430),
    "library-hero.png": (3840, 1240),
    "logo.png": (1280, 720),
    "logo-white.png": (1280, 720),
}
# edition: (folder inside build/, file-name stem of the zip), as in tools/build.py
BUILDS = {"full": ("windows", "DeskNest"), "demo": ("demo", "DeskNest-Demo")}
# What an export is made of; a build older than the newest of these is stale.
INPUTS = ["src", "core", "assets", "i18n", "scenes", "data", "project.godot", "export_presets.cfg"]
# Build intermediates and caches inside those folders are made by the build, not part of it.
NOT_SOURCES = {"bin", "obj", ".godot", ".vs", "TestResults", "__pycache__"}


def version():
    text = (ROOT / "project.godot").read_text(encoding="utf-8")
    match = re.search(r'config/version="([^"]+)"', text)
    return match.group(1) if match else None


def newest(paths):
    stamps = []
    for p in paths:
        if p.is_file():
            stamps.append(p.stat().st_mtime)
        elif p.is_dir():
            for folder, subfolders, files in os.walk(p):
                subfolders[:] = [s for s in subfolders if s not in NOT_SOURCES]
                stamps += [os.stat(os.path.join(folder, f)).st_mtime for f in files if not f.endswith((".import", ".uid"))]
    return max(stamps, default=0.0)


def git(*args):
    return subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True).stdout.strip()


class Report:
    def __init__(self):
        self.states = []

    def __call__(self, state, what, detail=""):
        self.states.append(state)
        print(f"[{state}] {what}" + (f"  -- {detail}" if detail else ""))


def check_version(v, r):
    if v is None:
        r("FAIL", "version", 'no config/version in project.godot')
        return
    changelog = re.search(r"^## (\S+)", (ROOT / "CHANGELOG.md").read_text(encoding="utf-8"), re.M)
    if changelog and changelog.group(1) != v:
        r("FAIL", "version", f"project.godot says {v}, the top of CHANGELOG.md says {changelog.group(1)}")
    else:
        r("PASS", "version", f"{v} in project.godot and at the top of CHANGELOG.md")


def check_builds(v, r):
    sources = newest([ROOT / p for p in INPUTS if (ROOT / p).exists()] + list(ROOT.glob("*.csproj")))
    for edition, (folder, stem) in BUILDS.items():
        build = ROOT / "build" / folder
        exe = build / "DeskNest.exe"
        if not exe.exists():
            r("FAIL", f"build ({edition})", f"build/{folder}/DeskNest.exe is missing; run python tools/build.py --edition all --zip")
            continue
        missing = [n for n in ("DeskNest.pck", "packs") if not (build / n).exists()]
        if missing:
            r("FAIL", f"build ({edition})", f"build/{folder} lacks {', '.join(missing)}; export again")
            continue
        if exe.stat().st_mtime < sources:
            r("FAIL", f"build ({edition})", f"build/{folder} is older than its sources; run python tools/build.py --edition all --zip")
            continue
        pack = ROOT / "build" / f"{stem}-{v}-win-x64.zip"
        if not pack.exists() or pack.stat().st_mtime < exe.stat().st_mtime:
            r("FAIL", f"build ({edition})", f"{pack.name} is missing or older than the build; add --zip to the build")
            continue
        r("PASS", f"build ({edition})", f"build/{folder} and {pack.name} ({pack.stat().st_size / 1_048_576:.0f} MB), newer than every source file")


def check_trailers(r):
    ffprobe = shutil.which("ffprobe")
    for lang in LANGS:
        mp4 = ROOT / "build" / "trailer" / lang / f"DeskNest-trailer-{lang}.mp4"
        if not mp4.exists():
            r("FAIL", f"trailer ({lang})", f"{mp4.relative_to(ROOT).as_posix()} is missing; run python tools/trailer.py")
            continue
        if not ffprobe:
            r("SKIP", f"trailer ({lang})", "ffprobe is not on PATH, so its streams were not checked")
            continue
        probe = subprocess.run(
            [ffprobe, "-v", "error", "-show_entries", "stream=codec_type,codec_name,width,height,r_frame_rate",
             "-show_entries", "format=duration", "-of", "json", str(mp4)],
            capture_output=True, text=True, check=True)
        info = json.loads(probe.stdout)
        video = next((s for s in info["streams"] if s["codec_type"] == "video"), None)
        audio = next((s for s in info["streams"] if s["codec_type"] == "audio"), None)
        seconds = float(info["format"]["duration"])
        problems = []
        if video is None:
            problems.append("no video stream")
        else:
            if video["codec_name"] != "h264":
                problems.append(f"video is {video['codec_name']}, Steam wants H.264")
            if (video["width"], video["height"]) != (1920, 1080):
                problems.append(f"{video['width']}x{video['height']}, expected 1920x1080")
            fps = float(Fraction(video["r_frame_rate"]))
            if fps not in (30.0, 60.0):
                problems.append(f"{fps:g} fps, expected 30 or 60")
        if audio is None:
            problems.append("no audio stream")
        elif audio["codec_name"] != "aac":
            problems.append(f"audio is {audio['codec_name']}, expected AAC")
        if not 5 <= seconds <= 600:
            problems.append(f"{seconds:.1f} s long")
        if problems:
            r("FAIL", f"trailer ({lang})", "; ".join(problems))
        else:
            r("PASS", f"trailer ({lang})", f"H.264 1920x1080 at {float(Fraction(video['r_frame_rate'])):.0f} fps, AAC, "
                                           f"{seconds:.1f} s, {mp4.stat().st_size / 1_048_576:.0f} MB")


def check_screenshots(r, image):
    root = KIT / "screenshots"
    folders = sorted(p for p in root.iterdir() if p.is_dir()) if root.is_dir() else []
    if not folders:
        r("FAIL", "screenshots", "store/kit/screenshots/<language>/ is empty; run python tools/trailer.py")
    for folder in folders:
        shots = sorted(folder.glob("*.png"))
        if not 5 <= len(shots) <= 10:
            r("FAIL", f"screenshots ({folder.name})", f"{len(shots)} images; Steam takes between 5 and 10")
            continue
        if image is None:
            r("SKIP", f"screenshots ({folder.name})", f"{len(shots)} images; Pillow is not installed, so their size was not checked")
            continue
        wrong = [p.name for p in shots if image.open(p).size != (1920, 1080)]
        if wrong:
            r("FAIL", f"screenshots ({folder.name})", f"not 1920x1080: {', '.join(wrong)}")
        else:
            r("PASS", f"screenshots ({folder.name})", f"{len(shots)} images, 1920x1080")


def sized(r, image, path, expected, label):
    """One store asset: present, and (with Pillow) the size Steam or itch.io asks for."""
    if not path.exists():
        r("FAIL", label, f"missing; run python tools/store_art.py")
        return
    if image is None:
        return
    size = image.open(path).size
    if size != expected:
        r("FAIL", label, f"{size[0]}x{size[1]}, expected {expected[0]}x{expected[1]}")


def check_art(r, image):
    for edition in ("demo", "full"):
        folder = KIT / edition
        for name, expected in ART.items():
            sized(r, image, folder / name, expected, f"store art ({edition}/{name})")
        ico = folder / "client-icon.ico"
        if not ico.exists():
            r("FAIL", f"store art ({edition}/client-icon.ico)", "missing; run python tools/store_art.py")
        elif image is not None:
            size = image.open(ico).size
            if size[0] != size[1] or size[0] < 256:
                r("FAIL", f"store art ({edition}/client-icon.ico)", f"largest layer {size[0]}x{size[1]}, expected square, 256 or more")
        community = folder / "community-icon.jpg"
        if not community.exists():
            r("FAIL", f"store art ({edition}/community-icon.jpg)", "missing; run python tools/store_art.py")
        elif image is not None and (image.open(community).size != (184, 184) or image.open(community).format != "JPEG"):
            r("FAIL", f"store art ({edition}/community-icon.jpg)", "Steam wants a 184x184 JPEG")
        files = sorted(p for p in folder.glob("*.*") if p.is_file())
        r("PASS" if files else "FAIL", f"store art ({edition})", f"{len(files)} files in store/kit/{edition}" + ("" if files else ", which is missing"))
    for name, expected in COMMON_ART.items():
        sized(r, image, KIT / "common" / name, expected, f"store art (common/{name})")
    logo = KIT / "common" / "logo.png"
    if logo.exists() and image is not None:
        alpha = image.open(logo).getchannel("A").getextrema()[0]
        if alpha >= 255:
            r("FAIL", "store art (common/logo.png)", "not transparent; the library logo must have a transparent background")
    files = sorted(p for p in (KIT / "common").glob("*.*") if p.is_file())
    r("PASS" if files else "FAIL", "store art (common)", f"{len(files)} files in store/kit/common")


def check_copy(r):
    wanted = {"steam-demo.md": ("**About this game**", "**关于这款游戏**"),
              "steam-full.md": ("**About this game**", "**关于这款游戏**")}
    for name in ("steam-demo.md", "steam-full.md", "itch-demo.md"):
        path = ROOT / "store" / "copy" / name
        if not path.exists():
            r("FAIL", f"store copy ({name})", "missing")
            continue
        text = path.read_text(encoding="utf-8")
        missing = [heading for heading in wanted.get(name, ()) if heading not in text]
        if missing:
            r("FAIL", f"store copy ({name})", f"no {', '.join(missing)} section; Steam wants the English and the Chinese page to say the same things")
        else:
            r("PASS", f"store copy ({name})", "English and Chinese" if name in wanted else "present")


def check_repo(v, r):
    if (ROOT / "override.cfg").exists():
        r("FAIL", "override.cfg", "left behind by a recording; it changes how the game opens and must not ship")
    else:
        r("PASS", "override.cfg", "none left behind")
    for folder in ("docs", "store", "assets/packs"):
        ignored = (ROOT / folder / ".gdignore").exists()
        r("PASS" if ignored else "FAIL", f"Godot ignores {folder}",
          "" if ignored else "no .gdignore: the editor imports it and the exporter packs it")
    licences = [p for p in ("LICENSE", "assets/packs/default/LICENSE") if not (ROOT / p).exists()]
    r("FAIL" if licences else "PASS", "licences", f"missing: {', '.join(licences)}" if licences else "MIT for the code, CC0 for the bundled art")
    if (ROOT / ".git").exists():
        pending = [line for line in git("status", "--porcelain").splitlines() if line.strip()]
        if pending:
            r("WARN", "git", f"{len(pending)} uncommitted paths; a release should be cut from a commit")
        else:
            r("PASS", "git", "nothing uncommitted")
        if v and not git("tag", "--list", f"v{v}"):
            r("WARN", "git", f"no tag v{v} yet; GitHub Releases are usually cut from a tag")
    else:
        r("SKIP", "git", "not a repository")


def run_tests(r):
    dotnet = shutil.which("dotnet")
    if not dotnet:
        r("WARN", "unit tests", "dotnet is not on PATH; source tools/dev-env.sh first")
        return
    with tempfile.TemporaryDirectory() as tmp:
        subprocess.run([dotnet, "test", "tests/DeskNest.Tests", "-nologo", "-v", "q",
                        "--logger", "trx;LogFileName=check.trx", "--results-directory", tmp],
                       cwd=ROOT, capture_output=True, text=True)
        trx = next(Path(tmp).rglob("*.trx"), None)
        if trx is None:
            r("FAIL", "unit tests", "dotnet test produced no result file")
            return
        counters = dict(re.findall(r'(\w+)="(\d+)"', re.search(r"<Counters ([^>]*)/>", trx.read_text(encoding="utf-8")).group(1)))
        total, passed = int(counters["total"]), int(counters["passed"])
        r("PASS" if passed == total else "FAIL", "unit tests", f"{passed} of {total} passed")
        badge = re.search(r"tests-xUnit%20(\d+)%20passing", (ROOT / "README.md").read_text(encoding="utf-8"))
        if badge and int(badge.group(1)) != total:
            r("FAIL", "README test badge", f"says {badge.group(1)}, the suite has {total}")


def run_smoke(r):
    exe = ROOT / "build" / "demo" / "DeskNest.exe"
    if not exe.exists():
        r("SKIP", "exported demo starts", "there is no build/demo to start")
        return
    with tempfile.TemporaryDirectory() as profile, tempfile.TemporaryDirectory() as logs:
        log = Path(logs) / "smoke.log"
        env = dict(os.environ, DESKNEST_USER_DIR=Path(profile).as_posix())
        try:
            subprocess.run([str(exe), "--log-file", str(log), "--", "--smoke-test"], env=env, cwd=exe.parent,
                           capture_output=True, text=True, timeout=180)
        except subprocess.TimeoutExpired:
            r("FAIL", "exported demo starts", "it did not quit within three minutes")
            return
        text = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        if "SMOKE OK" in text and "edition=demo" in text and "pass=True" in text:
            r("PASS", "exported demo starts", "SMOKE OK, edition=demo")
        else:
            r("FAIL", "exported demo starts", "no clean SMOKE OK line in its log")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--tests", action="store_true", help="run the unit tests and check the README's badge")
    parser.add_argument("--smoke", action="store_true", help="start the exported demo once with --smoke-test")
    args = parser.parse_args()

    try:
        from PIL import Image
    except ImportError:
        Image = None

    r = Report()
    v = version()
    print(f"DeskNest {v or '?'}: release check\n")
    if Image is None:
        r("SKIP", "image sizes", "Pillow is not installed (pip install pillow); screenshots and store art were only checked for being there")
    check_version(v, r)
    check_builds(v, r)
    check_trailers(r)
    check_screenshots(r, Image)
    check_art(r, Image)
    check_copy(r)
    check_repo(v, r)
    if args.tests:
        run_tests(r)
    if args.smoke:
        run_smoke(r)

    failed, warned, skipped = (r.states.count(s) for s in ("FAIL", "WARN", "SKIP"))
    print(f"\n{r.states.count('PASS')} passed, {warned} warnings, {failed} failed, {skipped} skipped")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main())
