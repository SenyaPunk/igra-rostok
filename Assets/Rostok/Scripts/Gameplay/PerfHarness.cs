#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Opt-in repeatable performance scenes. Development builds only; temporary source and
    /// quality overrides never write settings or progress. Delivery loops before completion.
    /// </summary>
    [DefaultExecutionOrder(-940)]
    public sealed class PerfHarness : MonoBehaviour
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo TutorialField = typeof(TutorialController).GetField("_tutorial", Private);
        static readonly FieldInfo FlightField = typeof(TutorialController).GetField("_flight", Private);
        static readonly FieldInfo TutorialPhaseField = typeof(TutorialController).GetField("_phase", Private);
        static readonly FieldInfo MenuSettingsField = typeof(MainMenuScreen).GetField("_settingsOpen", Private);
        static readonly FieldInfo SignVisibleField = typeof(SignMenu).GetField("_visible", Private);
        static readonly FieldInfo SignPendingField = typeof(SignMenu).GetField("_pendingAction", Private);
        static readonly MethodInfo BeginLessons = typeof(TutorialController).GetMethod("BeginLessons", Private);
        static readonly MethodInfo ShowLesson = typeof(TutorialController).GetMethod("ShowLesson", Private);
        static readonly MethodInfo StartDelivery = typeof(TutorialController).GetMethod("StartDelivery", Private);

        sealed class PerfSource : ISignalSource
        {
            SignalFrame _frame;
            public string DisplayName => "Performance benchmark";
            public SignalFrame Read(float deltaTime) => _frame;
            public void ResetSignals() => _frame = SignalFrame.Rest;
            public void Set(float up, float down) => _frame = new SignalFrame(up, down);
        }

        string _scenario, _quality, _screenshot;
        float _quitAfter;
        TutorialController _controller;
        FlightModel _flight;
        readonly PerfSource _source = new PerfSource();
        ISignalSource _originalSource;
        ChannelSettings _originalChannels;
        bool _ready, _failed, _inputIsolated;
        RostokApp _app;
        MainMenuScreen _menu;
        TutorialRunner _tutorial;
        int _expectedLessonIndex;
        object _expectedPhase;
        GameSettings _isolatedSettings;
        AccessibilitySettings _isolatedAccessibility;
        bool _originalTouchMenus, _originalNavigationSuspended;
        float _originalTimeScale;
        readonly List<VisualElement> _blockedRoots = new List<VisualElement>();

        // Capture pointer events above target handlers without SetEnabled(false), so the
        // benchmark retains the normal visible menu/buttons/gauges and their normal styles.
        static void BlockPointer(EventBase evt)
        {
            evt.StopImmediatePropagation();
        }

        void BlockScenePointerInput(Scene scene, LoadSceneMode mode) => BlockPointerInput();

        void BlockPointerInput()
        {
            foreach (var document in FindObjectsByType<UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var root = document.rootVisualElement;
                if (root == null || _blockedRoots.Contains(root)) continue;
                root.RegisterCallback<ClickEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.RegisterCallback<PointerDownEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.RegisterCallback<PointerUpEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.RegisterCallback<PointerMoveEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.RegisterCallback<MouseDownEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.RegisterCallback<MouseUpEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.RegisterCallback<NavigationSubmitEvent>(BlockPointer, TrickleDown.TrickleDown);
                _blockedRoots.Add(root);
            }
        }

        void ReleasePointerInput()
        {
            foreach (var root in _blockedRoots)
            {
                root.UnregisterCallback<ClickEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.UnregisterCallback<PointerDownEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.UnregisterCallback<PointerUpEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.UnregisterCallback<PointerMoveEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.UnregisterCallback<MouseDownEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.UnregisterCallback<MouseUpEvent>(BlockPointer, TrickleDown.TrickleDown);
                root.UnregisterCallback<NavigationSubmitEvent>(BlockPointer, TrickleDown.TrickleDown);
            }
            _blockedRoots.Clear();
        }

        bool InvalidScenario(string reason)
        {
            if (!_failed)
            {
                _failed = true;
                _ready = false;
                _source.Set(0, 0);
                // Invalid diagnostics must never drift to a delivery and save progress.
                Time.timeScale = 0f;
                Debug.LogError("[RostokPerfHarness] scenario_invalid scene=" + _scenario
                    + " quality=" + _quality + " reason=" + reason);
            }
            return false;
        }

        bool ValidateScenario()
        {
            if (_failed) return false;
            if (!_app || _app.Settings != _isolatedSettings || _app.Settings.Accessibility != _isolatedAccessibility)
                return InvalidScenario("app_or_settings_replaced");
            if (_isolatedAccessibility.TouchMenus || _app.Signals.Source != _source)
                return InvalidScenario("input_override_changed");
            string expectedScene = _scenario == "menu" ? "MainMenu" : "Tutorial";
            if (SceneManager.GetActiveScene().name != expectedScene)
                return InvalidScenario("active_scene_changed");
            bool economy = _quality == "economy";
            if (_app.Graphics.ActiveQuality != (economy ? GraphicsQualityLevel.Economy : GraphicsQualityLevel.High)
                || QualitySettings.names[QualitySettings.GetQualityLevel()] != (economy ? "Economy" : "High")
                || Application.targetFrameRate != (economy ? 30 : 60))
                return InvalidScenario("quality_or_target_changed");
            if (Time.timeScale != 1f) return InvalidScenario("time_scale_changed");
            if (_app.Signals.NavigationSuspended != (_scenario != "menu"))
                return InvalidScenario("navigation_mode_changed");
            if (_scenario == "menu")
            {
                if (!_menu || !_menu.isActiveAndEnabled || !_menu.Signs || !_menu.Signs.isActiveAndEnabled)
                    return InvalidScenario("menu_disabled");
                if ((bool)MenuSettingsField.GetValue(_menu) || !(bool)SignVisibleField.GetValue(_menu.Signs)
                    || _menu.Signs.Index != 0 || (float)SignPendingField.GetValue(_menu.Signs) >= 0f)
                    return InvalidScenario("menu_overlay_selection_or_action_changed");
            }
            else
            {
                if (!_controller || !_controller.isActiveAndEnabled
                    || !Equals(TutorialPhaseField.GetValue(_controller), _expectedPhase))
                    return InvalidScenario("tutorial_phase_changed");
                if (TutorialField.GetValue(_controller) != _tutorial || _tutorial.Index != _expectedLessonIndex)
                    return InvalidScenario("lesson_changed");
                // StartDelivery is allowed to replace the flight only when this harness
                // immediately reacquires it in Update. Do not compare route coordinates.
                if (FlightField.GetValue(_controller) != _flight || _flight == null || _flight.Finished
                    || _flight.ForwardEnabled != (_scenario == "delivery"))
                    return InvalidScenario("flight_changed_or_finished");
            }
            return true;
        }

        // All gameplay Update methods have run by this point, so a pause/overlay/scene
        // disturbance is rejected in the same frame instead of contaminating later windows.
        void LateUpdate() { if (_ready) ValidateScenario(); }
        void OnApplicationFocus(bool focused) { if (_ready && !focused) InvalidScenario("application_lost_focus"); }
        void OnApplicationPause(bool paused) { if (_ready && paused) InvalidScenario("application_paused"); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            string scene = ReadOption("-rostokPerfScene", "rostok.perf.scene");
            if (string.IsNullOrEmpty(scene)) return;
            if (scene != "menu" && scene != "tutorial" && scene != "delivery")
            {
                Debug.LogError("[RostokPerfHarness] scene must be menu, tutorial or delivery");
                return;
            }
            string quality = ReadOption("-rostokPerfQuality", "rostok.perf.quality");
            if (quality != "high" && quality != "economy")
            {
                Debug.LogError("[RostokPerfHarness] quality must be high or economy");
                return;
            }
            var go = new GameObject("[RostokPerfHarness]");
            DontDestroyOnLoad(go);
            var harness = go.AddComponent<PerfHarness>();
            harness._scenario = scene;
            harness._quality = quality;
            harness._screenshot = ReadOption("-rostokPerfShot", "rostok_perf_shot")
                ?? ReadOption("-rostokPerfScreenshot", "rostok.perf.screenshot");
            float.TryParse(ReadOption("-rostokPerfQuitAfter", "rostok.perf.quitAfter"),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                out harness._quitAfter);
            PerformanceTelemetry.Scenario = scene;
        }

        static string ReadOption(string commandLine, string intentExtra)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, commandLine);
            if (index >= 0 && index + 1 < args.Length) return args[index + 1];
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                    return intent.Call<string>("getStringExtra", intentExtra);
            }
            catch (Exception e) { Debug.LogWarning("[RostokPerfHarness] intent unavailable: " + e.Message); }
