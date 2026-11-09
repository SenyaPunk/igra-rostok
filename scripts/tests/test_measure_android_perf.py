"""Synthetic smoke tests. These do not construct Adb or contact a device."""
import importlib.util
from pathlib import Path
import unittest
from tempfile import TemporaryDirectory

spec = importlib.util.spec_from_file_location("measure_android_perf", Path(__file__).parents[1] / "measure_android_perf.py")
perf = importlib.util.module_from_spec(spec)
spec.loader.exec_module(perf)


class PresentationStatisticsTests(unittest.TestCase):
    def test_second_column_deduplicated_and_pending_frames_excluded(self):
        refresh, stamps = perf.parse_latency("""16666667
10 1000000000 99
11 1033333333 88
12 1033333333 77
13 0 66
14 9223372036854775807 55
15 1066666666 44
not frame data
""")
        self.assertEqual(refresh, 16666667)
        self.assertEqual(stamps, [1000000000, 1033333333, 1066666666])
        stats = perf.frame_statistics(stamps)
        self.assertEqual(stats["timestamp_count"], 3)
        self.assertAlmostEqual(stats["fps"], 30, places=5)
        self.assertEqual(stats["percent_over_33ms"], 100)
        self.assertEqual(stats["percent_over_36ms"], 0)

    def test_stall_affects_fps_and_percentiles(self):
        # 19 displayed intervals: eighteen 30 ms frames, followed by one 100 ms stall.
        stamps = [1000000000 + i * 30000000 for i in range(19)]
        stamps.append(stamps[-1] + 100000000)
        stats = perf.frame_statistics(reversed(stamps + stamps))
        self.assertEqual(stats["interval_count"], 19)
        self.assertAlmostEqual(stats["coverage_seconds"], 0.64)
        self.assertAlmostEqual(stats["fps"], 19 / 0.64)
        self.assertAlmostEqual(stats["p95_frame_ms"], 37)
        self.assertEqual(stats["max_frame_ms"], 100)
        self.assertEqual(stats["frames_over_33ms"], 1)
        self.assertEqual(stats["frames_over_36ms"], 1)

    def test_empty_or_single_frame_cannot_be_reported_as_success(self):
        for stamps in ([], [0], [1000000000], [1000000000, 1000000000], [perf.PENDING]):
            with self.subTest(stamps=stamps), self.assertRaises(ValueError):
                perf.frame_statistics(stamps)

    def test_overlapping_buffers_cover_full_window_and_omit_warmup(self):
        # 1200 intervals at exactly 30 Hz. Individual buffers expose at most 127 frames.
        all_frames = [2000000000 + i * 33333333 for i in range(1201)]
        initial = [1000000000, all_frames[0]]
        union = set(initial)
        for end in range(30, len(all_frames), 30):
            raw = "16666667\n" + "\n".join(f"1 {t} 2" for t in all_frames[max(0, end - 126):end + 1])
            union.update(perf.parse_latency(raw)[1])
        measured = [t for t in union if t >= initial[-1]]
        stats = perf.frame_statistics(measured)
        self.assertEqual(stats["interval_count"], 1200)
        self.assertAlmostEqual(stats["coverage_seconds"], 40, places=5)
        self.assertAlmostEqual(stats["fps"], 30, places=5)

    def test_layer_selection_uses_package_and_newest_blast_surface(self):
        layer, candidates = perf.find_surface_layer("\n".join([
            "SurfaceView[other.package](BLAST)#999", "SurfaceView[com.goida.rostok](BLAST)#123",
            "SurfaceView[com.goida.rostok](BLAST)#130", "com.goida.rostok/com.unity3d.player.UnityPlayerGameActivity#140"]))
        self.assertTrue(layer.endswith("#130"))
        self.assertEqual(len(candidates), 2)
        with self.assertRaises(ValueError):
            perf.find_surface_layer("SurfaceView[other.package](BLAST)#999")

    def test_android_seventeen_requested_state_wrapper_keeps_real_layer_name(self):
        # Exact SurfaceView lines from the S25 Android 17 --list dump, 2026-11-09.
        raw = "\n".join([
            "RequestedLayerState{Background for c4c8791 SurfaceView[com.goida.rostok/com.unity3d.player.UnityPlayerGameActivity]@0#3952 parentId=3950 relativeParentId=3946 z=-2147483648}",
            "RequestedLayerState{c4c8791 SurfaceView[com.goida.rostok/com.unity3d.player.UnityPlayerGameActivity]@0(BLAST)#3951 parentId=3950}",
            "RequestedLayerState{c4c8791 SurfaceView[com.goida.rostok/com.unity3d.player.UnityPlayerGameActivity]@0#3950 parentId=3949 relativeParentId=3946 z=-2}",
        ])
        expected = "c4c8791 SurfaceView[com.goida.rostok/com.unity3d.player.UnityPlayerGameActivity]@0(BLAST)#3951"
        layer, candidates = perf.find_surface_layer(raw)
        self.assertEqual(layer, expected)
        self.assertEqual(len(candidates), 2)
        self.assertFalse(any("RequestedLayerState" in name or "parentId=" in name for name in candidates))
        self.assertFalse(any(name.startswith("Background for ") for name in candidates))

    def test_plain_redmi_layer_name_is_unchanged_and_background_is_excluded(self):
        layer = "SurfaceView[com.goida.rostok/com.unity3d.player.UnityPlayerGameActivity](BLAST)#15725"
        self.assertEqual(perf.find_surface_layer(layer), (layer, [layer]))
        with self.assertRaises(ValueError):
            perf.find_surface_layer("Background for " + layer)
        wrapped = "RequestedLayerState{" + layer + " parentId=50}"
        self.assertEqual(perf.find_surface_layer(wrapped), (layer, [layer]))


