using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Gameplay.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rostok.Runtime
{
    [DefaultExecutionOrder(-950)]
    public sealed class RostokHostBridge : MonoBehaviour
    {
        public HostCommand Command { get; private set; }
        public bool Active => Command != null;
        public TrainingMetrics Metrics { get; } = new TrainingMetrics();
        readonly HashSet<string> _lessons = new HashSet<string>();
        readonly HashSet<string> _levels = new HashSet<string>();
        HostEmgSource _emg;
        HostPatternSource _pattern;
        bool _routePending, _returned;
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaClass _bus;
        AndroidJavaObject Activity { get { using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"); return player.GetStatic<AndroidJavaObject>("currentActivity"); } }
#elif UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern IntPtr RostokTakeCommand();
        [DllImport("__Internal")] static extern void RostokFreeString(IntPtr text);
        [return: MarshalAs(UnmanagedType.I1)]
        [DllImport("__Internal")] static extern bool RostokPoll(int pattern, out double a, out double b, out long seq, out double timeMs, out double ageMs);
        [DllImport("__Internal")] static extern void RostokReturnResult(string json);
#endif
        public void Initialize()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _bus = new AndroidJavaClass("com.goida.rostok.RostokSignalBus");
#endif
            PollCommand();
        }
        void PollCommand()
        {
            string json = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            using var activity = Activity;
            json = _bus.CallStatic<string>("takeCommand", activity);
#elif UNITY_IOS && !UNITY_EDITOR
            var ptr = RostokTakeCommand();
            if (ptr != IntPtr.Zero) { json = Marshal.PtrToStringAnsi(ptr); RostokFreeString(ptr); }
#endif
            if (!string.IsNullOrEmpty(json)) Receive(json);
        }
        // Also callable once by an embedding host through the managed bridge.
        public void Receive(string json)
        {
            if (!HostCommand.TryParse(json, out var command)) { Debug.LogWarning("[RostokHost] Invalid command; ignored."); return; }
            RostokApp.Instance.EndMetaSession();
            LevelSession.ResetSessionChannels();
            Command = command; _returned = false;
            Metrics.Reset();
            _lessons.Clear(); _levels.Clear();
            _emg = new HostEmgSource(); _pattern = new HostPatternSource();
            command.Apply(RostokApp.Instance.Settings);
            RostokApp.Instance.SaveSettings();
            ApplySource();
            _routePending = true;
            Debug.Log("[RostokHost] command applied: " + JsonUtility.ToJson(command));
        }
        public void ApplySource()
        {
            if (!Active) return;
            _pattern.AllowAction3 = RostokApp.Instance.Settings.HasAction3;
            var app = RostokApp.Instance;
            if (app.Settings.Source == SignalSourceKind.HostEmg) app.Signals.UseSource(_emg);
            else if (app.Settings.Source == SignalSourceKind.HostPattern) app.Signals.UseSource(_pattern);
        }
        void Update()
        {
            PollCommand();
            if (!Active) return;
            if (_routePending)
            {
                _routePending = false;
                string scene = ResolveScene(Command);
                if (scene == LevelSession.SceneName && LevelProgress.IndexOf(Command.level) >= 0)
                {
                    LevelSession.SelectedId = Command.level;
                    LevelSession.ShowSelection = false;
                }
                else if (scene == LevelSession.SceneName) LevelSession.ShowSelection = true;
                if (Application.CanStreamedLevelBeLoaded(scene)) SceneManager.LoadScene(scene);
                else Debug.LogWarning("[RostokHost] Requested level is not included: " + scene);
            }
            double a = 0, b = 0, time = 0, ageMs = 0; long seq = 0;
            bool pattern = RostokApp.Instance.Settings.Source == SignalSourceKind.HostPattern;
#if UNITY_ANDROID && !UNITY_EDITOR
            var sample = _bus.CallStatic<double[]>("poll", pattern);
            if (sample != null && sample.Length == 5) { a = sample[0]; b = sample[1]; seq = (long)sample[2]; time = sample[3]; ageMs = sample[4]; }
#elif UNITY_IOS && !UNITY_EDITOR
            RostokPoll(pattern ? 1 : 0, out a, out b, out seq, out time, out ageMs);
#endif
            if (seq > 0)
            {
                if (pattern) _pattern.Push((int)a, (float)b, seq, time, (float)(ageMs / 1000.0));
                else _emg.Push((int)a, (int)b, seq, time, (float)(ageMs / 1000.0));
            }
        }
        public static string ResolveScene(HostCommand command)
        {
            if (command == null) return "MainMenu";
            if (LevelProgress.IndexOf(command.level) >= 0) return LevelSession.SceneName;
            if (!string.IsNullOrEmpty(command.level)) return command.level == "tutorial" ? "Tutorial" : command.level;
            return string.IsNullOrEmpty(command.lesson) ? "MainMenu" : "Tutorial";
        }

        public void CompleteLesson(string id) { if (Active) _lessons.Add(id); }
        public void CompleteLevel(string id) { if (Active) _levels.Add(id); }
        public bool ReturnToHost()
        {
            if (!Active) return false;
            if (_returned) return true;
            _returned = true;
            var app = RostokApp.Instance;
            Time.timeScale = 1f;
            string result = HostResult.Build(app.Settings, Metrics, _lessons, _levels).ToJson();
            Debug.Log("[RostokHost] result: " + result);
#if UNITY_ANDROID && !UNITY_EDITOR
            using var activity = Activity;
            _bus.CallStatic("returnResult", activity, result);
#elif UNITY_IOS && !UNITY_EDITOR
            RostokReturnResult(result);
#endif
            return true;
        }
        void OnDestroy()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _bus?.Dispose();
#endif
        }
    }
}
