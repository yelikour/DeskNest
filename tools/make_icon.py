#!/usr/bin/env python3
"""Build assets/icons/icon.ico from assets/icons/icon.svg.

The SVG is rasterized by Godot (tools/make_icon.gd) at the sizes Windows asks for,
then the PNGs are packed into one .ico. Needs DESKNEST_GODOT in the environment
(tools/dev-env.sh sets it):

    python tools/make_icon.py
"""

import json
import os
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SIZES = [16, 32, 48, 64, 128, 256]


def main():
    godot = os.environ.get("DESKNEST_GODOT")
    if not godot:
        sys.exit("DESKNEST_GODOT is not set; source tools/dev-env.sh first")
    godot = Path(godot)
    out = ROOT / "assets" / "icons" / "icon.ico"
    with tempfile.TemporaryDirectory(prefix="desknest-icon-") as tmp:
        tmp_win = Path(tmp).as_posix()  # forward slashes survive the trip into Godot's resource paths
        run = subprocess.run(
            [str(godot), "--headless", "--path", str(ROOT), "--script", "res://tools/make_icon.gd", "--", tmp_win],
            capture_output=True, text=True, encoding="utf-8", errors="replace")
        lines = [ln for ln in run.stdout.splitlines() if ln.startswith("icon_")]
        print("\n".join(lines) or run.stdout[-400:] + run.stderr[-400:])
        if len(lines) != len(SIZES):
            sys.exit("Godot did not render every icon size")
        images = []
        for size in SIZES:
            data = (Path(tmp) / f"icon_{size}.png").read_bytes()
            if data[:8] != b"\x89PNG\r\n\x1a\n":
                sys.exit(f"icon_{size}.png is not a PNG")
            images.append((size, data))

    # ICO container: header, one directory entry per image, then the PNG payloads.
    header = struct.pack("<HHH", 0, 1, len(images))
    entries = b""
    payload = b""
    offset = len(header) + 16 * len(images)
    for size, data in images:
        side = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", side, side, 0, 0, 1, 32, len(data), offset)
        payload += data
        offset += len(data)
    out.write_bytes(header + entries + payload)
    print(f"wrote {out.relative_to(ROOT).as_posix()} ({out.stat().st_size} bytes, {len(images)} sizes)")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
