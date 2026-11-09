#!/usr/bin/env python3
"""Measure a development PerfHarness scenario without clearing settings or progress.

Example:
  python3 scripts/measure_android_perf.py --quality economy --scene menu \
      --output /tmp/rostok-perf/menu-economy

The default harness mode requires an installed development APK containing
PerfHarness; it restarts this game and selects diagnostic intent overrides.
--launch-mode current measures an already running original/release APK without
restarting or sending intents. In that mode --scene and --quality are operator
labels, not runtime verification: enter the scene first and check the screenshot.
SurfaceFlinger actualPresentTime measures displayed frame cadence, not GPU time.
"""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import json
import math
from pathlib import Path
import re
import shlex
import statistics
import subprocess
import sys
import time
from typing import Iterable

DEFAULT_ADB = str(Path.home() / "Unity/Hub/Editor/6000.3.28f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
DEFAULT_SERIAL = "FAIVZTH6RWWW89W4"
PACKAGE = "com.goida.rostok"
ACTIVITY = PACKAGE + "/com.unity3d.player.UnityPlayerGameActivity"
PENDING = 9223372036854775807


def parse_latency(raw: str) -> tuple[int | None, list[int]]:
    """Return display period and valid unique second-column actualPresentTime ns."""
    refresh = None
    stamps = set()
    for line in raw.splitlines():
        fields = line.split()
        try:
            if len(fields) == 1 and refresh is None:
                value = int(fields[0])
                if 0 < value < PENDING:
                    refresh = value
            elif len(fields) == 3:
                _, actual, _ = map(int, fields)
                if 0 < actual < PENDING:
                    stamps.add(actual)
        except ValueError:
            continue
    return refresh, sorted(stamps)


def percentile_linear(values: list[float], percentile: float) -> float:
    if not values:
        raise ValueError("Cannot calculate a percentile without frame intervals")
    ordered = sorted(values)
    position = (len(ordered) - 1) * percentile / 100
    lower = math.floor(position)
    upper = math.ceil(position)
    return ordered[lower] + (ordered[upper] - ordered[lower]) * (position - lower)


def frame_statistics(stamps_ns: Iterable[int]) -> dict:
    stamps = sorted({t for t in stamps_ns if 0 < t < PENDING})
    if len(stamps) < 2:
        raise ValueError("No measurable frame intervals: fewer than two valid presentation timestamps")
    intervals = [(b - a) / 1e6 for a, b in zip(stamps, stamps[1:])]
    coverage = (stamps[-1] - stamps[0]) / 1e9
    result = {
        "timestamp_count": len(stamps),
        "interval_count": len(intervals),
        "first_actual_present_ns": stamps[0],
        "last_actual_present_ns": stamps[-1],
        "coverage_seconds": coverage,
        "fps": (len(stamps) - 1) / coverage,
        "mean_frame_ms": statistics.fmean(intervals),
        "p50_frame_ms": percentile_linear(intervals, 50),
        "p95_frame_ms": percentile_linear(intervals, 95),
        "p99_frame_ms": percentile_linear(intervals, 99),
        "max_frame_ms": max(intervals),
        "percentile_method": "linear interpolation at (N-1)*p/100",
    }
    for threshold in (33, 36):
        count = sum(dt > threshold for dt in intervals)
        result[f"frames_over_{threshold}ms"] = count
        result[f"percent_over_{threshold}ms"] = count * 100 / len(intervals)
    return result


def find_surface_layer(raw: str, package: str = PACKAGE) -> tuple[str, list[str]]:
    candidates = []
    for line in raw.splitlines():
        name = line.strip()
        # Android 17/Samsung wraps the actual layer name in a debug description.
        # Keep its window-hash prefix, but not the wrapper or hierarchy fields.
        if name.startswith("RequestedLayerState{") and name.endswith("}"):
            name = name[len("RequestedLayerState{"):-1]
            name = re.split(r"\s+(?:parentId|relativeParentId|z)=", name, maxsplit=1)[0]
        if re.search(r"SurfaceView\[" + re.escape(package) + r"(?:/|\])", name) and not name.startswith("Background for "):
            candidates.append(name)
    if not candidates:
        raise ValueError(f"No SurfaceView layer for {package}")
    preferred = [s for s in candidates if "BLAST" in s] or candidates
    def number(layer: str) -> int:
        match = re.search(r"#(\d+)(?:\D*)$", layer)
        return int(match.group(1)) if match else -1
    # A fresh force-stop/start creates the most recent layer; retain all candidates
    # in the output so this choice can be checked against the raw --list result.
    return max(preferred, key=number), candidates


def dump_json(path: Path, value: object) -> None:
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


class Adb:
    def __init__(self, executable: str, serial: str, output: Path, package: str = PACKAGE):
        self.prefix = [executable, "-s", serial]
        self.output = output
        self.package = package

    def run(self, *args: str, timeout: float = 30, binary: bool = False):
        # adb shell joins its remaining argv for the remote shell. Quote each
        # token there too: SurfaceView layer names contain spaces and parentheses.
        remote = ["shell", shlex.join(args[1:])] if args and args[0] == "shell" else list(args)
        command = self.prefix + remote
        readonly = (args[0] in ("get-state", "exec-out", "logcat") or
                    (args[0] == "shell" and args[1] in ("dumpsys", "getprop", "wm", "pidof")))
        for attempt in range(3):
            started = time.monotonic()
            process = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                     timeout=timeout, check=False)
            record = {"utc": datetime.now(timezone.utc).isoformat(), "command": command,
                      "duration_seconds": time.monotonic() - started, "returncode": process.returncode,
                      "attempt": attempt + 1}
            with (self.output / "commands.jsonl").open("a", encoding="utf-8") as log:
                log.write(json.dumps(record) + "\n")
            if not process.returncode:
                return process.stdout if binary else process.stdout.decode("utf-8", errors="replace")
            message = process.stderr.decode("utf-8", errors="replace") + process.stdout.decode("utf-8", errors="replace")
            transient = re.search(r"protocol fault|connection reset|device .*not found|device offline|cannot connect to daemon", message, re.I)
            if readonly and transient and attempt < 2:
                time.sleep(0.25 * (attempt + 1))
                continue
            raise RuntimeError(f"ADB exited {process.returncode}: {command!r}\n{message}")

    def snapshot(self, suffix: str) -> dict:
        battery = self.run("shell", "dumpsys", "battery")
        memory = self.run("shell", "dumpsys", "meminfo", self.package)
        (self.output / f"battery_{suffix}.txt").write_text(battery, encoding="utf-8")
        (self.output / f"meminfo_{suffix}.txt").write_text(memory, encoding="utf-8")
        result = {}
        temperature = re.search(r"^\s*temperature:\s*(-?\d+)", battery, re.MULTILINE)
        if temperature:
            result["battery_temperature_celsius"] = int(temperature.group(1)) / 10
        level = re.search(r"^\s*level:\s*(\d+)", battery, re.MULTILINE)
        if level:
            result["battery_level_percent"] = int(level.group(1))
        pss = re.search(r"^\s*TOTAL PSS:\s*(\d+)", memory, re.MULTILINE)
        if not pss:
            pss = re.search(r"^\s*TOTAL\s+(\d+)", memory, re.MULTILINE)
        if pss:
            result["total_pss_kib"] = int(pss.group(1))
        return result


