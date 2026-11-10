using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Reflection;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Opt-in acceptance run. Drives the actual signal processor, navigator and flight model;
    /// reflection only observes lesson state and never completes or teleports a lesson.
    /// </summary>
    [DefaultExecutionOrder(-950)]
    public sealed partial class DebugCapture : MonoBehaviour
    {
        const string CaptureArgument = "-rostokCapture";
        const string SettingsKey = "rostok.settings.v1";
        const string ProgressKey = "rostok.progress.v1";
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        sealed class CaptureSignalSource : ISignalSource
        {
            SignalFrame _value;
            public string DisplayName => "Deterministic screenshot scenario";
            public SignalFrame Read(float deltaTime) => _value;
            public void ResetSignals() => _value = SignalFrame.Rest;
            public void Set(float up, float down) => _value = new SignalFrame(up, down);
        }

        [Serializable]
        sealed class Shot
        {
            public string file, scene, phase, lesson, source, sourceSetting;
            public string level, levelMode;
            public float simulationSeconds, anchorProgress;
            public bool anchored, levelCompleted;
            public int gatesOpened, flowersWatered, commandsCompleted, missingMaterials, missingScripts;
            public string captionTitle, captionText, captionHint, expectedHint;
            public string notebookTitle, notebookSelectedLabel, notebookSelectedNote, notebookSelectedValue;
            public int lessonIndex = -1, notebookSelectedIndex = -1;
            public float lessonElapsed, targetY, targetStartSeparation;
            public bool topScrimOnRoot, topScrimFullWidth;
            public Rect topScrimBounds, rootPanelBounds;
            public Vector3 cameraPosition;
            public string calibrationPhase;
            public float calibrationRest1, calibrationRest2, calibrationMaximum1, calibrationMaximum2;
            public bool tutorialHintVisible, captionHintVisible;
            public bool notebookSelectionFullyVisible, notebookHintOverlap;
            public Rect notebookSelectedBounds, notebookViewportBounds, notebookHintBounds;
            public int width, height, patternPackets, seeds;
            public float seconds, x, y, channel1, channel2;
            public float previewHalfHeight, previewExpectedSpeed, previewMeasuredSpeed;
            public Vector3 robotPosition, shoulderPosition, innerFingerPosition, outerFingerPosition;
            public Vector3 podAxis, shoulderAxis, fingerAxis, wristAxis, payloadPosition;
            public float reachWeight, celebrateTime, shoulderAimDeg;
            public Quaternion shoulderRotation, innerFingerRotation, outerFingerRotation, podRotation;
            public bool touchUi, safeUiBoundsPassed, pauseCaptionOverlap, gaugeTextOverlap;
            public bool gameplayHudChecked, gameplayHudPassed;
            public Rect safeScreenPixels, safePanelBounds;
            public List<UiBounds> uiBounds = new List<UiBounds>();
            public List<string> uiBoundsIssues = new List<string>();
        }

        [Serializable]
        sealed class UiBounds
        {
            public string element, text, ancestors;
            public Rect panelBounds, fullPanelBounds;
            public bool insideSafe, clipped, gaugePart, gaugeTube;
        }

        [Serializable]
        sealed class Performance
        {
            public string scene = "Tutorial", lesson = "deliver";
            public string method = "1s warmup, 6s delivery; frame deltas exclude screenshot work; ProfilerRecorder previous-frame Render counters";
            public int width, height, frames, counterFrames, targetFrameRate, vSyncCount;
            public bool developmentBuild, trianglesCounterValid, drawCallsCounterValid;
            public double seconds, averageFps, minimumFps, maximumFrameMs, averageTriangles, averageDrawCalls;
            public long maximumTriangles, maximumDrawCalls;
            public string[] availableRenderCounters;
        }

        [Serializable]
        sealed class Manifest
        {
            public string status = "running";
            public string error;
            public Performance deliveryPerformance;
            public List<Shot> screenshots = new List<Shot>();
        }

        bool _contractOnly;
        bool _corridorOnly;
        bool _controlTermsOnly, _capturePattern, _sproutsOnly, _difficultyChoiceOnly;
        string _folder, _savedSettings, _savedProgress;
        bool _hadSettings, _hadProgress, _restored;
        bool _selectedSourceMode;
        float _intentUp, _intentDown;
        int _actionNumber;
        string _action = "startup";
        float _started;
        ProfilerRecorder _trianglesRecorder, _drawCallsRecorder;
        Performance _performance;
        double _perfSeconds, _perfMaxDelta, _perfTriangles, _perfDrawCalls;
        bool _perfFinished;
        readonly CaptureSignalSource _source = new CaptureSignalSource();
        readonly Manifest _manifest = new Manifest();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, CaptureArgument);
            if (index < 0) return;
            if (index + 1 >= args.Length)
            {
                Debug.LogError("[RostokCapture] Missing output folder after " + CaptureArgument);
                Application.Quit(2);
                return;
            }
            UiRoot.ForceTouch = Array.IndexOf(args, "-rostokTouchUi") >= 0;
            int insetsIndex = Array.IndexOf(args, "-rostokSafeInsets");
            if (insetsIndex >= 0)
            {
                if (insetsIndex + 1 >= args.Length || !TryInsets(args[insetsIndex + 1], out var insets))
                {
                    Debug.LogError("[RostokCapture] -rostokSafeInsets requires four nonnegative pixel values: left,top,right,bottom.");
                    Application.Quit(2);
                    return;
                }
                UiRoot.SafeInsetsOverride = insets;
            }
            var go = new GameObject("[RostokCapture]");
            DontDestroyOnLoad(go);
            var capture = go.AddComponent<DebugCapture>();
            capture._rcOnly = Array.IndexOf(args, "-rostokRc") >= 0;
            capture._flowOnly = Array.IndexOf(args, "-rostokTutorialFlow") >= 0;
            capture._notebookOnly = Array.IndexOf(args, "-rostokNotebookCapture") >= 0;
            capture._corridorOnly = Array.IndexOf(args, "-rostokCorridorReveal") >= 0;
            capture._difficultyChoiceOnly = Array.IndexOf(args, "-rostokDifficultyChoice") >= 0;
            capture._contractOnly = Array.IndexOf(args, "-rostokContract") >= 0;
            capture._controlTermsOnly = Array.IndexOf(args, "-rostokControlTerms") >= 0;
            capture._capturePattern = Array.IndexOf(args, "-rostokPattern") >= 0;
            capture._sproutsOnly = Array.IndexOf(args, "-rostokSprouts") >= 0;
            capture._signsOnly = Array.IndexOf(args, "-rostokSigns") >= 0;
            capture._signLayoutsOnly = Array.IndexOf(args, "-rostokSignLayouts") >= 0;
            capture._animationsOnly = Array.IndexOf(args, "-rostokAnimations") >= 0;
            capture._folder = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(capture._folder);
            capture.BackupRcPreferences();
            capture.BackupPreferences();
            Application.quitting += capture.RestorePreferences;
        }

        static bool TryInsets(string text, out Vector4 insets)
        {
            insets = Vector4.zero;
            var parts = text.Split(',');
            if (parts.Length != 4) return false;
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    || float.IsNaN(value) || float.IsInfinity(value) || value < 0f) return false;
                insets[i] = value;
            }
            return true;
        }

        void BackupPreferences()
        {
            _hadSettings = PlayerPrefs.HasKey(SettingsKey);
            _hadProgress = PlayerPrefs.HasKey(ProgressKey);
            _savedSettings = PlayerPrefs.GetString(SettingsKey, "");
            _savedProgress = PlayerPrefs.GetString(ProgressKey, "");
            // Capture runs begin from the same first-launch state. Restore the player's state on exit.
            PlayerPrefs.DeleteKey(SettingsKey);
            PlayerPrefs.DeleteKey(ProgressKey);
            PlayerPrefs.Save();
        }

        void RestorePreferences()
        {
            if (_restored) return;
            _restored = true;
            RestoreRcPreferences();
            if (_hadSettings) PlayerPrefs.SetString(SettingsKey, _savedSettings); else PlayerPrefs.DeleteKey(SettingsKey);
            if (_hadProgress) PlayerPrefs.SetString(ProgressKey, _savedProgress); else PlayerPrefs.DeleteKey(ProgressKey);
            PlayerPrefs.Save();
        }

        IEnumerator Start()
        {
            _started = Time.realtimeSinceStartup;
            // Manually unwind nested enumerators so an acceptance failure is reported and exits nonzero.
            var stack = new Stack<IEnumerator>();
            stack.Push(_rcOnly ? RunRc() : _contractOnly ? RunContract() : _corridorOnly ? RunCorridorReveal() : _flowOnly ? RunTutorialFlow() : _notebookOnly ? RunNotebook() : _sproutsOnly ? CaptureSproutPaging() : (_controlTermsOnly || _difficultyChoiceOnly) ? RunControlTerms() : _signsOnly ? RunSigns() : _signLayoutsOnly ? RunSignLayouts() : _animationsOnly ? RunAnimations() : Run());
            while (stack.Count > 0)
            {
                object next = null;
                bool advanced = false;
                Exception failure = null;
                try
                {
                    advanced = stack.Peek().MoveNext();
                    if (advanced) next = stack.Peek().Current;
                }
                catch (Exception e) { failure = e; }
                if (failure != null)
                {
                    _manifest.status = "failed";
                    _manifest.error = failure.ToString();
                    WriteManifest();
                    Debug.LogError("[RostokCapture] " + failure);
                    RestorePreferences();
                    Application.Quit(2);
                    yield break;
                }
                if (!advanced) { stack.Pop(); continue; }
                if (next is IEnumerator nested) stack.Push(nested);
                else yield return next;
            }
            _manifest.status = "passed";
            WriteManifest();
            Debug.Log("[RostokCapture] PASS: " + _manifest.screenshots.Count + " screenshots at " + _folder);
            RestorePreferences();
            Application.Quit(0);
        }

        void Update()
        {
            // Saving an ordinary setting reconfigures SignalHub. Keep the scripted source active
            // until the scenario intentionally selects the real PatternStreamSource in the notebook.
            if (_folder == null) return;
            if (!_selectedSourceMode) AttachSource();
            ApplyIntent();
            ApplyAnimationRig();
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            AttachSource();
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Capture("01_menu");

            SetIntent(0.7f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Navigator.HoldProgress >= 0.60f, 5f, "menu hold 60%");
            yield return Capture("02_menu_hold", CancelHold);
            yield return new WaitForSecondsRealtime(0.3f);

            // Main menu -> Settings -> Control, entirely through short/held channel signals.
            yield return Tap(false);
            yield return Tap(false);
            yield return new WaitForSecondsRealtime(0.65f);
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu && menu.Signs.Index == 2, "The menu did not select Settings.");
            yield return Capture("03_menu_next");
            yield return Confirm();
            Require(Read<bool>(menu, "_settingsOpen"), "Settings notebook did not open.");
            yield return Capture("04_settings");
            yield return Confirm();
            yield return Tap(false); // Threshold 1.
            yield return Confirm(); // Enter parameter editing.
            yield return Tap(true); // Increase the real threshold by one percent.
            Require(SettingsList(menu).Editing && SettingsList(menu).Index == 1, "Threshold editing is not active.");
            SetIntent(0.42f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Navigator.HoldProgress >= 0.40f, 5f, "threshold bookmark progress");
            yield return Capture("05_settings_edit", CancelHold);
            yield return Confirm(); // Leave editing.
            yield return Tap(true); // Source row 0.
            yield return SettingsCopyScreenshots(menu);
            // An upward notebook tap wraps Control to Back, then Sections to Close.
            yield return Tap(true);
            yield return Confirm();
            yield return Tap(true);
            yield return Confirm();
            yield return Tap(true);
            yield return Tap(true);
            yield return Confirm();
            yield return FirstRunCalibration(menu);
            yield return Until(() => SceneManager.GetActiveScene().name == "Tutorial", 12f, "Tutorial scene");
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Capture("06_tutorial_intro");
            if (UiRoot.ForceTouch)
            {
                var pauseController = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
                SubmitPauseButton();
                yield return Until(() => Read<object>(pauseController, "_phase").ToString() == "Paused", 3f, "touch Pause button callback");
                BlurPauseButton();
                yield return new WaitForSecondsRealtime(0.3f);
                yield return Capture("06b_pause");
                SubmitPauseButton();
                yield return Until(() => Read<object>(pauseController, "_phase").ToString() == "Intro", 3f, "touch Pause resume callback");
                BlurPauseButton();
                yield return new WaitForSecondsRealtime(0.2f);
            }
            yield return Confirm();

            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            if (!controller) throw new InvalidOperationException("TutorialController is missing from Tutorial scene.");
            var tutorial = Read<TutorialRunner>(controller, "_tutorial");
            bool targetStartShot = false, downTargetShot = false, bandGestureShot = false;
            bool upShot = false, bandShot = false, bothShot = false, deliveryShot = false, bloomShot = false;
            bool exploreHintShot = false, bandHintShot = false, bothHintShot = false;
            int lastLesson = -2;
            string lastPhase = null;
            float lessonStarted = Time.unscaledTime, phaseStarted = Time.unscaledTime;
            float deadline = Time.realtimeSinceStartup + 150f;
            while (Time.realtimeSinceStartup < deadline)
            {
                AttachSource();
                var flight = Read<FlightModel>(controller, "_flight");
                string phase = Read<object>(controller, "_phase").ToString();
                if (phase != lastPhase)
                {
                    Debug.Log("[RostokCapture] phase=" + phase + " lesson=" + tutorial.Index);
                    phaseStarted = Time.unscaledTime;
                    lastPhase = phase;
                }
                if (tutorial.Index != lastLesson)
                {
                    lastLesson = tutorial.Index;
                    lessonStarted = Time.unscaledTime;
                    Debug.Log("[RostokCapture] lesson=" + tutorial.Current?.Id);
                }
                float elapsed = Time.unscaledTime - lessonStarted;
                if (phase == "Lesson")
                {
                    switch (tutorial.Current.Kind)
                    {
                        case LessonKind.Explore:
                            if (!exploreHintShot)
                            {
                                SetIntent(0f, 0f);
                                if (tutorial.HintVisible)
                                {
                                    yield return CaptureLessonHint("06c_hint_explore", controller, tutorial);
                                    exploreHintShot = true;
                                    lessonStarted = Time.unscaledTime;
                                }
                                break;
                            }
                            if (elapsed < 0.55f) SetIntent(0.7f, 0f);
                            else if (elapsed < 0.85f) SetIntent(0f, 0f);
                            else if (elapsed < 1.4f) SetIntent(0f, 0.7f);
                            else SetIntent(0f, 0f);
                            break;
                        case LessonKind.ReachHeight:
                            if ((!targetStartShot && tutorial.Current.Id == "up") || (!downTargetShot && tutorial.Current.Id == "down"))
                            {
                                Require(Mathf.Abs(tutorial.TargetY - flight.Y) >= TutorialRunner.MinimumTargetSeparation - .01f,
                                    "Height goal starts too close to the robot.");
                                string goalShot = tutorial.Current.Id == "up" ? "07a_target_start" : "07b_target_down_start";
                                if (tutorial.Current.Id == "up") targetStartShot = true; else downTargetShot = true;
                                yield return Capture(goalShot);
                            }
                            SteerTo(flight, tutorial.TargetY, 1.2f);
                            if (tutorial.Current.Id == "up" && !upShot && Mathf.Abs(flight.Y - tutorial.TargetY) < 0.40f)
                            {
                                upShot = true;
                                yield return Capture("07_lesson_up");
                            }
                            break;
                        case LessonKind.HoldRest:
                            SetIntent(0f, 0f);
                            break;
                        case LessonKind.HoldBand:
                            if (UiRoot.ForceTouch && !bandGestureShot && elapsed > .45f)
                            {
                                bandGestureShot = true;
                                yield return Capture("08a_touch_slide");
                            }
                            if (!bandHintShot)
                            {
                                SetIntent(0f, 0f);
                                if (tutorial.HintVisible)
                                {
                                    yield return CaptureLessonHint("08b_hint_band", controller, tutorial);
                                    bandHintShot = true;
                                    lessonStarted = Time.unscaledTime;
                                }
                                break;
                            }
                            SetIntent(0.42f, 0f);
                            if (!bandShot && elapsed > 0.55f)
                            {
                                bandShot = true;
                                yield return Capture("08_lesson_band");
                            }
                            break;
                        case LessonKind.Grip:
                            if (!bothHintShot)
                            {
                                SetIntent(0f, 0f);
                                if (tutorial.HintVisible)
                                {
                                    yield return CaptureLessonHint("09b_hint_both", controller, tutorial);
                                    bothHintShot = true;
                                    lessonStarted = Time.unscaledTime;
                                }
                                break;
                            }
                            PilotTutorialGrip(tutorial, elapsed);
                            if (!bothShot && tutorial.GripActive && tutorial.GripProgress > .15f)
                            {
                                bothShot = true;
                                yield return Capture("09_seed_grip");
                            }
                            break;
                        case LessonKind.Deliver:
                            if (_performance == null) StartPerformance();
                            if (!_perfFinished && elapsed >= 1f) SamplePerformance();
                            SteerTo(flight, flight.Route.CenterAt(Mathf.Min(flight.Route.Length, flight.X + 0.55f)), 1.4f);
                            if (!deliveryShot && _perfFinished && flight.X > 7.8f && Read<int>(controller, "_storedTrainingSeeds") > 0)
                            {
                                deliveryShot = true;
                                yield return Capture("10_delivery_flight");
                            }
                            break;
                    }
                }
                else
                {
                    SetIntent(0f, 0f);
                    if (phase == "LessonDone" && tutorial.Current.Kind == LessonKind.Deliver && !bloomShot
                        && Time.unscaledTime - phaseStarted > 1.65f)
                    {
                        bloomShot = true;
                        yield return Capture("11_bloom");
                    }
                    if (phase == "Results")
                    {
                        if (!upShot || !bandShot || !bothShot || !deliveryShot || !bloomShot
                            || !exploreHintShot || !bandHintShot || !bothHintShot)
                            throw new InvalidOperationException("One or more tutorial capture checkpoints were skipped.");
                        Require(_perfFinished && _performance.frames > 30, "Delivery performance window was not captured.");
                        yield return new WaitForSecondsRealtime(0.4f);
                        yield return Capture("12_results");
                        yield return Confirm();
                        yield return Until(() => Read<object>(controller, "_phase").ToString() == "Difficulty", 8f, "difficulty choices");
                        yield return new WaitForSecondsRealtime(1.4f);
                        yield return Capture("13_difficulty");
                        yield return RigCloseups(controller);
                        yield return PatternScreenshots();
                        yield return AboutScreenshots();
                        yield return CalibrationEdgeScreenshots();
                        Require(_manifest.screenshots.Count >= 16, "The acceptance run did not produce every requested frame.");
                        yield break;
                    }
                }
                yield return null;
            }
            throw new TimeoutException("Tutorial signal scenario did not reach Results within 150 seconds.");
        }

        // These probes navigate the same shipped notebook callbacks as the base scenario.
        // They finish at Control/source row 0, preserving the original 22-frame route.
        IEnumerator SettingsCopyScreenshots(MainMenuScreen menu)
        {
            Require(SettingsList(menu).Index == 0 && !SettingsList(menu).Editing,
                "Copy probes must start at the Control signal-source row.");
            for (int i = 0; i < 5; i++) yield return Tap(false);
            Require(SettingsList(menu).Index == 5
                && SettingsList(menu).Items[5].Label.text == "Задержка срабатывания", "Activation delay row was not selected.");
            yield return CaptureNotebook("04b_activation_delay", menu);
            yield return Tap(false);
            yield return CaptureNotebook("04c_hold_to_select", menu);
            yield return Tap(false);
            yield return Tap(false);
            yield return CaptureNotebook("04i_calibration_entry", menu);
            yield return Tap(false);
            Require(SettingsList(menu).Index == SettingsList(menu).Items.Count - 1, "Control bottom row was not selected.");
            yield return CaptureNotebook("04d_control_bottom", menu);
            yield return Confirm(); // Back to Sections / Control.

            yield return Tap(false);
            yield return Confirm(); // Training.
            yield return CaptureNotebook("04e_training_settings", menu);
            yield return Tap(true); // First row wraps to Back.
            yield return Confirm();
            yield return Tap(false);
            yield return Confirm(); // Sound.
            yield return CaptureNotebook("04f_sound_settings", menu);
            yield return Tap(true);
            yield return Confirm();
            yield return Tap(false);
            yield return Confirm(); // Accessibility.
            yield return CaptureNotebook("04g_comfort_settings", menu);
            yield return Tap(true);
            yield return CaptureNotebook("04h_comfort_bottom", menu);
            yield return Confirm();
            for (int i = 0; i < 3; i++) yield return Tap(true);
            yield return Confirm(); // Control/source row 0 again.
            Require(SettingsList(menu).Index == 0 && !SettingsList(menu).Editing,
                "Copy probes did not restore Control/source row 0.");
        }

        IEnumerator CaptureNotebook(string name, MainMenuScreen menu)
        {
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.25f); // Allow scheduled ScrollTo and layout to settle.
            Require(!SettingsList(menu).Editing, "Notebook copy capture unexpectedly edits a setting.");
            yield return Capture(name);
            var shot = _manifest.screenshots[_manifest.screenshots.Count - 1];
            Require(shot.notebookSelectedIndex >= 0 && shot.notebookSelectionFullyVisible,
                "Selected notebook row is clipped in " + name);
            Require(!shot.notebookHintOverlap, "Selected notebook row overlaps its bottom instruction in " + name);
        }

        IEnumerator CaptureLessonHint(string name, TutorialController controller, TutorialRunner tutorial)
        {
            var ui = UnityEngine.Object.FindFirstObjectByType<UiRoot>();
            string expected = ui.TouchInput && !string.IsNullOrEmpty(tutorial.Current.TouchHint)
                ? tutorial.Current.TouchHint : tutorial.Current.Hint;
            var hint = ui.Safe.Q<Label>(className: "caption__hint");
            yield return Until(() => tutorial.HintVisible && IsVisible(hint) && hint.text == expected,
                2f, "naturally delayed lesson hint " + tutorial.Current.Id);
            Require(Read<float>(controller, "_lessonClock") >= TutorialRunner.HintDelay,
                "Lesson hint appeared before its real inactivity delay.");
            yield return new WaitForSecondsRealtime(.15f);
            yield return Capture(name);
            var shot = _manifest.screenshots[_manifest.screenshots.Count - 1];
            Require(shot.captionHintVisible && shot.captionHint == expected,
                "Rendered caption does not contain the expected input-specific hint in " + name);
        }

        static bool IsVisible(VisualElement element)
        {
            if (element == null || element.panel == null) return false;
            for (var current = element; current != null; current = current.parent)
                if (current.resolvedStyle.display == DisplayStyle.None || current.resolvedStyle.visibility != Visibility.Visible
                    || current.resolvedStyle.opacity <= .01f) return false;
            return element.worldBound.width > 0f && element.worldBound.height > 0f;
        }

        static void SubmitPauseButton()
        {
            var ui = UnityEngine.Object.FindFirstObjectByType<UiRoot>();
            var button = ui.Safe.Q<Button>(className: "pause-button");
            Require(button != null, "Touch UI did not create its Pause button.");
            // Dispatch the standard UI Toolkit submit event: exercise the shipped Button callback.
            button.Focus();
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }
        }

        static void BlurPauseButton()
        {
            var ui = UnityEngine.Object.FindFirstObjectByType<UiRoot>();
            ui.Safe.Q<Button>(className: "pause-button")?.Blur();
        }

        void StartPerformance()
        {
            _trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
            _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var available = new List<string>();
            foreach (var handle in handles)
            {
                var desc = ProfilerRecorderHandle.GetDescription(handle);
                if (desc.Category == ProfilerCategory.Render) available.Add(desc.Name);
            }
            _performance = new Performance
            {
                width = Screen.width, height = Screen.height, targetFrameRate = Application.targetFrameRate,
                vSyncCount = QualitySettings.vSyncCount, developmentBuild = Debug.isDebugBuild,
                trianglesCounterValid = _trianglesRecorder.Valid, drawCallsCounterValid = _drawCallsRecorder.Valid,
                availableRenderCounters = available.ToArray()
            };
            _manifest.deliveryPerformance = _performance;
            Debug.Log("[RostokCapture] delivery performance warmup; triangles=" + _trianglesRecorder.Valid
                + " drawCalls=" + _drawCallsRecorder.Valid + " cap=" + Application.targetFrameRate);
        }

        void SamplePerformance()
        {
            // No screenshot, disk write, reflection scan or log output occurs during this window.
            double dt = Time.unscaledDeltaTime;
            if (dt <= 0) return;
            _perfSeconds += dt;
            _perfMaxDelta = Math.Max(_perfMaxDelta, dt);
            _performance.frames++;
            if (_trianglesRecorder.Valid && _drawCallsRecorder.Valid)
            {
                long triangles = _trianglesRecorder.LastValue, calls = _drawCallsRecorder.LastValue;
                if (triangles > 0 && calls > 0)
                {
                    _performance.counterFrames++;
                    _perfTriangles += triangles; _perfDrawCalls += calls;
                    _performance.maximumTriangles = Math.Max(_performance.maximumTriangles, triangles);
                    _performance.maximumDrawCalls = Math.Max(_performance.maximumDrawCalls, calls);
                }
            }
            if (_perfSeconds < 6d) return;
            _perfFinished = true;
            _performance.seconds = _perfSeconds;
            _performance.averageFps = _performance.frames / _perfSeconds;
            _performance.minimumFps = 1d / _perfMaxDelta;
            _performance.maximumFrameMs = _perfMaxDelta * 1000d;
            if (_performance.counterFrames > 0)
            {
                _performance.averageTriangles = _perfTriangles / _performance.counterFrames;
                _performance.averageDrawCalls = _perfDrawCalls / _performance.counterFrames;
            }
            _trianglesRecorder.Dispose(); _drawCallsRecorder.Dispose();
            WriteManifest();
            Debug.Log("[RostokCapture] DELIVERY_PERFORMANCE " + JsonUtility.ToJson(_performance));
        }

        void OnDestroy()
        {
            if (_trianglesRecorder.Valid) _trianglesRecorder.Dispose();
            if (_drawCallsRecorder.Valid) _drawCallsRecorder.Dispose();
        }

        void SteerTo(FlightModel flight, float height, float maxSpeed)
        {
            float difference = height - flight.Y;
            if (Mathf.Abs(difference) < 0.07f) { SetIntent(0f, 0f); return; }
            float speed = Mathf.Clamp(Mathf.Abs(difference) * 3f, 0.18f, maxSpeed);
            float amplitude = Mathf.Clamp01(0.1f + speed / flight.Profile.VerticalSpeed * 0.9f);
            SetIntent(difference > 0f ? amplitude : 0f, difference < 0f ? amplitude : 0f);
        }

        void AttachSource()
        {
            if (_selectedSourceMode) return;
            var hub = RostokApp.Instance.Signals;
            if (!ReferenceEquals(hub.Source, _source))
            {
                Debug.Log("[RostokCapture] restoring scripted source after " + hub.Source?.GetType().Name + "; action=" + _action);
                hub.UseSource(_source);
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (_folder != null) Debug.Log("[RostokCapture] focus=" + focused + "; action=" + _action);
        }

        void SetIntent(float up, float down)
        {
            _intentUp = up; _intentDown = down;
            // Native packets are queued once by Update, after the previous input update.
            // Queuing an Ended and a new Began in one update can hide the release from UI Toolkit.
            if (!_m5NativeFlow) ApplyIntent();
        }

        void ApplyIntent()
        {
            if(_m5NativeFlow){M5NativeAmplitudes(_intentUp,_intentDown);return;}
            var hub = RostokApp.Instance.Signals;
            if (_selectedSourceMode && (hub.Source is PatternStreamSource || _m5RealChannels && hub.Source == hub.Emulator))
            {
                // The selected source remains the shipped SP PPR emulator/decoder. Its existing
                // screen-pad inputs only supply user intent, including the shipped jitter and loss.
                hub.Emulator.SetPad(1, _intentUp);
                hub.Emulator.SetPad(2, _intentDown);
            }
            else _source.Set(_intentUp, _intentDown);
        }

        void CancelHold()
        {
            SetIntent(0f, 0f);
            RostokApp.Instance.Signals.ResetAll();
        }

        IEnumerator Tap(bool up)
        {
            _action = (++_actionNumber) + ":tap-" + (up ? "up" : "down");
            Debug.Log("[RostokCapture] action=" + _action + " begin " + Context());
            AttachSource();
            bool pattern = RostokApp.Instance.Signals.Source is PatternStreamSource;
            SetIntent(0f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 5f, "rest before tap");
            float amplitude = pattern ? 1f : 0.7f;
            SetIntent(up ? amplitude : 0f, up ? 0f : amplitude);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == (up ? ControlState.Up : ControlState.Down), 5f, "isolated tap");
            yield return new WaitForSecondsRealtime(0.14f);
            SetIntent(0f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.NavThisFrame == (up ? NavEvent.Previous : NavEvent.Next), 6f, "tap navigation event");
            yield return new WaitForSecondsRealtime(pattern ? 0.65f : 0.25f);
            Debug.Log("[RostokCapture] action=" + _action + " done " + Context());
        }

        IEnumerator Confirm()
        {
            _action = (++_actionNumber) + ":confirm";
            Debug.Log("[RostokCapture] action=" + _action + " begin " + Context());
            AttachSource();
            SetIntent(0f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 5f, "rest before hold");
            SetIntent(RostokApp.Instance.Signals.Source is PatternStreamSource ? 1f : 0.7f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.NavThisFrame == NavEvent.Confirm, 10f, "held confirmation");
            SetIntent(0f, 0f);
            // SignMenu confirms with a .55-second grasp animation before invoking its scene action.
            yield return new WaitForSecondsRealtime(0.85f);
            AttachSource();
            Debug.Log("[RostokCapture] action=" + _action + " done " + Context());
        }

        IEnumerator RigCloseups(TutorialController controller)
        {
            var rig = controller.Robot;
            Require(rig && rig.PayloadSocket, "The imported robot has no payload socket.");
            controller.DifficultySigns.SetVisible(false);
            controller.enabled = false;
            controller.Camera.enabled = false;
            controller.GetComponent<UIDocument>().enabled = false;
            var camera = UnityEngine.Camera.main;
            Require(camera, "A main camera is required for robot closeups.");
            camera.fieldOfView = 35f;
            camera.transform.position = rig.transform.position + new Vector3(0f, 0.15f, -2.8f);
            camera.transform.rotation = Quaternion.identity;
            rig.SetReach(1f);
            rig.Grip(false);
            yield return AnimateRig(rig, 0.65f, 0f, ControlState.Rest, 0f);
            yield return Capture("14_robot_closeup");
            rig.Grip(true);
            yield return AnimateRig(rig, 0.4f, 0f, ControlState.Rest, 0f);
            yield return Capture("14b_robot_grip_closed");
            rig.Grip(false);
            yield return AnimateRig(rig, 0.4f, 1.8f, ControlState.Up, 0.8f);
            yield return Capture("14c_robot_pods_up");
            yield return AnimateRig(rig, 0.4f, -1.8f, ControlState.Down, 0.8f);
            yield return Capture("14d_robot_pods_down");
            rig.SetReach(0f);
            yield return AnimateRig(rig, 0.4f, 0f, ControlState.Rest, 0f);
            yield return Capture("14e_robot_reach_rest");
        }

        IEnumerator AnimateRig(RobotRig rig, float seconds, float velocity, ControlState state, float intensity)
        {
            var position = rig.transform.position;
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                rig.Apply(position, velocity, state, intensity, Time.unscaledDeltaTime);
                yield return null;
            }
        }

        IEnumerator PatternScreenshots()
        {
            SetIntent(0f, 0f);
            SceneManager.LoadScene("MainMenu");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Tap(false);
            yield return Tap(false);
            yield return Confirm();
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu && Read<bool>(menu, "_settingsOpen"), "The notebook did not reopen for SP PPR selection.");
            yield return Confirm(); // Control, source row 0.
            yield return Confirm(); // Enter source editing.
            Require(SettingsList(menu).Editing && SettingsList(menu).Index == 0, "The signal-source row is not being edited.");
            _selectedSourceMode = true;
            yield return Tap(true); // Calls the shipped SettingsScreen OnAdjust + SaveSettings.
            Require(RostokApp.Instance.Settings.Source == SignalSourceKind.PatternStreamEmulator,
                "SettingsScreen did not select PatternStreamEmulator.");
            Require(RostokApp.Instance.Signals.Source is PatternStreamSource,
                "SignalHub is not using the actual shipped PatternStreamSource.");
            Debug.Log("[RostokCapture] SP PPR selected through notebook: " + RostokApp.Instance.Signals.Source.GetType().FullName);
            yield return Capture("15a_pattern_settings");
            yield return Confirm(); // Leave editing, retaining the selected source.
            yield return Tap(true); // Control -> Back (wrap).
            yield return Confirm();
            yield return Tap(true); // Sections -> Close (wrap).
            yield return Confirm();
            yield return Tap(true);
            yield return Tap(true);
            yield return Confirm(); // Tutorial through the real SignMenu action.
            yield return Until(() => SceneManager.GetActiveScene().name == "Tutorial", 12f, "SP PPR Tutorial scene");
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Confirm(); // Intro -> Explore.
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            Require(controller, "The SP PPR tutorial controller is missing.");
            var flight = Read<FlightModel>(controller, "_flight");
            float yStart = flight.Y;
            SetIntent(1f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Up && flight.Y > yStart + 0.3f,
                10f, "SP PPR upwards flight");
            Require(RostokApp.Instance.Signals.PatternStream.Decoder.PacketsAccepted > 0, "No SP PPR JSON packets were accepted.");
            yield return Capture("15_pattern_up");
            SetIntent(0f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 6f, "SP PPR release");
            float upperY = flight.Y;
            SetIntent(0f, 1f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Down && flight.Y < upperY - 0.3f,
                10f, "SP PPR downwards flight");
            yield return Capture("16_pattern_down");
            SetIntent(0f, 0f);
        }

        IEnumerator FirstRunCalibration(MainMenuScreen menu)
        {
            var calibration = Read<CalibrationScreen>(menu, "_calibration");
            Require(calibration.IsOpen, "First launch must offer calibration before the tutorial.");
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("05a_calibration_offer");
            SetIntent(.85f, 0f);
            yield return Until(() => calibration.Session != null, 5f, "calibration begin via first channel");
            SetIntent(0f, 0f);
            yield return Until(() => calibration.IsMeasuring, 3f, "release before rest sample");
            yield return CaptureCalibration("05b_calibration_rest", calibration);
            yield return Until(() => calibration.Session.Phase == CalibrationPhase.Channel1, 5f, "3 second rest measurement");
            SetIntent(.92f, 0f);
            yield return new WaitForSecondsRealtime(.25f);
            yield return CaptureCalibration("05c_calibration_channel1", calibration);
            yield return Until(() => calibration.Session.Phase == CalibrationPhase.Channel2, 4f, "2 second first muscle measurement");
            SetIntent(0f, .88f);
            yield return new WaitForSecondsRealtime(.25f);
            yield return CaptureCalibration("05d_calibration_channel2", calibration);
            yield return Until(() => calibration.Session.IsComplete, 4f, "2 second second muscle measurement");
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.3f);
            Require(calibration.Session.HasUsableRange, "Emulator calibration must have a usable range.");
            var measured = calibration.Session.BuildSettings();
            Require(Mathf.Abs(RostokApp.Instance.Settings.Channels.Threshold1 - measured.Threshold1) < .0001f &&
                Mathf.Abs(RostokApp.Instance.Settings.Channels.Threshold2 - measured.Threshold2) < .0001f,
                "Calibration must save both independently calculated thresholds.");
            yield return CaptureCalibration("05e_calibration_saved", calibration);
            SetIntent(.8f, 0f);
            yield return Until(() => SceneManager.GetActiveScene().name == "Tutorial", 6f, "continue after calibration");
            SetIntent(0f, 0f);
        }

        IEnumerator CaptureCalibration(string name, CalibrationScreen calibration)
        {
            yield return Capture(name);
            var shot = _manifest.screenshots[_manifest.screenshots.Count - 1];
            shot.calibrationPhase = calibration.Session.Phase.ToString();
            shot.calibrationRest1 = calibration.Session.Rest1; shot.calibrationRest2 = calibration.Session.Rest2;
            shot.calibrationMaximum1 = calibration.Session.Maximum1; shot.calibrationMaximum2 = calibration.Session.Maximum2;
            WriteManifest();
        }

        IEnumerator AboutScreenshots()
        {
            _selectedSourceMode = false;
            SetIntent(0f, 0f);
            SceneManager.LoadScene("MainMenu");
            yield return new WaitForSecondsRealtime(1f);
            AttachSource();
            for (int i = 0; i < 3; i++) yield return Tap(false);
            yield return Confirm();
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            yield return Tap(false);
            yield return Tap(false);
            yield return Confirm(); // Notebook -> About.
            Require(Read<bool>(menu, "_aboutOpen"), "Signals must open About from the main menu notebook.");
            yield return Capture("17_about");
            yield return Confirm(); // Team / purpose document.
            yield return Capture("17a_about_purpose");
            yield return Confirm(); // Contents.
            yield return Tap(false);
            yield return Confirm(); // Assets credit document.
            yield return Tap(false); // Scroll through the actual document.
            yield return Capture("17b_about_licenses");
            yield return Confirm(); // Contents.
            var about = Read<AboutScreen>(menu, "_about");
            var list = Read<TagList>(about, "_list");
            while (list.Index < list.Items.Count - 1) yield return Tap(false);
            yield return Confirm();
            Require(!Read<bool>(menu, "_aboutOpen"), "About must close via a signal hold.");
        }

        static TagList SettingsList(MainMenuScreen menu) => Read<TagList>(Read<SettingsScreen>(menu, "_settings"), "_list");

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        IEnumerator Until(Func<bool> condition, float timeout, string description)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Waiting for " + description + "; action=" + _action + "; " + Context());
                yield return null;
            }
        }

        IEnumerator Capture(string name, Action afterRequest = null)
        {
            yield return new WaitForEndOfFrame();
            string filename = name + ".png";
            string path = Path.Combine(_folder, filename);
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(path);
            var shot = new Shot
            {
                file = filename, scene = SceneManager.GetActiveScene().name,
                width = Screen.width, height = Screen.height, seconds = Time.realtimeSinceStartup - _started,
                channel1 = RostokApp.Instance.Signals.Current.Smoothed1,
                channel2 = RostokApp.Instance.Signals.Current.Smoothed2,
                source = RostokApp.Instance.Signals.Source.GetType().FullName,
                sourceSetting = RostokApp.Instance.Settings.Source.ToString(),
                patternPackets = RostokApp.Instance.Signals.PatternStream?.Decoder.PacketsAccepted ?? 0
            };
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            if (controller)
            {
                shot.phase = Read<object>(controller, "_phase").ToString();
                var tutorial = Read<TutorialRunner>(controller, "_tutorial");
                shot.lesson = tutorial.Current?.Id;
                shot.lessonIndex = tutorial.Index;
                shot.lessonElapsed = Read<float>(controller, "_lessonClock");
                shot.targetY = tutorial.TargetY;
                shot.targetStartSeparation = Mathf.Abs(tutorial.TargetY - Read<FlightModel>(controller, "_flight").Y);
                shot.tutorialHintVisible = tutorial.HintVisible;
                var lessonUi = controller.GetComponent<UiRoot>();
                if (tutorial.Current != null)
                    shot.expectedHint = lessonUi != null && lessonUi.TouchInput && !string.IsNullOrEmpty(tutorial.Current.TouchHint)
                        ? tutorial.Current.TouchHint : tutorial.Current.Hint;
                var flight = Read<FlightModel>(controller, "_flight");
                shot.x = flight.X; shot.y = flight.Y;
                shot.seeds = flight.Seeds.FindAll(seed => seed.Collected).Count;
            }
            var level = UnityEngine.Object.FindFirstObjectByType<Rostok.Gameplay.Levels.LevelController>();
            if (level && level.Simulation != null && level.Spec != null)
            {
                var sim = level.Simulation;
                shot.level = level.Spec.Id; shot.phase = level.PhaseName; shot.levelMode = sim.Mode.ToString();
                shot.simulationSeconds = sim.Time; shot.x = sim.Flight.X; shot.y = sim.Flight.Y;
                shot.anchored = sim.IsAnchored; shot.anchorProgress = sim.AnchorRestProgress;
                shot.levelCompleted = sim.Finished; shot.seeds = sim.Result.SeedsCollected;
                shot.gatesOpened = sim.Result.GatesOpened; shot.flowersWatered = sim.Result.FlowersWatered;
                shot.commandsCompleted = sim.Result.CommandsCompleted;
                if (level.IsPlaying)
                {
                    var gameUi = level.GetComponent<UiRoot>();
                    bool captionsHidden = !IsVisible(Read<LessonCaptionView>(level, "_caption"));
                    bool seedsVisible = IsVisible(Read<VisualElement>(level, "_seedHud"));
                    bool percentagesHidden = true;
                    foreach (var value in gameUi.Gauges.Query<Label>(className: "gauge__value").ToList())
                        if (IsVisible(value)) percentagesHidden = false;
                    bool statusHidden = sim.FinaleProgress >= 1f && level.World.FinaleVisibleProgress >= .98f || !IsVisible(Read<Label>(level, "_status"));
                    bool pauseHidden = level.Spec.Id == "seed-hall" && sim.Time < 10f ||
                        Read<float>(level, "_idleSeconds") >= 30f || !IsVisible(Read<Label>(level, "_pauseHint"));
                    shot.gameplayHudChecked = true;
                    shot.gameplayHudPassed = captionsHidden && percentagesHidden && statusHidden && pauseHidden &&
                        seedsVisible;
                    Require(shot.gameplayHudPassed, "Gameplay HUD: captions=" + captionsHidden + ", percentages=" + percentagesHidden +
                        ", status=" + statusHidden + ", pause=" + pauseHidden + ", seeds=" + seedsVisible);
                }
            }
            if (_rcOnly)
            {
                foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    foreach (var material in renderer.sharedMaterials)
                        if (!material || !material.shader || material.shader.name == "Hidden/InternalErrorShader") shot.missingMaterials++;
                foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                    foreach (var component in root.GetComponentsInChildren<Component>(true)) if (!component) shot.missingScripts++;
            }
            var rig = UnityEngine.Object.FindFirstObjectByType<RobotRig>();
            if (rig)
            {
                shot.robotPosition = rig.transform.position;
                shot.podAxis = rig.PodTiltAxis; shot.fingerAxis = rig.FingerAxis;
                Read<Quaternion>(rig, "_shoulderAim").ToAngleAxis(out shot.shoulderAimDeg, out shot.shoulderAxis);
                shot.wristAxis = rig.WristAxis;
                shot.reachWeight = Read<float>(rig, "_reachWeight");
                shot.celebrateTime = Read<float>(rig, "_celebrateT");
                if (rig.PayloadSocket) shot.payloadPosition = rig.PayloadSocket.position;
                var shoulder = Read<Transform>(rig, "_shoulder");
                var inner = Read<Transform>(rig, "_fingerIn");
                var outer = Read<Transform>(rig, "_fingerOut");
                var pod = Read<Transform>(rig, "_podL");
                if (shoulder) { shot.shoulderPosition = shoulder.position; shot.shoulderRotation = shoulder.localRotation; }
                if (inner) { shot.innerFingerPosition = inner.position; shot.innerFingerRotation = inner.localRotation; }
                if (outer) { shot.outerFingerPosition = outer.position; shot.outerFingerRotation = outer.localRotation; }
                if (pod) shot.podRotation = pod.localRotation;
            }
            var rootUi = UnityEngine.Object.FindFirstObjectByType<UiRoot>();
            if (rootUi != null)
            {
                shot.rootPanelBounds = rootUi.Root.worldBound;
                var top = rootUi.Root.Q<VisualElement>(className: "scrim--top");
                if (top != null && IsVisible(top))
                {
                    shot.topScrimBounds = top.worldBound;
                    shot.topScrimOnRoot = top.parent == rootUi.Root;
                    shot.topScrimFullWidth = Mathf.Abs(top.worldBound.xMin - rootUi.Root.worldBound.xMin) < 1f &&
                        Mathf.Abs(top.worldBound.xMax - rootUi.Root.worldBound.xMax) < 1f;
                    Require(shot.topScrimOnRoot && shot.topScrimFullWidth, "Lesson scrim must cover the root display width.");
                }
            }
            if (UnityEngine.Camera.main) shot.cameraPosition = UnityEngine.Camera.main.transform.position;
            AuditUi(shot);
            afterRequest?.Invoke();
            _manifest.screenshots.Add(shot);
            WriteManifest();
            Debug.Log("[RostokCapture] screenshot=" + filename + " scene=" + shot.scene + " phase=" + shot.phase
                + " lesson=" + shot.lesson + " robot=(" + shot.x.ToString("F2") + "," + shot.y.ToString("F2") + ")");
            yield return Until(() => File.Exists(path) && new FileInfo(path).Length > 0, 8f, "screenshot " + filename);
            yield return null;
        }

        static void AuditUi(Shot shot)
        {
            var ui = UnityEngine.Object.FindFirstObjectByType<UiRoot>();
            if (!ui || !ui.isActiveAndEnabled || ui.Safe.panel == null) return;
            shot.touchUi = ui.TouchInput;
            shot.safeScreenPixels = UiRoot.EffectiveSafeArea;
            shot.safePanelBounds = ui.Safe.worldBound;
            Require(shot.safeScreenPixels.width > 0 && shot.safeScreenPixels.height > 0, "Safe insets consume the entire screen.");
            shot.captionTitle = ui.Safe.Q<Label>(className: "caption__title")?.text;
            shot.captionText = ui.Safe.Q<Label>(className: "caption__text")?.text;
            var hint = ui.Safe.Q<Label>(className: "caption__hint");
            shot.captionHintVisible = IsVisible(hint);
            shot.captionHint = shot.captionHintVisible ? hint.text : null;
            AuditElement(ui.Safe, shot, true);
            AuditNotebook(shot);
            var caption = ui.Safe.Q(className: "caption");
            var pause = ui.Safe.Q<Button>(className: "pause-button");
            shot.pauseCaptionOverlap = caption != null && pause != null && caption.worldBound.Overlaps(pause.worldBound);
            if (shot.pauseCaptionOverlap) shot.uiBoundsIssues.Add("Pause button overlaps lesson caption");
            foreach (var textBounds in shot.uiBounds)
            {
                if (textBounds.gaugePart || string.IsNullOrEmpty(textBounds.text)) continue;
                foreach (var tube in shot.uiBounds)
                {
                    if (!tube.gaugeTube) continue;
                    var intersection = Intersect(textBounds.panelBounds, tube.panelBounds);
                    if (intersection.width <= 1f || intersection.height <= 1f) continue;
                    shot.gaugeTextOverlap = true;
                    shot.uiBoundsIssues.Add(textBounds.element + ": visible text overlaps gauge tube (" + textBounds.text + ")");
                }
            }
            shot.safeUiBoundsPassed = shot.uiBoundsIssues.Count == 0;
            if (!shot.safeUiBoundsPassed)
                Debug.LogWarning("[RostokCapture] UI_BOUNDS " + shot.file + ": " + string.Join("; ", shot.uiBoundsIssues));
        }

        static void AuditNotebook(Shot shot)
        {
            TagList list = null;
            CalibrationScreen calibrationOpen = null;
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            if (menu && Read<bool>(menu, "_settingsOpen")) list = SettingsList(menu);
            if (menu && Read<bool>(menu, "_metaOpen")) list = menu.MetaNotebook.List;
            if (menu)
            {
                var calibration = Read<CalibrationScreen>(menu, "_calibration");
                if (Read<bool>(menu, "_settingsOpen"))
                    calibration = Read<CalibrationScreen>(Read<SettingsScreen>(menu, "_settings"), "_calibration");
                if (calibration != null && calibration.IsOpen) { calibrationOpen = calibration; list = Read<TagList>(calibration, "_backList"); }
            }
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            if (controller && Read<object>(controller, "_phase").ToString() == "Paused")
                list = Read<TagList>(controller, "_pauseList");
            var level = UnityEngine.Object.FindFirstObjectByType<Rostok.Gameplay.Levels.LevelController>();
            if (level && level.PhaseName != "Playing" && level.PhaseName != "Selection")
                list = Read<TagList>(level, "_choices");
            if (list == null || list.Items.Count == 0) return;
            var item = list.Items[list.Index];
            if (!IsVisible(item.Root)) return;
            shot.notebookSelectedIndex = list.Index;
            shot.notebookSelectedLabel = item.Label?.text;
            shot.notebookSelectedNote = item.Note?.text;
            shot.notebookSelectedValue = item.Value?.text;
            shot.notebookSelectedBounds = item.Root.worldBound;
            var viewport = calibrationOpen != null ? Read<ScrollView>(calibrationOpen, "_scroll").contentViewport.worldBound
                : list.Scroll != null ? list.Scroll.contentViewport.worldBound : list.Container.worldBound;
            shot.notebookViewportBounds = viewport;
            shot.notebookSelectionFullyVisible = item.Root.worldBound.xMin >= viewport.xMin - 1f
                && item.Root.worldBound.xMax <= viewport.xMax + 1f
                && item.Root.worldBound.yMin >= viewport.yMin - 1f
                && item.Root.worldBound.yMax <= viewport.yMax + 1f;
            VisualElement page = item.Root;
            while (page != null && !page.ClassListContains("notebook")) page = page.parent;
            if (page != null)
            {
                shot.notebookTitle = page.Q<Label>(className: "notebook__title")?.text;
                var hint = page.Q<Label>(className: "notebook__hint");
                if (IsVisible(hint))
                {
                    shot.notebookHintBounds = hint.worldBound;
                    var overlap = Intersect(item.Root.worldBound, hint.worldBound);
                    shot.notebookHintOverlap = overlap.width > 1f && overlap.height > 1f;
                }
            }
            if (calibrationOpen != null && page != null)
            {
                foreach (var footer in page.Query<Label>(className: "calibration-footer").ToList())
                {
                    var bounds = footer.worldBound; var paper = page.worldBound;
                    if (bounds.xMin < paper.xMin || bounds.xMax > paper.xMax || bounds.yMax > paper.yMax)
                        shot.uiBoundsIssues.Add("Calibration footer outside notebook: " + footer.text);
                    var intersection = Intersect(item.Root.worldBound, bounds);
                    if (intersection.width > 1 && intersection.height > 1) shot.notebookHintOverlap = true;
                }
                foreach (var label in page.Query<Label>().ToList())
                    if (IsVisible(label) && label.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
                    {
                        float required = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                        if (required > label.contentRect.width + 2) shot.uiBoundsIssues.Add("Calibration text exceeds its line: " + label.text);
                    }
            }
            if (!shot.notebookSelectionFullyVisible) shot.uiBoundsIssues.Add("Selected notebook row is clipped: " + shot.notebookSelectedLabel);
            if (shot.notebookHintOverlap) shot.uiBoundsIssues.Add("Selected notebook row overlaps bottom instruction: " + shot.notebookSelectedLabel);
        }

        static void AuditElement(VisualElement element, Shot shot, bool ancestorsVisible, Rect? ancestorClip = null)
        {
            bool visible = ancestorsVisible && element.resolvedStyle.display != DisplayStyle.None
                && element.resolvedStyle.visibility == Visibility.Visible && element.resolvedStyle.opacity > 0.01f;
            if (!visible) return;
            bool inspect = element is TextElement || element.ClassListContains("gauge__tube");
            var fullBounds = element.worldBound;
            var bounds = ancestorClip.HasValue ? Intersect(fullBounds, ancestorClip.Value) : fullBounds;
            if (inspect && bounds.width > 0 && bounds.height > 0)
            {
                var safe = shot.safePanelBounds;
                bool inside = bounds.xMin >= safe.xMin - 1f && bounds.xMax <= safe.xMax + 1f
                    && bounds.yMin >= safe.yMin - 1f && bounds.yMax <= safe.yMax + 1f;
                var text = element as TextElement;
                string label = element.name + "[" + string.Join(",", element.GetClasses()) + "]";
                shot.uiBounds.Add(new UiBounds
                {
                    element = label, text = text?.text, panelBounds = bounds, fullPanelBounds = fullBounds,
                    clipped = bounds != fullBounds, insideSafe = inside, ancestors = inside ? null : DescribeAncestors(element),
                    gaugePart = IsWithinGauge(element), gaugeTube = element.ClassListContains("gauge__tube")
                });
                if (!inside) shot.uiBoundsIssues.Add(label + ": outside safe panel");
            }
            // ScrollView lays out off-screen rows too. Only the intersection actually rendered through
            // overflow:hidden ancestors is relevant; the clipped rows are not under the notch.
            Rect? childClip = ancestorClip;
            // IResolvedStyle does not expose overflow in Unity 6.3. ScrollView's viewport clips by contract;
            // also honor explicit inline clipping on other containers.
            if (IsScrollViewport(element) || element.style.overflow.value == Overflow.Hidden)
            {
                childClip = ancestorClip.HasValue ? Intersect(fullBounds, ancestorClip.Value) : fullBounds;
                if (childClip.Value.width <= 0 || childClip.Value.height <= 0) return;
            }
            // Traverse the physical hierarchy: ScrollView.Children() skips its viewport and exposes
            // only contentContainer children, which would lose the clipping ancestor.
            foreach (var child in element.hierarchy.Children()) AuditElement(child, shot, visible, childClip);
        }

        static bool IsWithinGauge(VisualElement element)
        {
            for (var current = element; current != null; current = current.parent)
                if (current.ClassListContains("gauge")) return true;
            return false;
        }

        static bool IsScrollViewport(VisualElement element)
        {
            if (element.ClassListContains(ScrollView.viewportUssClassName)) return true;
            for (var parent = element.parent; parent != null; parent = parent.parent)
                if (parent is ScrollView scroll) return scroll.contentViewport == element;
            return false;
        }

        static string DescribeAncestors(VisualElement element)
        {
            var description = new List<string>();
            for (var parent = element.parent; parent != null; parent = parent.parent)
                description.Add(parent.GetType().Name + "#" + parent.name + "[" + string.Join(",", parent.GetClasses())
                    + "]=" + parent.worldBound + "; viewport=" + IsScrollViewport(parent));
            return string.Join(" <- ", description);
        }

        static Rect Intersect(Rect a, Rect b)
        {
            float left = Mathf.Max(a.xMin, b.xMin), top = Mathf.Max(a.yMin, b.yMin);
            float right = Mathf.Max(left, Mathf.Min(a.xMax, b.xMax)), bottom = Mathf.Max(top, Mathf.Min(a.yMax, b.yMax));
            return Rect.MinMaxRect(left, top, right, bottom);
        }

        void WriteManifest() => File.WriteAllText(Path.Combine(_folder, "capture-manifest.json"), JsonUtility.ToJson(_manifest, true));

        string Context()
        {
            var hub = RostokApp.Instance.Signals;
            string context = "scene=" + SceneManager.GetActiveScene().name + " source=" + hub.Source?.GetType().Name
                + " state=" + hub.Current.State + " nav=" + hub.NavThisFrame + " raw=(" + hub.Raw.Channel1.ToString("F2")
                + "," + hub.Raw.Channel2.ToString("F2") + ") intent=(" + _intentUp.ToString("F2") + "," + _intentDown.ToString("F2") + ")";
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            if (menu)
            {
                bool settings = Read<bool>(menu, "_settingsOpen");
                context += " menu=" + menu.Signs.Index + " settings=" + settings;
                if (settings)
                {
                    var list = SettingsList(menu);
                    context += " row=" + list.Index + " editing=" + list.Editing + " label=" + list.Items[list.Index].Label.text;
                }
            }
            return context;
        }

        static T Read<T>(object instance, string field)
        {
            var info = instance.GetType().GetField(field, PrivateInstance);
            if (info == null) throw new MissingFieldException(instance.GetType().Name, field);
            return (T)info.GetValue(instance);
        }
    }
}
