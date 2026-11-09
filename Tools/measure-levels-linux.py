#!/usr/bin/env python3
"""Run independent level performance windows on the existing hardware display.

Only the new player's own Sway window is floated/resized; display modes are not
changed. Software rendering is rejected. The private compositor capture script
is intentionally separate because its llvmpipe FPS is not a hardware result.
"""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile
import time


def windows(tree: dict):
    pending = [tree]
    while pending:
        node = pending.pop()
        pending.extend(node.get("nodes", []))
        pending.extend(node.get("floating_nodes", []))
        yield node


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, default=Path("/tmp/rostok-levels-d2-build/RostokLevels"))
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--width", type=int, default=1920)
    parser.add_argument("--height", type=int, default=1080)
    parser.add_argument("--timeout", type=int, default=180)
    parser.add_argument("--no-window-placement", action="store_true")
    args = parser.parse_args()
    player, output = args.player.resolve(), args.output.resolve()
    if not player.is_file():
        parser.error(f"Player does not exist: {player}")
    output.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy()
    env.pop("LIBGL_ALWAYS_SOFTWARE", None)
    env.pop("__GLX_VENDOR_LIBRARY_NAME", None)
    with tempfile.TemporaryDirectory(prefix="rostok-levels-perf-") as temporary:
        env["XDG_CONFIG_HOME"] = str(Path(temporary) / "config")
        env["XDG_CACHE_HOME"] = str(Path(temporary) / "cache")
        command = [str(player), "-force-glcore", "-screen-fullscreen", "0", "-screen-width", str(args.width),
                   "-screen-height", str(args.height), "-rostokLevelsPerf", str(output), "-logFile", str(output / "player.log")]
        with (output / "launch.log").open("w") as log:
            process = subprocess.Popen(command, env=env, stdout=log, stderr=subprocess.STDOUT)
            try:
                if not args.no_window_placement and env.get("SWAYSOCK"):
                    deadline = time.monotonic() + 20
                    mapped = False
                    while process.poll() is None and time.monotonic() < deadline:
                        tree = json.loads(subprocess.check_output(["swaymsg", "-t", "get_tree", "-r"]))
                        matches = [n for n in windows(tree) if n.get("pid") == process.pid]
                        if len(matches) == 1:
                            node = matches[0]
                            subprocess.run(["swaymsg", f"[con_id={node['id']}] floating enable, border none, resize set {args.width} {args.height}"], check=True, stdout=subprocess.DEVNULL)
                            (output / "window.json").write_text(json.dumps({k: node.get(k) for k in ("id", "pid", "rect", "name")}, indent=2))
                            mapped = True
                            break
                        time.sleep(.05)
                    if not mapped:
                        raise RuntimeError("No unique window belonging to the performance player appeared; no existing window was changed")
                code = process.wait(timeout=args.timeout)
                if code:
                    raise RuntimeError(f"Player exited {code}: {output / 'player.log'}")
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait()
    manifest = json.loads((output / "performance-manifest.json").read_text())
    assert manifest["status"] == "passed", manifest.get("error", manifest["status"])
    assert not manifest["developmentBuild"], "Development player used"
    gpu = manifest["graphicsDevice"]
    assert not any(name in gpu.lower() for name in ("llvmpipe", "softpipe", "software")), gpu
    measurements = manifest["performance"]
    assert len(measurements) == 6, len(measurements)
    for sample in measurements:
        assert (sample["width"], sample["height"]) == (args.width, args.height), sample
        assert sample["passedDrawBudget"] and sample["maximumDrawCalls"] <= 300, sample
    print(json.dumps({"graphicsDevice": gpu, "measurements": [{key: sample[key] for key in ("level", "segment", "width", "height", "frames", "maximumDrawCalls", "averageFps", "averageCpuFrameMs")} for sample in measurements]}, indent=2))


if __name__ == "__main__":
    main()
