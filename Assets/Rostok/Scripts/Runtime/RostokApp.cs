using System;
using System.Collections.Generic;
using System.Globalization;
using Rostok.Core;
using Rostok.Core.Meta;
using Rostok.Core.Levels;
using Rostok.UI;
using Rostok.Gameplay.Levels;
using UnityEngine;

namespace Rostok.Runtime
{
    /// <summary>
    /// Точка входа приложения: настройки, прогресс, сигналы и звук живут между сценами.
    /// Создаётся автоматически при первом обращении.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class RostokApp : MonoBehaviour
    {
        const string SettingsKey = "rostok.settings.v1";
        const string ProgressKey = "rostok.progress.v1";
        const string MetaKey = "rostok.meta.v1";

        static RostokApp _instance;
        float _sessionStartedAt;
        public float SessionTime => Time.unscaledTime - _sessionStartedAt;
        public static RostokApp Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[RostokApp]");
                    _instance = go.AddComponent<RostokApp>();
                }
                return _instance;
            }
        }

        public GameSettings Settings { get; private set; }
        public PlayerProgress Progress { get; private set; }
        public SignalHub Signals { get; private set; }
        public AudioService Audio { get; private set; }
        /// <summary>Сменный получатель событий для очков, миссий и достижений.</summary>
        public IGameEventSink EventSink { get; set; } = NullGameEventSink.Instance;
        public GraphicsQualityController Graphics { get; private set; }
        public MetaService Meta { get; private set; }
        public float MetaClock { get; private set; }
        public bool IsCapture { get; private set; }
        readonly List<SessionRecord> _sessionRecords = new List<SessionRecord>();
        public IReadOnlyList<SessionRecord> SessionRecords => _sessionRecords;
        public RostokHostBridge Host { get; private set; }

        public event Action SettingsChanged;

        void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            _sessionStartedAt = Time.unscaledTime;
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            Settings = Load<GameSettings>(SettingsKey) ?? new GameSettings();
            Settings.Sanitize();
            // Host choices are session-scoped: next launch without a command is standalone.
            if (Settings.Source == SignalSourceKind.HostEmg) Settings.Source = SignalSourceKind.ChannelEmulator;
            if (Settings.Source == SignalSourceKind.HostPattern) Settings.Source = SignalSourceKind.PatternStreamEmulator;
            Progress = Load<PlayerProgress>(ProgressKey) ?? new PlayerProgress();
            foreach (var arg in Environment.GetCommandLineArgs())
                if (arg.StartsWith("-rostok", StringComparison.OrdinalIgnoreCase) && arg.IndexOf("capture", StringComparison.OrdinalIgnoreCase) >= 0) IsCapture = true;
            var contexts = new List<MissionLevelContext>();
            foreach (var id in LevelCatalog.Ids)
            {
                var spec = LevelCatalog.Create(id, Settings.Difficulty);
                contexts.Add(new MissionLevelContext { LevelId = id, TotalSeeds = spec.Seeds.Count + spec.GripSpots.Count,
                    TotalGates = spec.Sluices.Count, HasAnchors = spec.Anchors.Count > 0,
                    HasGates = spec.Sluices.Count > 0, HasFlowers = spec.Flowers.Count > 0,
                    HasModeSwitches = spec.Flowers.Count > 0 || spec.GripSpots.Count > 0, TrackGateAttempts = true });
            }
            Meta = new MetaService(Load<ProgressData>(MetaKey), contexts, LevelCatalog.Ids);
            EventSink = Meta;
            Meta.Warning += _ => { if(Meta.Fatigue.Current==FatigueLevel.Rest)FindFirstObjectByType<UiRoot>()?.Toast(Meta.Fatigue.Advice, true); };

            Signals = gameObject.AddComponent<SignalHub>();
            Signals.Configure(Settings);
            Audio = gameObject.AddComponent<AudioService>();
            Audio.Apply(Settings.Audio);
            Graphics = gameObject.AddComponent<GraphicsQualityController>();
            Graphics.Initialize(this);
            Host = gameObject.AddComponent<RostokHostBridge>();
            Host.Initialize();
        }

        public void SaveSettings()
        {
            Settings.Sanitize();
            Graphics?.EnsureSettingsSelected();
            Save(SettingsKey, Settings);
            Signals.Configure(Settings);
            Host?.ApplySource();
            Audio.Apply(Settings.Audio);
            SettingsChanged?.Invoke();
        }

        public void ResetSettings()
        {
            Settings = new GameSettings();
            SaveSettings();
        }

        public void SaveProgress() => Save(ProgressKey, Progress);

        public void EnsureMetaSession()
        {
            if (Meta.IsSessionActive) return;
            MetaClock = 0;
            _sessionRecords.Clear();
            LevelSession.ResetSessionChannels();
            Meta.StartSession(DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture));
            SaveMetaProgress();
        }

        public void StepMeta(ProcessedSignal signal, float dt, bool intentional = false, float? bandMin = null, float? bandMax = null)
        {
            EnsureMetaSession();
            if (!(dt > 0) || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            MetaClock += dt;
            Meta.Step(signal, MetaClock, intentional, bandMin, bandMax);
        }

        public void EmitMetaEvent(GameEvent e)
        {
            EnsureMetaSession();
            if (e.Type == GameEventType.LevelStarted && Meta.HasActiveLevel) AbortMetaLevel();
            e.Time = MetaClock;
            EventSink.Emit(e);
        }

        public SessionResult CompleteMetaLevel(int availableCollectibles)
        {
            if (!Meta.HasActiveLevel) return Meta.LastResult;
            var result = Meta.CompleteLevel(Meta.CurrentScoreMetrics(availableCollectibles), MetaClock);
            _sessionRecords.Add(result.Record);
            SaveMetaProgress();
            return result;
        }

        void AbortMetaLevel()
        {
            if (!Meta.HasActiveLevel) return;
            Meta.Emit(GameEvent.Of(GameEventType.LevelFailed, MetaClock, levelId: Meta.CurrentLevelId));
            if (Meta.LastResult != null) _sessionRecords.Add(Meta.LastResult.Record);
            SaveMetaProgress();
        }

        public void EndMetaSession()
        {
            if (Meta == null || !Meta.IsSessionActive) return;
            AbortMetaLevel();
            Meta.EndSession();
            SaveMetaProgress();
        }

        public void SaveMetaProgress()
        {
            if (!IsCapture && Meta != null) { Meta.SnapshotMissions(); Save(MetaKey, Meta.Progress); }
        }

        static T Load<T>(string key) where T : class
        {
            try
            {
                var json = PlayerPrefs.GetString(key, null);
                return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<T>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Rostok] Не удалось прочитать {key}: {e.Message}. Используются значения по умолчанию.");
                return null;
            }
        }

        static void Save<T>(string key, T value)
        {
            PlayerPrefs.SetString(key, JsonUtility.ToJson(value));
            PlayerPrefs.Save();
        }

        void OnApplicationPause(bool paused) { if (paused) { Signals?.ResetAll(); SaveMetaProgress(); } }
        void OnApplicationQuit() { SaveMetaProgress(); }
        void OnApplicationFocus(bool focus) { if (!focus) Signals?.ResetAll(); }
    }
}
