#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rostok.Runtime
{
    /// <summary>
    /// Development-player diagnostics. CPU samples include waits; post CPU samples measure
    /// submission, not GPU execution. Unsupported GPU counters remain null in the log.
    /// </summary>
    public sealed class PerformanceTelemetry : MonoBehaviour
    {
        public static string Scenario { get; set; } = "interactive";
        static PerformanceTelemetry _instance;
        /// <summary>Discard screenshot encoding and the adjacent frames from telemetry windows.</summary>
        public static void ExcludeScreenshot()
        {
            if (_instance) _instance.BeginWindow(true);
        }
        const double WindowSeconds = 5;
        const double WarmupSeconds = 2;
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly string[] Requested =
        {
            "Main Thread", "Render Thread", "GPU Frame Time", "Draw Calls Count",
            "SetPass Calls Count", "Triangles Count", "Gfx.WaitForPresentOnGfxThread",
            "WaitForTargetFPS", "PostProcessPass", "Blit PostProcessing Effects",
            "Blit Final PostProcessing", "UberPostProcess", "Bloom", "DrawOpaqueObjects",
            "DrawTransparentObjects", "MainLightShadow", "AdditionalLightsShadow",
            "Draw Main Light Shadowmap", "Setup Main Shadowmap",
            "RG_BloomPrefilter", "RG_BloomDownsample", "RG_BloomUpsample", "RG_UberPost",
            "RG_FinalBlit", "RG_SetupPostFX", "RG_BloomSetup", "RG_UberPostSetupBloomPass"
        };

        sealed class Metric : IDisposable
        {
            public string Name, Unit;
            public bool Gpu;
            public ProfilerRecorder Recorder;
            public double Sum;
            public int Samples;
            public void Sample()
            {
                if (!Recorder.Valid || Recorder.Count == 0) return;
                var sample = Recorder.GetSample(0); // Capacity is one; Count above is buffer occupancy.
                if (sample.Count == 0) return;
                long value = sample.Value;
                // A zero GPU duration is unsupported/missing data, never a measured free frame.
                if (Gpu && value <= 0) return;
                Sum += value; Samples++;
            }
            public void Reset()
            {
                Sum = 0; Samples = 0;
                // Do not carry a last nonzero sample from a now-disabled pass into a new window.
                if (Recorder.Valid) { Recorder.Reset(); Recorder.Start(); }
            }
            public void Dispose() { if (Recorder.Valid) Recorder.Dispose(); }
        }

        readonly List<Metric> _metrics = new List<Metric>();
        readonly List<float> _deltasMs = new List<float>(512);
        readonly FrameTiming[] _timing = new FrameTiming[1];
        double _readyAt, _seconds, _gpuMs, _cpuMs, _mainMs, _renderMs;
        int _timingSamples, _gpuSamples;
        ulong _lastTimingStamp;
        string _scene;
        int _quality, _targetFps, _windowId;
        bool _discovered, _effectsLogged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var go = new GameObject("[RostokPerf]");
            DontDestroyOnLoad(go);
            go.AddComponent<PerformanceTelemetry>();
        }

        void Awake()
        {
            _instance = this;
            Debug.Log("[RostokPerf] device=" + SystemInfo.deviceModel + " gpu=" + SystemInfo.graphicsDeviceName
                + " api=" + SystemInfo.graphicsDeviceType + " graphicsMemoryMb=" + SystemInfo.graphicsMemorySize
                + " cpuMHz=" + SystemInfo.processorFrequency + " frameTimingEnabled=" + FrameTimingManager.IsFeatureEnabled()
                + " note=CPU_includes_waits;post_CPU_is_submission;null_is_unavailable;timings_are_previous_frames");
            SceneManager.activeSceneChanged += SceneChanged;
            _scene = SceneManager.GetActiveScene().name;
            _quality = QualitySettings.GetQualityLevel();
            _targetFps = Application.targetFrameRate;
            BeginWindow(true);
        }

        void SceneChanged(Scene before, Scene after)
        {
            _scene = after.name;
            BeginWindow(true);
        }

        void BeginWindow(bool warmup)
        {
            _deltasMs.Clear(); _seconds = _gpuMs = _cpuMs = _mainMs = _renderMs = 0;
            _timingSamples = _gpuSamples = 0;
            foreach (var metric in _metrics) metric.Reset();
            if (warmup) { _readyAt = Time.realtimeSinceStartupAsDouble + WarmupSeconds; _discovered = false; _effectsLogged = false; }
        }

        void Discover()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var found = new StringBuilder();
            foreach (var handle in handles)
            {
                var description = ProfilerRecorderHandle.GetDescription(handle);
                if (Array.IndexOf(Requested, description.Name) < 0) continue;
                found.Append(description.Name).Append('[').Append(description.UnitType).Append("]; ");
                AddMetric(handle, description, false);
                if (description.Name == "PostProcessPass" || description.Name == "Blit PostProcessing Effects"
                    || description.Name == "Blit Final PostProcessing" || description.Name == "Bloom"
                    || description.Name == "UberPostProcess" || description.Name == "DrawOpaqueObjects"
                    || description.Name == "DrawTransparentObjects" || description.Name == "MainLightShadow"
                    || description.Name == "AdditionalLightsShadow" || description.Name == "Draw Main Light Shadowmap"
                    || description.Name == "RG_BloomPrefilter" || description.Name == "RG_BloomDownsample"
                    || description.Name == "RG_BloomUpsample" || description.Name == "RG_UberPost"
                    || description.Name == "RG_FinalBlit")
                    AddMetric(handle, description, true);
            }
            Debug.Log("[RostokPerf] counters_available=" + found
                + " post_GPU_requires_driver_support;post_marker_hierarchy_must_not_be_summed");
            _discovered = true;
        }

        void AddMetric(ProfilerRecorderHandle handle, ProfilerRecorderDescription description, bool gpu)
        {
            foreach (var metric in _metrics)
                if (metric.Name == description.Name && metric.Gpu == (gpu || description.Name == "GPU Frame Time")) return;
            try
            {
                var options = ProfilerRecorderOptions.StartImmediately
                    | ProfilerRecorderOptions.WrapAroundWhenCapacityReached
                    | ProfilerRecorderOptions.SumAllSamplesInFrame;
                if (gpu) options |= ProfilerRecorderOptions.GpuRecorder;
                var recorder = new ProfilerRecorder(handle, 1, options);
                if (!recorder.Valid) { recorder.Dispose(); return; }
                _metrics.Add(new Metric { Name = description.Name, Unit = description.UnitType.ToString(),
                    Gpu = gpu || description.Name == "GPU Frame Time", Recorder = recorder });
            }
            catch (Exception e) { Debug.Log("[RostokPerf] unavailable=" + description.Name + " reason=" + e.Message); }
        }

        void Update()
        {
            // Keep interactive quality changes out of the preceding configuration's window.
            int quality = QualitySettings.GetQualityLevel();
            if (quality != _quality || Application.targetFrameRate != _targetFps)
            {
                _quality = quality;
                _targetFps = Application.targetFrameRate;
                BeginWindow(true);
            }
            FrameTimingManager.CaptureFrameTimings();
            if (Time.realtimeSinceStartupAsDouble < _readyAt) return;
            if (!_discovered) { Discover(); return; }
            if (!_effectsLogged) { LogConfiguredEffects(); _effectsLogged = true; }
            float dt = Time.unscaledDeltaTime;
            if (!(dt > 0)) return;
            _seconds += dt;
            _deltasMs.Add(dt * 1000f);
            foreach (var metric in _metrics) metric.Sample();
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
            {
                var timing = _timing[0];
                if (timing.frameStartTimestamp != _lastTimingStamp)
                {
                    _lastTimingStamp = timing.frameStartTimestamp;
                    if (timing.cpuFrameTime > 0)
                    {
                        _cpuMs += timing.cpuFrameTime; _mainMs += timing.cpuMainThreadFrameTime;
                        _renderMs += timing.cpuRenderThreadFrameTime; _timingSamples++;
                    }
                    if (timing.gpuFrameTime > 0) { _gpuMs += timing.gpuFrameTime; _gpuSamples++; }
                }
            }
            if (_seconds >= WindowSeconds) { Report(); BeginWindow(false); }
        }


        static string Effect(VolumeProfile profile)
        {
            if (!profile) return "no_profile";
            profile.TryGet<FilmGrain>(out var grain);
            profile.TryGet<Bloom>(out var bloom);
            profile.TryGet<Vignette>(out var vignette);
            profile.TryGet<ChromaticAberration>(out var chromatic);
            return "filmGrainComponentActive=" + (grain && grain.active)
                + ",filmGrainEffective=" + (grain && grain.active && grain.IsActive())
                + ",filmGrainIntensity=" + (grain ? grain.intensity.value.ToString("0.###", Invariant) : "absent")
                + ",bloomEffective=" + (bloom && bloom.active && bloom.IsActive())
                + ",bloomIntensity=" + (bloom ? bloom.intensity.value.ToString("0.###", Invariant) : "absent")
                + ",vignetteEffective=" + (vignette && vignette.active && vignette.IsActive())
                + ",vignetteIntensity=" + (vignette ? vignette.intensity.value.ToString("0.###", Invariant) : "absent")
                + ",chromaticEffective=" + (chromatic && chromatic.active && chromatic.IsActive());
        }

        void LogConfiguredEffects()
        {
            // Configuration evidence only. This is not an attribution of the device bottleneck.
            var stack = VolumeManager.instance.stack;
            var grain = stack?.GetComponent<FilmGrain>();
            var bloom = stack?.GetComponent<Bloom>();
            var vignette = stack?.GetComponent<Vignette>();
            Debug.Log("[RostokPerf] configured_stack scene=" + _scene
                + " filmGrainComponentActive=" + (grain && grain.active)
                + " filmGrainEffective=" + (grain && grain.active && grain.IsActive())
                + " filmGrainIntensity=" + (grain ? grain.intensity.value.ToString("0.###", Invariant) : "unavailable")
                + " bloomEffective=" + (bloom && bloom.active && bloom.IsActive())
                + " bloomIntensity=" + (bloom ? bloom.intensity.value.ToString("0.###", Invariant) : "unavailable")
                + " vignetteEffective=" + (vignette && vignette.active && vignette.IsActive())
                + " vignetteIntensity=" + (vignette ? vignette.intensity.value.ToString("0.###", Invariant) : "unavailable"));
            foreach (var volume in FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Debug.Log("[RostokPerf] configured_volume name=" + volume.name + " enabled=" + volume.enabled
                    + " weight=" + volume.weight.ToString("0.###", Invariant) + " " + Effect(volume.profile));
            foreach (var camera in UnityEngine.Camera.allCameras)
            {
                if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
                    Debug.Log("[RostokPerf] configured_camera name=" + camera.name
                        + " postProcessing=" + data.renderPostProcessing + " dithering=" + data.dithering
                        + " antiAliasing=" + data.antialiasing + " hdr=" + camera.allowHDR);
            }
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
                Debug.Log("[RostokPerf] configured_pipeline name=" + pipeline.name
                    + " scale=" + pipeline.renderScale.ToString("0.###", Invariant) + " msaa=" + pipeline.msaaSampleCount
                    + " mainShadows=" + pipeline.supportsMainLightShadows + " shadowMap=" + pipeline.mainLightShadowmapResolution
                    + " cascades=" + pipeline.shadowCascadeCount + " shadowDistance=" + pipeline.shadowDistance
                    + " softShadows=" + pipeline.supportsSoftShadows + " hdr=" + pipeline.supportsHDR);
        }

        static string Number(double sum, int count) => count > 0 ? (sum / count).ToString("0.###", Invariant) : "null";
        static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        void Report()
        {
            _deltasMs.Sort();
            int p95 = Mathf.Clamp(Mathf.CeilToInt(_deltasMs.Count * .95f) - 1, 0, _deltasMs.Count - 1);
            int window = ++_windowId;
            var log = new StringBuilder(2048);
            log.Append("[RostokPerf] {\"type\":\"summary\",\"windowId\":").Append(window)
                .Append(",\"scene\":").Append(Quote(_scene)).Append(",\"scenario\":").Append(Quote(Scenario))
                .Append(",\"quality\":").Append(Quote(QualitySettings.names[QualitySettings.GetQualityLevel()]))
                .Append(",\"targetFps\":").Append(Application.targetFrameRate).Append(",\"frames\":").Append(_deltasMs.Count)
                .Append(",\"seconds\":").Append(_seconds.ToString("0.###", Invariant))
                .Append(",\"fps\":").Append((_deltasMs.Count / _seconds).ToString("0.###", Invariant))
                .Append(",\"p95FrameMs\":").Append(_deltasMs[p95].ToString("0.###", Invariant))
                .Append(",\"frameTimingCpuMs\":").Append(Number(_cpuMs, _timingSamples))
                .Append(",\"frameTimingMainMs\":").Append(Number(_mainMs, _timingSamples))
                .Append(",\"frameTimingRenderMs\":").Append(Number(_renderMs, _timingSamples))
                .Append(",\"frameTimingGpuMs\":").Append(Number(_gpuMs, _gpuSamples))
                .Append(",\"frameTimingSamples\":").Append(_timingSamples)
                .Append(",\"gpuTimingSamples\":").Append(_gpuSamples);
            Debug.Log(log.Append('}').ToString());
            // Bounded ASCII chunks avoid Android logcat truncating a large counters array.
            // Join chunks to their summary by process PID and windowId.
            for (int start = 0; start < _metrics.Count; start += 6)
            {
                log.Clear();
                log.Append("[RostokPerf] {\"type\":\"counters\",\"windowId\":").Append(window)
                    .Append(",\"counters\":[");
                for (int i = start; i < Mathf.Min(start + 6, _metrics.Count); i++)
                {
                    var metric = _metrics[i];
                    if (i > start) log.Append(',');
                    bool time = metric.Unit.IndexOf("Nanoseconds", StringComparison.OrdinalIgnoreCase) >= 0;
                    log.Append("{\"name\":").Append(Quote(metric.Name)).Append(",\"gpu\":").Append(metric.Gpu ? "true" : "false")
                        .Append(",\"valid\":").Append(metric.Recorder.Valid ? "true" : "false")
                        .Append(",\"samples\":").Append(metric.Samples)
                        .Append(",\"unit\":").Append(Quote(time ? "ms" : metric.Unit))
                        .Append(",\"average\":").Append(Number(time ? metric.Sum / 1e6 : metric.Sum, metric.Samples)).Append('}');
                }
                Debug.Log(log.Append("]}").ToString());
            }
        }

        void OnApplicationFocus(bool focused) { BeginWindow(true); }
        void OnApplicationPause(bool paused) { BeginWindow(true); }

        void OnDestroy()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            if (_instance == this) _instance = null;
            foreach (var metric in _metrics) metric.Dispose();
            _metrics.Clear();
        }
    }
}
#endif
