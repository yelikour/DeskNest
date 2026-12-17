#!/usr/bin/env python3
"""Prepare a SteamPipe upload: lay a finished build out the way Steam's Content Builder expects and
write the two build scripts for it.

    python tools/steam/prepare.py --edition demo --app 1234560 --depot 1234561

Needs the export from tools/build.py. It writes

    build/steam/<edition>/content/          the files players download (a copy of build/demo or build/windows)
    build/steam/<edition>/output/           empty; SteamPipe fills it with chunk caches and logs
    build/steam/<edition>/app_build.vdf     the build script  ("AppBuild")
    build/steam/<edition>/depot_build.vdf   the depot script ("DepotBuild")

and then prints the steamcmd command to run. The App ID and Depot ID come from Steamworks
(App Admin -> App ID; the Depots page). No credential passes through this script: steamcmd asks for
the account, password and Steam Guard code itself. See docs/RELEASE.md for the whole procedure.
"""

import argparse
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
EDITIONS = {"full": ("windows", "DeskNest"), "demo": ("demo", "DeskNest Demo")}


def version():
    text = (ROOT / "project.godot").read_text(encoding="utf-8")
    match = re.search(r'config/version="([^"]+)"', text)
    return match.group(1) if match else "0.0.0"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--edition", choices=EDITIONS, required=True)
    parser.add_argument("--app", type=int, required=True, help="the App ID Steamworks assigned")
    parser.add_argument("--depot", type=int, required=True, help="the Depot ID of the content depot")
    parser.add_argument("--steamcmd", default="", help="path to steamcmd.exe; shown in the printed command")
    args = parser.parse_args()

    source = ROOT / "build" / EDITIONS[args.edition][0]
    if not (source / "DeskNest.exe").exists():
        sys.exit(f"{source} has no DeskNest.exe; run python tools/build.py --edition {args.edition} first")

    work = ROOT / "build" / "steam" / args.edition
    if work.exists():
        shutil.rmtree(work)
    content, output = work / "content", work / "output"
    shutil.copytree(source, content, ignore=shutil.ignore_patterns("*.pdb", "*.log", "*.zip"))
    output.mkdir()

    def vdf(path):
        # Forward slashes: inside a VDF string a backslash is an escape character.
        return path.as_posix()

    def write(path, lines):
        path.write_text("\n".join(lines) + "\n", encoding="utf-8")

    t, tt = "\t", "\t\t"
    desc = f"{EDITIONS[args.edition][1]} {version()}"
    write(work / "app_build.vdf", [
        '"AppBuild"',
        "{",
        f'{t}"AppID"{tt}"{args.app}"',
        f'{t}"Desc"{tt}"{desc}"',
        f'{t}"ContentRoot"{t}"{vdf(content)}"',
        f'{t}"BuildOutput"{t}"{vdf(output)}"',
        "",
        f'{t}"Depots"',
        f"{t}{{",
        f'{tt}"{args.depot}"{t}"depot_build.vdf"',
        f"{t}}}",
        "}",
    ])
    write(work / "depot_build.vdf", [
        '"DepotBuild"',
        "{",
        f'{t}"DepotID"{tt}"{args.depot}"',
        f'{t}"ContentRoot"{t}"{vdf(content)}"',
        "",
        f'{t}"FileMapping"',
        f"{t}{{",
        f'{tt}"LocalPath"{t}"*"',
        f'{tt}"DepotPath"{t}"."',
        f'{tt}"recursive"{t}"1"',
        f"{t}}}",
        "",
        f'{t}"FileExclusion"{t}"*.pdb"',
        f'{t}"FileExclusion"{t}"*.log"',
        "}",
    ])

    size = sum(f.stat().st_size for f in content.rglob("*") if f.is_file())
    print(f"{work}  (content {size / 1_048_576:.0f} MB)")
    print("\nUpload with Steam's Content Builder (docs/RELEASE.md, step 6):\n")
    script = (work / "app_build.vdf").as_posix()
    print(f'  {args.steamcmd or "steamcmd"} +login <build-account> +run_app_build "{script}" +quit')
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main())
