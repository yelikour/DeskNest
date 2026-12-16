#!/usr/bin/env python3
"""Export the Windows build: Godot's exporter first, then the art packs copied beside the executable.

    python tools/build.py              -> build/windows/
    python tools/build.py --zip        -> also build/DeskNest-<version>-win-x64.zip
    python tools/build.py --debug      -> debug symbols, no optimisations

Godot's exporter cannot see into assets/packs (it is .gdignore'd so the editor never imports the
SVGs), so the packs are shipped as plain files next to DeskNest.exe. That is also what makes
replacing the art a matter of editing files. Needs DESKNEST_GODOT (tools/dev-env.sh sets it) and
the .NET SDK on PATH, because the export runs `dotnet publish` for the C# project.
"""

import argparse
import os
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "build" / "windows"


def version():
    match = re.search(r'config/version="([^"]+)"', (ROOT / "project.godot").read_text(encoding="utf-8"))
    return match.group(1) if match else "0.0.0"


def folder_size(path):
    return sum(f.stat().st_size for f in path.rglob("*") if f.is_file())


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--zip", action="store_true", help="also write a release zip in build/")
    parser.add_argument("--debug", action="store_true", help="export a debug build")
    args = parser.parse_args()

    godot = os.environ.get("DESKNEST_GODOT") or shutil.which("godot")
    if not godot:
        sys.exit("DESKNEST_GODOT is not set and no godot executable is on PATH; source tools/dev-env.sh first")

    if OUT.exists():
        shutil.rmtree(OUT)
    OUT.mkdir(parents=True)
    # Keep the Godot editor from indexing hundreds of build output files.
    (ROOT / "build" / ".gdignore").touch()

    exe = OUT / "DeskNest.exe"
    mode = "--export-debug" if args.debug else "--export-release"
    subprocess.run([godot, "--headless", "--path", str(ROOT), mode, "Windows Desktop", str(exe)],
                   cwd=ROOT, check=True)

    packs = ROOT / "assets" / "packs"
    copied = 0
    for pack in sorted(packs.iterdir()) if packs.is_dir() else []:
        if pack.is_dir() and (pack / "pack.json").exists():
            shutil.copytree(pack, OUT / "packs" / pack.name)
            copied += 1
    if not (OUT / "packs" / "default" / "pack.json").exists():
        sys.exit("the default art pack was not copied next to the executable")

    print(f"\nbuild: {OUT}  ({folder_size(OUT) / 1_048_576:.0f} MB, {copied} pack(s))")
    if args.zip:
        target = ROOT / "build" / f"DeskNest-{version()}-win-x64.zip"
        with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
            for file in sorted(OUT.rglob("*")):
                if file.is_file():
                    info = zipfile.ZipInfo("DeskNest/" + file.relative_to(OUT).as_posix(), date_time=(1980, 1, 1, 0, 0, 0))
                    info.compress_type = zipfile.ZIP_DEFLATED
                    info.external_attr = 0o644 << 16
                    with archive.open(info, "w") as dest, open(file, "rb") as src:
                        shutil.copyfileobj(src, dest)
        print(f"zip:   {target}  ({target.stat().st_size / 1_048_576:.0f} MB)")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