def process_log_lines(log: str, pid: int) -> list[str]:
    """Select threadtime lines from this process, excluding stale/other processes."""
    pattern = re.compile(r"^\d\d-\d\d\s+[\d:.]+\s+" + re.escape(str(pid)) + r"\s+")
    return [line for line in log.splitlines() if pattern.match(line)]


def runtime_errors(log: str, pid: int) -> list[str]:
    # Warnings and the words "error" in ordinary informational messages are not failures.
    pattern = re.compile(r"^\d\d-\d\d\s+[\d:.]+\s+\d+\s+\d+\s+[EF]\s+(?:Unity|AndroidRuntime)\s*:")
    return [line for line in process_log_lines(log, pid) if pattern.match(line)]


def recover_logcat(streamed: str, snapshot: str, pid: int) -> str:
    """Append a retained logcat tail only when this PID has an exact overlap.

    The overlap proves the ring has not overwritten the disconnected interval.
    It must contain a complete process line, never just a header or another PID.
    """
    captured = process_log_lines(streamed, pid)
    retained = process_log_lines(snapshot, pid)
    positions = {line: i for i, line in enumerate(retained)}
    for line in reversed(captured):
        if line in positions:
            return "\n".join(captured + retained[positions[line] + 1:]) + "\n"
    raise RuntimeError("Disconnected logcat cannot be recovered: PID buffers do not overlap")