#endif
            return null;
        }

        IEnumerator Start()
        {
            // Scene objects may not have called Start yet. Acquire the app before frame one
            // so the automatic quality probe is suppressed throughout this diagnostic run.
            var app = _app = RostokApp.Instance;
            _isolatedSettings = app.Settings;
            _isolatedAccessibility = app.Settings.Accessibility;
            _originalTouchMenus = _isolatedAccessibility.TouchMenus;
            _originalNavigationSuspended = app.Signals.NavigationSuspended;
            _originalTimeScale = Time.timeScale;
            // Harness Start runs before the scene UI Start methods. This temporary flag
            // blocks world-space SignMenu.Tap; it is restored without SaveSettings.
            _isolatedAccessibility.TouchMenus = false;
            _inputIsolated = true;
            SceneManager.sceneLoaded += BlockScenePointerInput;
            BlockPointerInput();
            if (_quitAfter > 0) StartCoroutine(QuitAfter(_quitAfter));
            app.Graphics.SetDiagnosticOverride(_quality == "economy" ? GraphicsQualityLevel.Economy : GraphicsQualityLevel.High);
            _originalSource = app.Signals.Source;
            _originalChannels = app.Signals.Processor.Settings.Clone();
            app.Signals.Processor.Settings = new ChannelSettings();
            app.Signals.UseSource(_source);
            string target = _scenario == "menu" ? "MainMenu" : "Tutorial";
            if (SceneManager.GetActiveScene().name != target) SceneManager.LoadScene(target);
            yield return null;
            yield return null;
            BlockPointerInput();
            if (MenuSettingsField == null || SignVisibleField == null || SignPendingField == null
                || TutorialField == null || FlightField == null || TutorialPhaseField == null)
            {
                InvalidScenario("reflection_contract_missing");
                yield break;
            }
            if (_scenario != "menu")
            {
                _controller = FindFirstObjectByType<TutorialController>();
                if (!_controller || BeginLessons == null || ShowLesson == null || StartDelivery == null)
                {
                    Debug.LogError("[RostokPerfHarness] Tutorial runtime references unavailable");
                    yield break;
                }
                BeginLessons.Invoke(_controller, null);
                if (_scenario == "delivery")
                {
                    var tutorial = (TutorialRunner)TutorialField.GetValue(_controller);
                    while (tutorial.Current != null && tutorial.Current.Kind != LessonKind.Deliver)
                        tutorial.Advance(_controller.StationY);
                    if (tutorial.Current == null) { Debug.LogError("[RostokPerfHarness] delivery lesson missing"); yield break; }
                    ShowLesson.Invoke(_controller, null);
                }
                _flight = (FlightModel)FlightField.GetValue(_controller);
                _tutorial = (TutorialRunner)TutorialField.GetValue(_controller);
                _expectedLessonIndex = _tutorial.Index;
                _expectedPhase = TutorialPhaseField.GetValue(_controller);
            }
            else _menu = FindFirstObjectByType<MainMenuScreen>();
            // Android can recreate the surface/focus while settling landscape startup.
            // Do not publish ready until this transient phase has finished.
            yield return new WaitForSecondsRealtime(2);
            if (!Application.isFocused) { InvalidScenario("application_not_focused_at_ready"); yield break; }
            if (!ValidateScenario()) yield break;
            _ready = true;
            Debug.Log("[RostokPerfHarness] ready scene=" + _scenario + " quality=" + _quality
                + " input_isolated=true;scenario_invariants=per_frame;harness_prefs_untouched=true;delivery_loops_before_finish;measure_after_10s_warmup_if_screenshot_enabled");
            if (!string.IsNullOrEmpty(_screenshot))
            {
                yield return new WaitForSecondsRealtime(8);
                if (_failed) yield break;
                string path = _screenshot;
#if UNITY_ANDROID && !UNITY_EDITOR
                // Android option is a basename, keeping diagnostic files in the app's directory.
                path = Path.Combine(Application.persistentDataPath, Path.GetFileName(path));
#endif
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                PerformanceTelemetry.ExcludeScreenshot();
                ScreenCapture.CaptureScreenshot(path);
                Debug.Log("[RostokPerfHarness] screenshot_requested=" + path + ";exclude_this_frame_from_external_measurements");
                yield return new WaitForSecondsRealtime(2);
                Debug.Log("[RostokPerfHarness] screenshot_saved=" + File.Exists(path) + " path=" + path);
            }
        }

        IEnumerator QuitAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[RostokPerfHarness] timed_exit=true");
            Application.Quit(0);
        }

        void Update()
        {
            if (!_ready || !ValidateScenario() || _scenario != "delivery") return;
            // Restart before Delivered can save real progress. Geometry, particles, the actual
            // flight controller and steering remain active during every measured traversal.
            if (_flight.X >= _flight.Route.Length - 1)
            {
                StartDelivery.Invoke(_controller, null);
                _flight = (FlightModel)FlightField.GetValue(_controller);
            }
            float ahead = Mathf.Min(_flight.Route.Length, _flight.X + .55f);
            float difference = _flight.Route.CenterAt(ahead) - _flight.Y;
            if (Mathf.Abs(difference) < .07f) { _source.Set(0, 0); return; }
            float speed = Mathf.Clamp(Mathf.Abs(difference) * 3, .18f, 1.4f);
            float amplitude = Mathf.Clamp01(.1f + speed / _flight.Profile.VerticalSpeed * .9f);
            _source.Set(difference > 0 ? amplitude : 0, difference < 0 ? amplitude : 0);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= BlockScenePointerInput;
            ReleasePointerInput();
            // Restore the captured object even during application teardown; never access
            // RostokApp.Instance here, since that could create a new app while quitting.
            if (_inputIsolated) _isolatedAccessibility.TouchMenus = _originalTouchMenus;
            if (_failed) Time.timeScale = _originalTimeScale;
            PerformanceTelemetry.Scenario = "interactive";
            if (!_app) return;
            if (_app.Graphics) _app.Graphics.ClearDiagnosticOverride();
            if (_app.Signals)
            {
                if (_originalChannels != null && _app.Signals.Processor != null)
                    _app.Signals.Processor.Settings = _originalChannels;
                if (_originalSource != null) _app.Signals.UseSource(_originalSource);
                _app.Signals.NavigationSuspended = _originalNavigationSuspended;
            }
        }
    }
}
#endif