class MeasurementEvidenceTests(unittest.TestCase):
    def test_disconnected_log_recovery_requires_same_pid_overlap_and_keeps_errors(self):
        first = "11-09 12:00:01.000 222 223 I Unity : frame one"
        overlap = "11-09 12:00:02.000 222 223 I Unity : frame two"
        failure = "11-09 12:00:03.000 222 223 E Unity : scenario_invalid"
        other = "11-09 12:00:02.000 111 112 I Unity : other process"
        merged = perf.recover_logcat(first + "\n" + overlap, other + "\n" + overlap + "\n" + failure, 222)
        self.assertEqual(perf.process_log_lines(merged, 222), [first, overlap, failure])
        self.assertEqual(perf.runtime_errors(merged, 222), [failure])
        for snapshot in (other, failure, "--------- beginning of main"):
            with self.assertRaises(RuntimeError):
                perf.recover_logcat(first + "\n" + overlap, snapshot, 222)

    def test_diagnostic_package_is_explicit_and_never_matches_release_layer(self):
        primary = "SurfaceView[com.goida.rostok/com.unity3d.player.UnityPlayerGameActivity](BLAST)#10"
        diagnostic = "SurfaceView[com.goida.rostok.perf/com.unity3d.player.UnityPlayerGameActivity](BLAST)#20"
        raw = primary + "\n" + diagnostic
        self.assertEqual(perf.find_surface_layer(raw)[0], primary)
        self.assertEqual(perf.find_surface_layer(raw, "com.goida.rostok.perf")[0], diagnostic)
        args = perf.arguments(["--package", "com.goida.rostok.perf", "--quality", "high", "--scene", "menu", "--output", "/tmp/unused"])
        self.assertEqual(args.package, "com.goida.rostok.perf")
        activity = "topResumedActivity: ActivityRecord{com.goida.rostok.perf/com.unity3d.player.UnityPlayerGameActivity}"
        with self.assertRaises(RuntimeError):
            perf.require_foreground(activity)
        self.assertTrue(perf.require_foreground(activity, args.package))

    def test_current_mode_is_explicit_and_harness_remains_default(self):
        required = ["--quality", "high", "--scene", "menu", "--output", "/tmp/unused"]
        self.assertEqual(perf.arguments(required).launch_mode, "harness")
        self.assertEqual(perf.arguments(required + ["--launch-mode", "current"]).launch_mode, "current")
        self.assertEqual(perf.arguments(required).seconds, 40)

    def test_only_measured_process_errors_invalidate_a_window(self):
        log = "\n".join([
            "11-09 12:00:00.000  111  112 E Unity : previous process failed",
            "11-09 12:00:00.001  222  223 W Unity : warning",
            "11-09 12:00:00.002  222  223 I Unity : error count=0",
            "11-09 12:00:00.003  222  223 E Unity : NullReferenceException",
            "11-09 12:00:00.004  222  223 F AndroidRuntime: FATAL EXCEPTION",
            "11-09 12:00:00.005  2222 223 E Unity : other PID shares prefix",
        ])
        self.assertEqual(len(perf.process_log_lines(log, 222)), 4)
        errors = perf.runtime_errors(log, 222)
        self.assertEqual(len(errors), 2)
        self.assertIn("NullReferenceException", errors[0])
        self.assertIn("FATAL EXCEPTION", errors[1])

    def test_telemetry_drops_stale_process_and_keeps_unavailable_metadata(self):
        with TemporaryDirectory() as directory:
            output = Path(directory)
            (output / "logcat.log").write_text("\n".join([
                '11-09 12:00:00.000 111 112 I Unity : [RostokPerf] {"fps":99}',
                '11-09 12:00:00.001 222 223 I Unity : [RostokPerf] {"fps":30,"gpu":null}',
                '11-09 12:00:00.002 222 223 I Unity : [RostokPerf] unavailable=GPU',
            ]))
            perf.extract_telemetry(output, 222)
            records = perf.json.loads((output / "telemetry.json").read_text())
            self.assertEqual(records, [{"fps": 30, "gpu": None}, {"raw": "unavailable=GPU"}])

    def test_activity_evidence_requires_resumed_game(self):
        for marker in ("topResumedActivity=", "mResumedActivity: "):
            self.assertEqual(len(perf.require_foreground(marker + "ActivityRecord{x " + perf.ACTIVITY + "}")), 1)
        with self.assertRaises(RuntimeError):
            perf.require_foreground("mResumedActivity: other.package/Main\n" + perf.ACTIVITY + " paused")

    def test_package_metadata_retains_build_and_install_identity(self):
        metadata = perf.package_metadata("""Packages:
  versionCode=1 minSdk=26 targetSdk=37
  versionName=0.1.0
  firstInstallTime=2026-11-08 23:00:00
  lastUpdateTime=2026-11-09 12:00:00
""")
        self.assertEqual(metadata["versionName"], "0.1.0")
        self.assertEqual(metadata["versionCode"], "1 minSdk=26 targetSdk=37")
        self.assertEqual(metadata["lastUpdateTime"], "2026-11-09 12:00:00")


if __name__ == "__main__":
    unittest.main()