def require_foreground(raw: str, package: str = PACKAGE) -> list[str]:
    resumed = [line.strip() for line in raw.splitlines()
               if re.search(r"(?:topResumedActivity|mResumedActivity)\s*[:=]", line)]
    if not any(package + "/" in line for line in resumed):
        raise RuntimeError("Game activity is not resumed in the foreground; see activity evidence")
    return resumed


def package_metadata(raw: str) -> dict:
    metadata = {}
    for key in ("versionName", "versionCode", "firstInstallTime", "lastUpdateTime"):
        match = re.search(r"^\s*" + key + r"=([^\n]+)", raw, re.MULTILINE)
        if match:
            metadata[key] = match.group(1).strip()
    return metadata


def extract_telemetry(output: Path, pid: int) -> None:
    log = (output / "logcat.log").read_text(encoding="utf-8", errors="replace")
    lines = [line for line in process_log_lines(log, pid)
             if "[RostokPerf]" in line or "[RostokPerfHarness]" in line]
    (output / "rostok_perf.log").write_text("\n".join(lines) + "\n", encoding="utf-8")
    records = []
    for line in lines:
        if "[RostokPerf]" in line:
            payload = line.split("[RostokPerf]", 1)[1].strip()
            try:
                records.append(json.loads(payload))
            except json.JSONDecodeError:
                # Retain metadata/non-JSON log messages without inventing counters.
                records.append({"raw": payload})
    dump_json(output / "telemetry.json", records)


