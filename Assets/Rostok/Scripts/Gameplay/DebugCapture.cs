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
    /// Opt-in acceptance run. Drives the actual signal processor, navigator and flight model;
    /// reflection only observes lesson state and never completes or teleports a lesson.
    /// </summary>
    public sealed class DebugCapture : MonoBehaviour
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
            public int width, height, patternPackets, seeds;
            public float seconds, x, y, channel1, channel2;
            public Vector3 robotPosition, shoulderPosition, innerFingerPosition, outerFingerPosition;
            public Vector3 podAxis, shoulderAxis, fingerAxis;
            public Quaternion shoulderRotation, innerFingerRotation, outerFingerRotation, podRotation;
        }

        [Serializable]
        sealed class Manifest
        {
            public string status = "running";
            public string error;
            public List<Shot> screenshots = new List<Shot>();
        }

        string _folder, _savedSettings, _savedProgress;
        bool _hadSettings, _hadProgress, _restored;
        bool _selectedSourceMode;
        float _started;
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
            var go = new GameObject("[RostokCapture]");
            DontDestroyOnLoad(go);
            var capture = go.AddComponent<DebugCapture>();
            capture._folder = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(capture._folder);
            capture.BackupPreferences();
            Application.quitting += capture.RestorePreferences;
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
            if (_hadSettings) PlayerPrefs.SetString(SettingsKey, _savedSettings); else PlayerPrefs.DeleteKey(SettingsKey);
            if (_hadProgress) PlayerPrefs.SetString(ProgressKey, _savedProgress); else PlayerPrefs.DeleteKey(ProgressKey);
            PlayerPrefs.Save();
        }

        IEnumerator Start()
        {
            _started = Time.realtimeSinceStartup;
            // Manually unwind nested enumerators so an acceptance failure is reported and exits nonzero.
            var stack = new Stack<IEnumerator>();
            stack.Push(Run());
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
            if (_folder != null && !_selectedSourceMode) AttachSource();
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            AttachSource();
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Capture("01_menu");

            SetIntent(0.7f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Navigator.HoldProgress >= 0.60f, 5f, "menu hold 60%");
            yield return Capture("02_menu_hold", () => RostokApp.Instance.Signals.ResetAll());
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
            yield return Capture("05_settings_edit", () => RostokApp.Instance.Signals.ResetAll());
            yield return Confirm(); // Leave editing.
            yield return Tap(true); // Source row 0.
            // An upward notebook tap wraps Control to Back, then Sections to Close.
            yield return Tap(true);
            yield return Confirm();
            yield return Tap(true);
            yield return Confirm();
            yield return Tap(true);
            yield return Tap(true);
            yield return Confirm();
            yield return Until(() => SceneManager.GetActiveScene().name == "Tutorial", 12f, "Tutorial scene");
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Capture("06_tutorial_intro");
            yield return Confirm();

            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            if (!controller) throw new InvalidOperationException("TutorialController is missing from Tutorial scene.");
            var tutorial = Read<TutorialRunner>(controller, "_tutorial");
            bool upShot = false, bandShot = false, bothShot = false, deliveryShot = false, bloomShot = false;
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
                            if (elapsed < 0.55f) _source.Set(0.7f, 0f);
                            else if (elapsed < 0.85f) _source.ResetSignals();
                            else if (elapsed < 1.4f) _source.Set(0f, 0.7f);
                            else _source.ResetSignals();
                            break;
                        case LessonKind.ReachHeight:
                            SteerTo(flight, tutorial.TargetY, 1.2f);
                            if (tutorial.Current.Id == "up" && !upShot && Mathf.Abs(flight.Y - tutorial.TargetY) < 0.40f)
                            {
                                upShot = true;
                                yield return Capture("07_lesson_up");
                            }
                            break;
                        case LessonKind.HoldRest:
                            _source.ResetSignals();
                            break;
                        case LessonKind.HoldBand:
                            _source.Set(0.42f, 0f);
                            if (!bandShot && elapsed > 0.55f)
                            {
                                bandShot = true;
                                yield return Capture("08_lesson_band");
                            }
                            break;
                        case LessonKind.CoActivationDemo:
                            if (elapsed < 0.95f) _source.Set(0.65f, 0.65f); else _source.ResetSignals();
                            if (!bothShot && elapsed > 0.5f)
                            {
                                bothShot = true;
                                yield return Capture("09_coactivation");
                            }
                            break;
                        case LessonKind.Deliver:
                            SteerTo(flight, flight.Route.CenterAt(Mathf.Min(flight.Route.Length, flight.X + 0.55f)), 1.4f);
                            if (!deliveryShot && flight.X > 7.8f && Read<GameObject>(controller, "_carried"))
                            {
                                deliveryShot = true;
                                yield return Capture("10_delivery_flight");
                            }
                            break;
                    }
                }
                else
                {
                    _source.ResetSignals();
                    if (phase == "LessonDone" && tutorial.Current.Kind == LessonKind.Deliver && !bloomShot
                        && Time.unscaledTime - phaseStarted > 1.65f)
                    {
                        bloomShot = true;
                        yield return Capture("11_bloom");
                    }
                    if (phase == "Results")
                    {
                        if (!upShot || !bandShot || !bothShot || !deliveryShot || !bloomShot)
                            throw new InvalidOperationException("One or more tutorial capture checkpoints were skipped.");
                        yield return new WaitForSecondsRealtime(0.4f);
                        yield return Capture("12_results");
                        yield return Confirm();
                        yield return Until(() => Read<object>(controller, "_phase").ToString() == "Difficulty", 8f, "difficulty choices");
                        yield return new WaitForSecondsRealtime(1.4f);
                        yield return Capture("13_difficulty");
                        yield return RigCloseups(controller);
                        yield return PatternScreenshots();
                        Require(_manifest.screenshots.Count >= 16, "The acceptance run did not produce every requested frame.");
                        yield break;
                    }
                }
                yield return null;
            }
            throw new TimeoutException("Tutorial signal scenario did not reach Results within 150 seconds.");
        }

        void SteerTo(FlightModel flight, float height, float maxSpeed)
        {
            float difference = height - flight.Y;
            if (Mathf.Abs(difference) < 0.07f) { _source.ResetSignals(); return; }
            float speed = Mathf.Clamp(Mathf.Abs(difference) * 3f, 0.18f, maxSpeed);
            float amplitude = Mathf.Clamp01(0.1f + speed / flight.Profile.VerticalSpeed * 0.9f);
            _source.Set(difference > 0f ? amplitude : 0f, difference < 0f ? amplitude : 0f);
        }

        void AttachSource()
        {
            if (_selectedSourceMode) return;
            var hub = RostokApp.Instance.Signals;
            if (!ReferenceEquals(hub.Source, _source)) hub.UseSource(_source);
        }

        void SetIntent(float up, float down)
        {
            var hub = RostokApp.Instance.Signals;
            if (_selectedSourceMode && hub.Source is PatternStreamSource)
            {
                // The selected source remains the shipped SP PPR emulator/decoder. Its existing
                // screen-pad inputs only supply user intent, including the shipped jitter and loss.
                hub.Emulator.SetPad(1, up);
                hub.Emulator.SetPad(2, down);
            }
            else _source.Set(up, down);
        }

        IEnumerator Tap(bool up)
        {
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
        }

        IEnumerator Confirm()
        {
            AttachSource();
            SetIntent(0f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 5f, "rest before hold");
            SetIntent(RostokApp.Instance.Signals.Source is PatternStreamSource ? 1f : 0.7f, 0f);
            yield return Until(() => RostokApp.Instance.Signals.NavThisFrame == NavEvent.Confirm, 10f, "held confirmation");
            SetIntent(0f, 0f);
            // SignMenu confirms with a .55-second grasp animation before invoking its scene action.
            yield return new WaitForSecondsRealtime(0.85f);
            AttachSource();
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
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Waiting for " + description);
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
                var flight = Read<FlightModel>(controller, "_flight");
                shot.x = flight.X; shot.y = flight.Y;
                shot.seeds = flight.Seeds.FindAll(seed => seed.Collected).Count;
            }
            var rig = UnityEngine.Object.FindFirstObjectByType<RobotRig>();
            if (rig)
            {
                shot.robotPosition = rig.transform.position;
                shot.podAxis = rig.PodTiltAxis; shot.shoulderAxis = rig.ShoulderAxis; shot.fingerAxis = rig.FingerAxis;
                var shoulder = Read<Transform>(rig, "_shoulder");
                var inner = Read<Transform>(rig, "_fingerIn");
                var outer = Read<Transform>(rig, "_fingerOut");
                var pod = Read<Transform>(rig, "_podL");
                if (shoulder) { shot.shoulderPosition = shoulder.position; shot.shoulderRotation = shoulder.localRotation; }
                if (inner) { shot.innerFingerPosition = inner.position; shot.innerFingerRotation = inner.localRotation; }
                if (outer) { shot.outerFingerPosition = outer.position; shot.outerFingerRotation = outer.localRotation; }
                if (pod) shot.podRotation = pod.localRotation;
            }
            afterRequest?.Invoke();
            _manifest.screenshots.Add(shot);
            WriteManifest();
            Debug.Log("[RostokCapture] screenshot=" + filename + " scene=" + shot.scene + " phase=" + shot.phase
                + " lesson=" + shot.lesson + " robot=(" + shot.x.ToString("F2") + "," + shot.y.ToString("F2") + ")");
            yield return Until(() => File.Exists(path) && new FileInfo(path).Length > 0, 8f, "screenshot " + filename);
            yield return null;
        }

        void WriteManifest() => File.WriteAllText(Path.Combine(_folder, "capture-manifest.json"), JsonUtility.ToJson(_manifest, true));

        static T Read<T>(object instance, string field)
        {
            var info = instance.GetType().GetField(field, PrivateInstance);
            if (info == null) throw new MissingFieldException(instance.GetType().Name, field);
            return (T)info.GetValue(instance);
        }
    }
}
