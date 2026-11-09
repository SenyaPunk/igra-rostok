#!/usr/bin/env python3
"""Capture level QA on a private, software-rendered headless Sway compositor.

This tool does not modify the user's display. Its captures are for visual QA;
run -rostokLevelsPerf separately on a hardware GPU for performance measurements.
Requires sway, Xwayland, a Linux player, Python 3, and Pillow for verification.
"""
from __future__ import annotations

import argparse
import os
from pathlib import Path
import shlex
import signal
import subprocess
import sys
import tempfile


def size(value: str) -> tuple[int, int]:
    try:
        width, height = map(int, value.lower().split("x"))
        if width > 0 and height > 0:
            return width, height
    except ValueError:
        pass
    raise argparse.ArgumentTypeError("Expected WIDTHxHEIGHT, for example 2400x1080")


def capture(player: Path, folder: Path, dimensions: tuple[int, int], timeout: int) -> None:
    width, height = dimensions
    folder.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="rostok-levels-capture-") as temporary:
        private = Path(temporary)
        runtime = private / "runtime"
        runtime.mkdir(mode=0o700)
        result = private / "player-exit-code"
        command = [str(player), "-force-glcore", "-screen-fullscreen", "0",
                   "-screen-width", str(width), "-screen-height", str(height),
                   "-rostokLevelsCapture", str(folder), "-logFile", str(folder / "player.log")]
        runner = private / "run-player.sh"
        runner.write_text("#!/bin/sh\n" + shlex.join(command) + " > "
                          + shlex.quote(str(folder / "launch.log")) + " 2>&1\n"
                          + "rostok_capture_status=$?\n"
                          + 'printf "%s\\n" "$rostok_capture_status" > ' + shlex.quote(str(result)) + "\n"
                          + "swaymsg exit >/dev/null 2>&1\n"
                          + 'exit "$rostok_capture_status"\n')
        config = private / "sway.conf"
        config.write_text(f"""xwayland force
output HEADLESS-1 mode {width}x{height}
output HEADLESS-1 position 0 0
font monospace 10
floating_maximum_size -1 x -1
for_window [class="RostokLevels"] floating enable, border none, move position 0 0, resize set {width} {height}
exec /bin/sh {shlex.quote(str(runner))}
""")
        env = os.environ.copy()
        for key in ("DISPLAY", "WAYLAND_DISPLAY", "SWAYSOCK"):
            env.pop(key, None)
        env.update({"XDG_RUNTIME_DIR": str(runtime), "XDG_CONFIG_HOME": str(private / "config"),
                    "XDG_CACHE_HOME": str(private / "cache"), "WLR_BACKENDS": "headless",
                    "WLR_RENDERER": "pixman", "WLR_LIBINPUT_NO_DEVICES": "1",
                    "LIBGL_ALWAYS_SOFTWARE": "1", "__GLX_VENDOR_LIBRARY_NAME": "mesa"})
        with (folder / "compositor.log").open("w") as log:
            compositor = subprocess.Popen(["sway", "--unsupported-gpu", "--config", str(config)],
                                          env=env, stdout=log, stderr=subprocess.STDOUT, start_new_session=True)
            try:
                compositor.wait(timeout=timeout)
            except subprocess.TimeoutExpired:
                os.killpg(compositor.pid, signal.SIGTERM)
                try:
                    compositor.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    os.killpg(compositor.pid, signal.SIGKILL)
                    compositor.wait()
                raise RuntimeError(f"Capture timed out after {timeout}s: {folder}") from None
        if not result.is_file():
            raise RuntimeError(f"Private compositor exited before the player completed; inspect {folder / 'compositor.log'}")
        code = int(result.read_text().strip())
        if code != 0:
            raise RuntimeError(f"Player exited {code}; inspect {folder / 'player.log'}")
        print(f"Captured {width}x{height}: {folder}", flush=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, default=Path("/tmp/rostok-levels-d2-build/RostokLevels"))
    parser.add_argument("--output-root", type=Path, required=True)
    parser.add_argument("--sizes", type=size, nargs="+", default=[(2400, 1080), (2532, 1170)])
    parser.add_argument("--timeout", type=int, default=360, help="Timeout per capture size, seconds")
    parser.add_argument("--skip-verify", action="store_true", help="Skip final manifest/PNG checks and sheet creation")
    args = parser.parse_args()
    player = args.player.resolve()
    if not player.is_file():
        parser.error(f"Player does not exist: {player}")
    root = args.output_root.resolve()
    folders = []
    for dimensions in args.sizes:
        folder = root / f"{dimensions[0]}x{dimensions[1]}"
        capture(player, folder, dimensions, args.timeout)
        folders.append(folder)
    if not args.skip_verify:
        verifier = Path(__file__).with_name("verify-levels-captures.py")
        subprocess.run([sys.executable, str(verifier), *map(str, folders), "--sheet", str(root / "_sheet.png")], check=True)


if __name__ == "__main__":
    main()