def measure(args: argparse.Namespace) -> int:
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    if any(output.iterdir()):
        raise ValueError(f"Output directory must be empty to avoid mixing runs: {output}")
    adb = Adb(args.adb, args.serial, output, args.package)
    package_name = args.package
    activity_name = package_name + "/com.unity3d.player.UnityPlayerGameActivity"
    result = {"status": "running", "quality": args.quality, "scene": args.scene,
              "serial": args.serial, "package_name": package_name,
              "launch_mode": args.launch_mode, "requested_seconds": args.seconds,
              "scenario_quality_verification": ("PerfHarness ready gate" if args.launch_mode == "harness"
                  else "operator labels only; confirm screenshot; runtime quality is unverified"),
              "warmup_seconds": args.warmup, "poll_interval_seconds": args.interval,
              "started_utc": datetime.now(timezone.utc).isoformat(),
              "measurement": "SurfaceFlinger actualPresentTime (second column); not GPU frame time",
              "intent_overrides_persisted": False}
    dump_json(output / "summary.json", result)
    log_process = None
    log_handle = None
    measurement_log_start = measurement_log_end = None
    try:
        state = adb.run("get-state").strip()
        if state != "device":
            raise RuntimeError(f"ADB device is not ready: {state!r}")
        if args.launch_mode == "harness":
            adb.run("shell", "am", "force-stop", package_name)
            # Allow Android to finish tearing down the previous Activity before
            # starting another GameActivity (immediate -W relaunch can return 255).
            time.sleep(1)
        log_handle = (output / "logcat.log").open("wb")
        log_process = subprocess.Popen(adb.prefix + ["logcat", "-v", "threadtime", "-T", "1", "-s", "Unity", "AndroidRuntime"],
                                       stdout=log_handle, stderr=subprocess.STDOUT)
        if args.launch_mode == "harness":
            launch = adb.run("shell", "am", "start", "-W", "-n", activity_name,
                             "--es", "rostok.perf.scene", args.scene,
                             "--es", "rostok.perf.quality", args.quality)
            (output / "launch.txt").write_text(launch, encoding="utf-8")
            if re.search(r"^Error", launch, re.MULTILINE):
                raise RuntimeError(f"Android could not launch the activity: {launch}")
        pid = adb.run("shell", "pidof", package_name).strip().split()
        if len(pid) != 1 or not pid[0].isdigit():
            raise RuntimeError(f"Expected exactly one running game PID, got {pid!r}")
        result["pid"] = int(pid[0])
        if args.launch_mode == "harness":
            ready = f"[RostokPerfHarness] ready scene={args.scene} quality={args.quality}"
            deadline = time.monotonic() + 60
            while True:
                if log_process.poll() is not None:
                    raise RuntimeError("logcat stopped before the PerfHarness became ready")
                text = (output / "logcat.log").read_text(encoding="utf-8", errors="replace")
                ready_lines = [line for line in text.splitlines() if ready in line
                               and re.match(r"^\d\d-\d\d\s+[\d:.]+\s+" + re.escape(pid[0]) + r"\s+", line)]
                if ready_lines:
                    result["ready_log"] = ready_lines[-1]
                    break
                if time.monotonic() >= deadline:
                    raise RuntimeError(f"No ready gate for PID {pid[0]} within 60 s: {ready}")
                time.sleep(0.25)
        print(f"Ready: {args.scene}/{args.quality}; warming up {args.warmup:g} s", flush=True)
        time.sleep(args.warmup)
        early_log = (output / "logcat.log").read_text(encoding="utf-8", errors="replace")
        if any("[RostokPerfHarness] scenario_invalid" in line for line in process_log_lines(early_log, result["pid"])):
            raise RuntimeError("PerfHarness scenario was invalidated during warmup")
        result["device"] = {key: adb.run("shell", "getprop", prop).strip() for key, prop in (
            ("model", "ro.product.model"), ("android", "ro.build.version.release"),
            ("api", "ro.build.version.sdk"), ("soc", "ro.soc.model"))}
        result["device"]["screen"] = adb.run("shell", "wm", "size").strip()
        package = adb.run("shell", "dumpsys", "package", package_name)
        (output / "package.txt").write_text(package, encoding="utf-8")
        result["package"] = package_metadata(package)

        def activity_evidence(suffix: str) -> None:
            live_pid = adb.run("shell", "pidof", package_name).strip().split()
            if live_pid != pid:
                raise RuntimeError(f"Game PID changed during run: {pid!r} -> {live_pid!r}")
            activity = adb.run("shell", "dumpsys", "activity", "activities")
            (output / f"activity_{suffix}.txt").write_text(activity, encoding="utf-8")
            result[f"resumed_activity_{suffix}"] = require_foreground(activity, package_name)

        activity_evidence("before")
        result["before"] = adb.snapshot("before")
        layer_list = adb.run("shell", "dumpsys", "SurfaceFlinger", "--list")
        (output / "layers.txt").write_text(layer_list, encoding="utf-8")
        layer, candidates = find_surface_layer(layer_list, package_name)
        result["layer"] = layer
        result["layer_candidates"] = candidates
        polls = []
        all_stamps = set()
        previous_stamps = set()

        def poll(elapsed: float, phase: str) -> list[int]:
            nonlocal previous_stamps
            raw = adb.run("shell", "dumpsys", "SurfaceFlinger", "--latency", layer)
            period, stamps = parse_latency(raw)
            current = set(stamps)
            overlap = len(current & previous_stamps) if previous_stamps else None
            entry = {"phase": phase, "host_elapsed_seconds": elapsed,
                     "captured_utc": datetime.now(timezone.utc).isoformat(),
                     "display_period_ns": period, "valid_timestamp_count": len(stamps),
                     "overlap_with_previous": overlap, "actual_present_ns": stamps, "raw": raw}
            with (output / "latency_polls.jsonl").open("a", encoding="utf-8") as handle:
                handle.write(json.dumps(entry) + "\n")
            polls.append(entry)
            all_stamps.update(current)
            previous_stamps = current
            return stamps

        initial = poll(0, "initial")
        if not initial:
            raise RuntimeError("Initial SurfaceFlinger dump contains no valid presentation timestamps")
        # The ring buffer initially includes warmup frames: keep only its final
        # timestamp as the left boundary of the requested measurement window.
        first = initial[-1]
        started = time.monotonic()
        result["measurement_started_utc"] = datetime.now(timezone.utc).isoformat()
        measurement_log_start = (output / "logcat.log").stat().st_size
        next_poll = args.interval
        print(f"Measuring {args.seconds:g} s: {layer}", flush=True)
        while next_poll < args.seconds:
            delay = started + next_poll - time.monotonic()
            if delay > 0:
                time.sleep(delay)
            if time.monotonic() - started >= args.seconds:
                break
            poll(time.monotonic() - started, "sample")
            # Skip missed host deadlines instead of emitting a burst of duplicate polls.
            next_poll = (math.floor((time.monotonic() - started) / args.interval) + 1) * args.interval
        delay = started + args.seconds - time.monotonic()
        if delay > 0:
            time.sleep(delay)
        poll(time.monotonic() - started, "final")
        result["host_measurement_seconds"] = time.monotonic() - started
        result["measurement_finished_utc"] = datetime.now(timezone.utc).isoformat()
        measurement_log_end = (output / "logcat.log").stat().st_size
        activity_evidence("after")
        result["after"] = adb.snapshot("after")
        screenshot = adb.run("exec-out", "screencap", "-p", binary=True)
        if not screenshot.startswith(b"\x89PNG\r\n\x1a\n"):
            raise RuntimeError("screencap did not return a PNG")
        (output / "screenshot.png").write_bytes(screenshot)
        measured = sorted(t for t in all_stamps if t >= first)
        dump_json(output / "actual_present_ns.json", measured)
        result.update(frame_statistics(measured))
        result["poll_count"] = len(polls)
        result["possible_ring_buffer_gaps"] = [i for i, p in enumerate(polls)
            if i > 0 and p["valid_timestamp_count"] and p["overlap_with_previous"] == 0]
        result["max_host_poll_gap_seconds"] = max(b["host_elapsed_seconds"] - a["host_elapsed_seconds"]
            for a, b in zip(polls, polls[1:]))
        if result["possible_ring_buffer_gaps"]:
            raise RuntimeError("Adjacent SurfaceFlinger buffers do not overlap; frames may have been lost")
        if result["coverage_seconds"] < args.seconds * 0.9:
            raise RuntimeError("Presentation timestamp coverage is shorter than 90% of the requested window")
        result["logcat_exit_code_before_cleanup"] = log_process.poll()
        if log_process.poll() is not None:
            snapshot = adb.run("logcat", "-d", "-v", "threadtime", "-s", "Unity", "AndroidRuntime")
            (output / "logcat_recovery_snapshot.log").write_text(snapshot, encoding="utf-8")
            streamed = (output / "logcat.log").read_text(encoding="utf-8", errors="replace")
            merged = recover_logcat(streamed, snapshot, result["pid"])
            (output / "logcat_streamed.log").write_text(streamed, encoding="utf-8")
            (output / "logcat.log").write_text(merged, encoding="utf-8")
            # Recovery filters out other PIDs, so byte offsets must be recomputed.
            # Conservatively inspect the whole recovered launch + measurement log.
            measurement_log_start = 0
            measurement_log_end = len(merged.encode("utf-8"))
            result["logcat_recovered_with_pid_overlap"] = True
        result["status"] = "ok"
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError, KeyboardInterrupt) as exc:
        result["status"] = "error"
        result["error"] = str(exc) or "Interrupted"
        print(f"Measurement failed: {exc}", file=sys.stderr, flush=True)
    finally:
        if log_process is not None:
            log_process.terminate()
            try:
                log_process.wait(timeout=5)
            except subprocess.TimeoutExpired:
                log_process.kill()
                log_process.wait(timeout=5)
        if log_handle is not None:
            log_handle.close()
            if "pid" in result:
                extract_telemetry(output, result["pid"])
                invalid = [line for line in process_log_lines((output / "logcat.log").read_text(encoding="utf-8", errors="replace"), result["pid"])
                           if "[RostokPerfHarness] scenario_invalid" in line]
                if invalid:
                    result["status"] = "error"
                    result["error"] = "PerfHarness scenario invalidated after ready (including warmup)"
                    result["scenario_errors"] = invalid
                if measurement_log_start is not None:
                    raw_log = (output / "logcat.log").read_bytes()
                    window_log = raw_log[measurement_log_start:measurement_log_end].decode("utf-8", errors="replace")
                    errors = runtime_errors(window_log, result["pid"])
                    result["runtime_errors_in_measurement"] = errors
                    if errors:
                        result["status"] = "error"
                        result["error"] = "Unity/AndroidRuntime errors occurred during the measurement; inspect logcat.log"
                        print(result["error"], file=sys.stderr, flush=True)
        result["finished_utc"] = datetime.now(timezone.utc).isoformat()
        dump_json(output / "summary.json", result)
    if result["status"] != "ok":
        return 1
    print(f"{result['fps']:.2f} FPS; p95 {result['p95_frame_ms']:.2f} ms; "
          f"coverage {result['coverage_seconds']:.3f} s; {result['interval_count']} intervals; "
          f">33 ms {result['percent_over_33ms']:.2f}%; >36 ms {result['percent_over_36ms']:.2f}%")
    print(f"Saved {output / 'summary.json'}", flush=True)
    return 0


