using System.Collections;
using System.Collections.Generic;
using Rostok.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Rostok.Runtime
{
    /// <summary>Applies independent URP quality assets and one-time device/menu selection.</summary>
    public sealed class GraphicsQualityController : MonoBehaviour
    {
        sealed class VolumeState
        {
            public VolumeProfile Profile;
            public bool BloomActive, BloomIntensityOverride;
            public float BloomIntensity;
        }

        sealed class ParticleState
        {
            public float TimeRate, DistanceRate;
            public int MaxParticles;
            public ParticleSystem.Burst[] Bursts;
        }

        readonly Dictionary<Volume, VolumeState> _volumes = new Dictionary<Volume, VolumeState>();
        readonly Dictionary<ParticleSystem, ParticleState> _particles = new Dictionary<ParticleSystem, ParticleState>();
        readonly GraphicsFrameProbe _probe = new GraphicsFrameProbe();
        RostokApp _app;
        GraphicsQualityLevel? _diagnosticOverride;
        bool _focused = true, _paused;
        Coroutine _sceneRefresh;

        public GraphicsQualityLevel ActiveQuality => _diagnosticOverride ?? _app.Settings.GraphicsQuality;

        public void Initialize(RostokApp app)
        {
            _app = app;
            bool firstSelection = EnsureSettingsSelected();
            _app.SettingsChanged += Apply;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply();
            if (firstSelection) app.SaveSettings();
        }

        internal bool EnsureSettingsSelected()
        {
            bool selected = GraphicsPolicy.InitializeSettings(_app.Settings, SystemInfo.graphicsDeviceName,
                SystemInfo.graphicsMemorySize, SystemInfo.processorFrequency);
            if (selected) _probe.Reset();
            return selected;
        }

        public void SelectManually(GraphicsQualityLevel quality)
        {
            _app.Settings.GraphicsQuality = quality;
            _app.Settings.GraphicsInitialized = true;
            _app.Settings.GraphicsAutoCalibrated = true;
            _probe.Reset();
            _app.SaveSettings();
        }

        /// <summary>Development harness override: no writes to the player's choice or calibration.</summary>
        public void SetDiagnosticOverride(GraphicsQualityLevel quality)
        {
            _diagnosticOverride = quality;
            _probe.Reset();
            Apply();
        }

        public void ClearDiagnosticOverride()
        {
            _diagnosticOverride = null;
            _probe.Reset();
            Apply();
        }

        public void Apply()
        {
            bool economy = ActiveQuality == GraphicsQualityLevel.Economy;
            string qualityName = economy ? "Economy" : "High";
            int qualityIndex = System.Array.IndexOf(QualitySettings.names, qualityName);
            if (qualityIndex >= 0 && QualitySettings.GetQualityLevel() != qualityIndex)
                QualitySettings.SetQualityLevel(qualityIndex, true);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = economy ? 30 : 60;
            ApplyScene();
            Debug.Log($"[RostokQuality] level={qualityName} target={Application.targetFrameRate} gpu={SystemInfo.graphicsDeviceName} gpuMemoryMB={SystemInfo.graphicsMemorySize}");
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _probe.Reset();
            PruneDestroyedObjects();
            ApplyScene();
            if (_sceneRefresh != null) StopCoroutine(_sceneRefresh);
            _sceneRefresh = StartCoroutine(AfterSceneStart());
        }

        IEnumerator AfterSceneStart()
        {
            yield return null; // Include particle systems created by scene Start methods.
            ApplyScene();
            _sceneRefresh = null;
        }

        void ApplyScene()
        {
            bool economy = ActiveQuality == GraphicsQualityLevel.Economy;
            foreach (var volume in FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!_volumes.TryGetValue(volume, out var state))
                {
                    if (!volume.sharedProfile) continue;
                    // Clone every component; never mutate the saved asset or another camera's profile.
                    var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                    profile.name = volume.sharedProfile.name + " (runtime quality)";
                    foreach (var component in volume.sharedProfile.components)
                        profile.components.Add(Instantiate(component));
                    state = new VolumeState { Profile = profile };
                    if (profile.TryGet<Bloom>(out var originalBloom))
                    {
                        state.BloomActive = originalBloom.active;
                        state.BloomIntensity = originalBloom.intensity.value;
                        state.BloomIntensityOverride = originalBloom.intensity.overrideState;
                    }
                    _volumes.Add(volume, state);
                    volume.profile = profile;
                }
                // An inactive component leaves the default Volume stack intact. Explicit zero
                // overrides also prohibit effects that are present only in the pipeline defaults.
                if (!state.Profile.TryGet<FilmGrain>(out var grain)) grain = state.Profile.Add<FilmGrain>();
                grain.active = true;
                grain.intensity.Override(0f);
                if (!state.Profile.TryGet<ChromaticAberration>(out var chromatic))
                    chromatic = state.Profile.Add<ChromaticAberration>();
                chromatic.active = true;
                chromatic.intensity.Override(0f);
                if (!state.Profile.TryGet<Bloom>(out var bloom)) bloom = state.Profile.Add<Bloom>();
                bloom.active = economy || state.BloomActive;
                bloom.intensity.value = economy ? 0f : state.BloomIntensity;
                bloom.intensity.overrideState = economy || state.BloomIntensityOverride;
            }
            foreach (var system in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var emission = system.emission;
                var main = system.main;
                if (!_particles.TryGetValue(system, out var original))
                {
                    var bursts = new ParticleSystem.Burst[emission.burstCount];
                    emission.GetBursts(bursts);
                    original = new ParticleState { TimeRate = emission.rateOverTimeMultiplier,
                        DistanceRate = emission.rateOverDistanceMultiplier, MaxParticles = main.maxParticles, Bursts = bursts };
                    _particles.Add(system, original);
                }
                float factor = economy ? 0.5f : 1f;
                emission.rateOverTimeMultiplier = original.TimeRate * factor;
                emission.rateOverDistanceMultiplier = original.DistanceRate * factor;
                main.maxParticles = economy && original.MaxParticles > 0
                    ? Mathf.Max(1, Mathf.RoundToInt(original.MaxParticles * factor)) : original.MaxParticles;
                var scaled = new ParticleSystem.Burst[original.Bursts.Length];
                for (int i = 0; i < scaled.Length; i++)
                {
                    scaled[i] = original.Bursts[i];
                    scaled[i].count = Scale(original.Bursts[i].count, factor);
                }
                emission.SetBursts(scaled);
            }
        }

        static ParticleSystem.MinMaxCurve Scale(ParticleSystem.MinMaxCurve original, float factor)
        {
            var result = original;
            if (original.mode == ParticleSystemCurveMode.Constant) result.constant = original.constant * factor;
            else if (original.mode == ParticleSystemCurveMode.TwoConstants)
            {
                result.constantMin = original.constantMin * factor;
                result.constantMax = original.constantMax * factor;
            }
            else result.curveMultiplier = original.curveMultiplier * factor;
            return result;
        }

        void Update()
        {
            var settings = _app.Settings;
            if (_diagnosticOverride.HasValue || settings.GraphicsAutoCalibrated || !_focused || _paused ||
                settings.GraphicsQuality != GraphicsQualityLevel.High || SceneManager.GetActiveScene().name != "MainMenu") return;
            _probe.Add(Time.unscaledDeltaTime);
            if (!_probe.Complete) return;
            settings.GraphicsAutoCalibrated = true;
            if (_probe.ShouldLower) settings.GraphicsQuality = GraphicsQualityLevel.Economy;
            Debug.Log($"[RostokQuality] menu sample frames={_probe.Frames} seconds={_probe.Seconds:F3} averageMs={1000 * _probe.Seconds / _probe.Frames:F2} lowered={_probe.ShouldLower}");
            _app.SaveSettings();
        }

        void OnApplicationFocus(bool focus) { _focused = focus; _probe.Reset(); }
        void OnApplicationPause(bool paused) { _paused = paused; _probe.Reset(); }

        void PruneDestroyedObjects()
        {
            var volumes = new List<Volume>();
            foreach (var pair in _volumes) if (!pair.Key) { Release(pair.Value.Profile); volumes.Add(pair.Key); }
            foreach (var volume in volumes) _volumes.Remove(volume);
            var particles = new List<ParticleSystem>();
            foreach (var pair in _particles) if (!pair.Key) particles.Add(pair.Key);
            foreach (var system in particles) _particles.Remove(system);
        }

        static void Release(VolumeProfile profile)
        {
            if (!profile) return;
            foreach (var component in profile.components) if (component) Destroy(component);
            Destroy(profile);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_app) _app.SettingsChanged -= Apply;
            foreach (var pair in _volumes)
            {
                if (pair.Key) pair.Key.profile = null;
                Release(pair.Value.Profile);
            }
            _volumes.Clear();
        }
    }
}
