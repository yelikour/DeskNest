#!/usr/bin/env python3
"""Export the Windows build: Godot's exporter first, then the art packs copied beside the executable.

    python tools/build.py                    -> build/windows/   (full edition)
    python tools/build.py --edition demo     -> build/demo/      (demo edition)
    python tools/build.py --edition all      -> both
    python tools/build.py --zip ...          -> also build/DeskNest[-Demo]-<version>-win-x64.zip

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
EDITIONS = {
    # edition: (export preset, output folder, file-name stem)
    "full": ("Windows Desktop", "windows", "DeskNest"),
    "demo": ("Windows Demo", "demo", "DeskNest-Demo"),
}


def version():
    match = re.search(r'config/version="([^"]+)"', (ROOT / "project.godot").read_text(encoding="utf-8"))
    return match.group(1) if match else "0.0.0"


def folder_size(path):
    return sum(f.stat().st_size for f in path.rglob("*") if f.is_file())


def write_zip(target, out):
    """A reproducible zip: fixed timestamps, sorted order, one top-level folder."""
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for file in sorted(out.rglob("*")):
            if not file.is_file():
                continue
            info = zipfile.ZipInfo(out.name + "/" + file.relative_to(out).as_posix(), date_time=(1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = (0o755 if file.suffix.lower() == ".exe" else 0o644) << 16
            with archive.open(info, "w") as dest, open(file, "rb") as src:
                shutil.copyfileobj(src, dest)


def export(godot, edition, make_zip):
    preset, folder, stem = EDITIONS[edition]
    out = ROOT / "build" / folder
    if out.exists():
        shutil.rmtree(out)
    out.mkdir(parents=True)
    # Keep the Godot editor from indexing hundreds of build output files.
    (ROOT / "build" / ".gdignore").touch()

    exe = out / "DeskNest.exe"
    subprocess.run([godot, "--headless", "--path", str(ROOT), "--export-release", preset, str(exe)],
                   cwd=ROOT, check=True)

    packs = ROOT / "assets" / "packs"
    copied = 0
    for pack in sorted(packs.iterdir()) if packs.is_dir() else []:
        if pack.is_dir() and (pack / "pack.json").exists():
            shutil.copytree(pack, out / "packs" / pack.name)
            copied += 1
    if not (out / "packs" / "default" / "pack.json").exists():
        sys.exit(f"[{edition}] the default art pack was not copied next to the executable")
    for needle in ("DeskNest.pck", "DeskNest.exe"):
        if not (out / needle).exists():
            sys.exit(f"[{edition}] {needle} is missing from the export")
    if not any(out.glob("data_DeskNest_windows_x86_64/coreclr.dll")):
        sys.exit(f"[{edition}] the .NET runtime was not bundled; players would have to install .NET")

    print(f"[{edition}] build: {out}  ({folder_size(out) / 1_048_576:.0f} MB, {copied} pack(s))")
    if make_zip:
        target = ROOT / "build" / f"{stem}-{version()}-win-x64.zip"
        write_zip(target, out)
        print(f"[{edition}] zip:   {target}  ({target.stat().st_size / 1_048_576:.0f} MB)")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--edition", choices=[*EDITIONS, "all"], default="full")
    parser.add_argument("--zip", action="store_true", help="also write release zips in build/")
    args = parser.parse_args()

    godot = os.environ.get("DESKNEST_GODOT") or shutil.which("godot")
    if not godot:
        sys.exit("DESKNEST_GODOT is not set and no godot executable is on PATH; source tools/dev-env.sh first")

    for edition in EDITIONS if args.edition == "all" else [args.edition]:
        export(godot, edition, args.zip)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