def arguments(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--launch-mode", choices=("harness", "current"), default="harness",
                        help="harness restarts with diagnostic intents; current only observes an already running game")
    parser.add_argument("--package", default=PACKAGE, help="Installed app ID; Development perf APK uses com.goida.rostok.perf")
    parser.add_argument("--quality", choices=("high", "economy"), required=True)
    parser.add_argument("--scene", choices=("menu", "tutorial", "delivery"), required=True)
    parser.add_argument("--seconds", type=float, default=40)
    parser.add_argument("--warmup", type=float, default=12)
    parser.add_argument("--interval", type=float, default=0.75)
    parser.add_argument("--output", type=Path, required=True, help="Empty directory for this single measurement")
    parser.add_argument("--adb", default=DEFAULT_ADB)
    parser.add_argument("--serial", default=DEFAULT_SERIAL)
    args = parser.parse_args(argv)
    if not re.fullmatch(r"[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)+", args.package):
        parser.error("--package must be a dotted Android application ID")
    if not math.isfinite(args.seconds) or args.seconds <= 0:
        parser.error("--seconds must be finite and positive")
    if not math.isfinite(args.warmup) or not 0 <= args.warmup <= 60:
        parser.error("--warmup must be between 0 and 60 seconds")
    if not math.isfinite(args.interval) or not 0.1 <= args.interval <= 1:
        parser.error("--interval must be between 0.1 and 1 second to retain ring buffer overlap")
    return args


if __name__ == "__main__":
    try:
        sys.exit(measure(arguments()))
    except (OSError, ValueError) as exc:
        print(f"Measurement failed: {exc}", file=sys.stderr)
        sys.exit(1)
