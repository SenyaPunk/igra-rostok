using System;
using Rostok.Core;
using Rostok.Core.Meta;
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
            Progress = Load<PlayerProgress>(ProgressKey) ?? new PlayerProgress();

            Signals = gameObject.AddComponent<SignalHub>();
            Signals.Configure(Settings);
            Audio = gameObject.AddComponent<AudioService>();
            Audio.Apply(Settings.Audio);
        }

        public void SaveSettings()
        {
            Settings.Sanitize();
            Save(SettingsKey, Settings);
            Signals.Configure(Settings);
            Audio.Apply(Settings.Audio);
            SettingsChanged?.Invoke();
        }

        public void ResetSettings()
        {
            Settings = new GameSettings();
            SaveSettings();
        }

        public void SaveProgress() => Save(ProgressKey, Progress);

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

        void OnApplicationPause(bool paused) { if (paused) Signals?.ResetAll(); }
        void OnApplicationFocus(bool focus) { if (!focus) Signals?.ResetAll(); }
    }
}
