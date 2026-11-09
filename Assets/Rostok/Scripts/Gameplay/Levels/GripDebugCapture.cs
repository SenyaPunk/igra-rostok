using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Opt-in staged visual QA. Positions are staged; phases and progress use the real processed signal and simulation.</summary>
    [DefaultExecutionOrder(-950)]
    public sealed class GripDebugCapture : MonoBehaviour
    {
        const float StepSeconds = .02f;

        sealed class CaptureSource : ISignalSource
        {
            public SignalFrame Value;
            public string DisplayName => "Grip staged visual QA";
            public SignalFrame Read(float dt) => Value;
            public void ResetSignals() => Value = SignalFrame.Rest;
        }

        [Serializable] sealed class Shot
        {
            public string file, room, controllerPhase, mode, controlState, source;
            public int width, height, nearGripIndex, activeGripIndex, seedsCollected, seedsGripped, capsuleCracks, capsulesMissed, activeForceChannel;
            public float forceBandMin, forceBandMax, forceProgress, forwardSpeedScale;
            public bool clawEmpty;
            public int seedGrippedEvents, capsuleCrackedEvents, capsuleRegrownEvents, lastEventIndex;
            public float simulationSeconds, x, y, gripProgress, gripEntryProgress, gripForce, gripBandMin, gripBandMax, pauseProgress;
            public float intensity1, intensity2, amplitude1, amplitude2;
            public bool capsuleAvailable, capsuleTaken, isPaused, firstGaugeLeft, secondGaugeRight, safeGauges;
            public Vector3 robotViewport;
        }

        [Serializable] sealed class Manifest
        {
            public string status = "running", error, unityVersion, graphicsDevice;
            public string method = "Staged positions; real SignalHub processed values; fixed 20ms LevelSimulation steps. Frozen screenshots are visual QA, not a complete playthrough.";
            public string visualIntegration = "Grip capsule and internal seed storage; real events and shared TutorialRunner/SeedGripMechanic. Pattern2 frames use a staged confidence source through the real configured SignalHub processor, without packet emulation.";
            public int requestedWidth, requestedHeight;
            public List<Shot> shots = new List<Shot>();
        }

        readonly CaptureSource _source = new CaptureSource();
        readonly Manifest _manifest = new Manifest();
        readonly Dictionary<string, (bool existed, string value)> _strings = new Dictionary<string, (bool, string)>();
        readonly Dictionary<string, (bool existed, int value)> _integers = new Dictionary<string, (bool, int)>();
        string _folder;
        bool _restored;
        int _seedGrippedEvents, _capsuleCrackedEvents, _capsuleRegrownEvents, _lastEventIndex = -1;
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        static T Read<T>(object owner, string field) => (T)owner.GetType().GetField(field, PrivateInstance).GetValue(owner);
        static void Invoke(object owner, string method, params object[] args) => owner.GetType().GetMethod(method, PrivateInstance).Invoke(owner, args);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-rostokGripCapture");
            if (index < 0) return;
            if (index + 1 >= args.Length)
            {
                Debug.LogError("[GripCapture] Missing output folder");
                Application.Quit(2);
                return;
            }
            UiRoot.ForceTouch = true;
            LevelSession.ShowSelection = false;
            LevelSession.SelectedId = "seed-hall";
            var go = new GameObject("[GripDebugCapture]");
            DontDestroyOnLoad(go);
            var capture = go.AddComponent<GripDebugCapture>();
            capture._folder = args[index + 1];
            capture._manifest.requestedWidth = ReadDimension(args, "-screen-width", 2400);
            capture._manifest.requestedHeight = ReadDimension(args, "-screen-height", 1080);
            capture.SnapshotPreferences();
        }

        static int ReadDimension(string[] args, string key, int fallback)
        {
            int index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out int value) && value > 0 ? value : fallback;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(_folder);
            _manifest.unityVersion = Application.unityVersion;
            _manifest.graphicsDevice = SystemInfo.graphicsDeviceName;
            var stack = new Stack<IEnumerator>();
            stack.Push(Run());
            while (stack.Count > 0)
            {
                object value = null;
                bool moved = false;
                Exception failure = null;
                try { moved = stack.Peek().MoveNext(); if (moved) value = stack.Peek().Current; }
                catch (Exception e) { failure = e; }
                if (failure != null)
                {
                    _manifest.status = "failed";
                    _manifest.error = failure.ToString();
                    WriteManifest();
                    Debug.LogError("[GripCapture] " + failure);
                    RestorePreferences();
                    Application.Quit(2);
                    yield break;
                }
                if (!moved) { stack.Pop(); continue; }
                if (value is IEnumerator nested) stack.Push(nested);
                else yield return value;
            }
            _manifest.status = "passed";
            WriteManifest();
            RestorePreferences();
            Debug.Log("[GripCapture] PASS: " + _manifest.shots.Count + " screenshots");
            Application.Quit(0);
        }

        IEnumerator Run()
        {
            yield return Until(() => RostokApp.Instance != null, 5f, "application bootstrap");
            Configure(false);
            LevelSession.Adaptation = .5f;
            SceneManager.LoadScene(LevelSession.SceneName);
            yield return null;
            yield return Until(() => FindFirstObjectByType<LevelController>() != null, 15f, "level scene");
            yield return null;
            var controller = FindFirstObjectByType<LevelController>();
            yield return Until(() => controller.IsPlaying, 8f, "initial intro card");
            Application.targetFrameRate = 60; QualitySettings.vSyncCount = 0;
            Screen.SetResolution(_manifest.requestedWidth, _manifest.requestedHeight, FullScreenMode.Windowed);
            yield return Until(() => Screen.width == _manifest.requestedWidth && Screen.height == _manifest.requestedHeight, 8f, "requested resolution");

            Begin(controller);
            var sim = controller.Simulation;
            yield return Signal(ControlState.Rest, 0f);
            var firstSpot = controller.Spec.GripSpots[0];
            sim.Flight.Teleport(firstSpot.X - firstSpot.Radius - sim.GripNoticeDistance + .1f, firstSpot.Y + LevelSimulation.GripHoverOffset);
            Step(controller, StepSeconds);
            Require(sim.UpcomingGripIndex == 0 && sim.NearGripIndex < 0, "capsule visible two seconds before its entry zone");
            yield return Capture(controller, "00_capsule_advance_notice", 0);
            StageSpot(controller, 0); Step(controller, StepSeconds);
            Require(sim.NearGripIndex == 0 && sim.CurrentMode == RostokMode.Flight, "near a flight capsule");
            yield return Capture(controller, "01_capsule_near_flight", 0);
            yield return Enter(controller);
            Require(sim.CurrentMode == RostokMode.Grip && sim.ActiveGripIndex == 0, "short release enters Grip");
            yield return Capture(controller, "02_grip_entered", 0);
            yield return Signal(ControlState.Down, (sim.GripBandMin + sim.GripBandMax) * .5f);
            Step(controller, SeedGripMechanic.HoldSeconds * .5f);
            Require(sim.GripProgress > .45f && sim.GripProgress < .55f, "half grip progress");
            yield return Capture(controller, "03_grip_half", 0);
            AdvanceUntil(controller, () => _seedGrippedEvents > 0, .6f, "SeedGripped event");
            Require(sim.CurrentMode == RostokMode.Flight && sim.GripTaken[0] && sim.Result.SeedsGripped == 1, "automatic return with internally stored seed");
            Require(controller.World.Robot && !controller.World.Robot.HasPayload, "gripped seed is stored, claw is empty");
            yield return Capture(controller, "04_seed_stored", 0);

            yield return Signal(ControlState.Rest, 0f);
            StageSpot(controller, 1); Step(controller, StepSeconds);
            yield return Enter(controller);
            yield return Signal(ControlState.Down, .95f);
            Step(controller, .18f);
            Require(sim.CurrentMode == RostokMode.Grip && _capsuleCrackedEvents == 0, "overforce before crack");
            yield return Capture(controller, "05_force_above_band", 1);
            AdvanceUntil(controller, () => _capsuleCrackedEvents > 0, .2f, "CapsuleCracked event");
            Require(!sim.IsCapsuleAvailable(1) && !sim.GripTaken[1] && sim.Result.CapsuleCracks == 1, "cracked seed not taken");
            yield return Capture(controller, "06_capsule_cracked", 1);
            yield return Signal(ControlState.Rest, 0f);
            AdvanceUntil(controller, () => _capsuleRegrownEvents > 0, 1.6f, "CapsuleRegrown event");
            StageSpot(controller, 1);
            Require(sim.IsCapsuleAvailable(1) && sim.Result.CapsuleCracks == 1, "capsule regrown without penalty");
            yield return Capture(controller, "07_capsule_regrown", 1);

            yield return Enter(controller);
            yield return Signal(ControlState.Both, .7f);
            Step(controller, 1.5f);
            Require(sim.CurrentMode == RostokMode.Grip && !sim.IsPaused && sim.PauseProgress > .45f && sim.PauseProgress < .55f, "pause gesture did not toggle mode");
            yield return Capture(controller, "08_pause_progress_grip", 1);

            Configure(true);
            Begin(controller); sim = controller.Simulation;
            Require(sim.UsesHoverGrip && !sim.Action3Available, "Pattern2 uses hover entry");
            yield return Signal(ControlState.Rest, 0f);
            StageSpot(controller, 0); Step(controller, .4f);
            Require(sim.CurrentMode == RostokMode.Flight && sim.GripEntryProgress > .45f && sim.GripEntryProgress < .55f, "Pattern2 half hover entry");
            yield return Capture(controller, "09_pattern2_hover_entry", 0);
            Step(controller, .4f);
            Require(sim.CurrentMode == RostokMode.Grip, "Pattern2 hover entered Grip");
            yield return Signal(ControlState.Down, (sim.GripBandMin + sim.GripBandMax) * .5f);
            Step(controller, .4f);
            Require(sim.GripProgress > .45f && sim.GripProgress < .55f, "Pattern2 force progress");
            yield return Capture(controller, "10_pattern2_grip", 0);
            int before = _seedGrippedEvents;
            AdvanceUntil(controller, () => _seedGrippedEvents > before, .6f, "Pattern2 SeedGripped");
            yield return Capture(controller, "11_pattern2_seed_stored", 0);

            Configure(false);
            Begin(controller, "water-channels"); sim = controller.Simulation;
            var gate = controller.Spec.Sluices[0];
            sim.Flight.Teleport(gate.X - 1.5f, controller.Spec.Route.CenterAt(gate.X) + .3f);
            yield return Signal(ControlState.Up, .95f);
            Step(controller, .12f);
            Require(sim.CurrentMode == RostokMode.Gate && sim.Result.WallBumps == 0, "automatic gate docking");
            yield return Capture(controller, "15_gate_docking", 0);
            yield return Signal(ControlState.Rest, 0f); Step(controller, .4f);
            yield return Signal(ControlState.Up, (gate.Min + gate.Max) * .5f);
            Step(controller, gate.HoldSeconds * .5f);
            Require(sim.CurrentMode == RostokMode.Gate && sim.ActiveForceChannel == 1 && sim.ForceProgress > .4f, "docked first-channel gate force");
            yield return Capture(controller, "16_gate_first_force", 0);
            Step(controller, gate.HoldSeconds * .6f);
            Require(sim.SluiceOpen[0] && sim.CurrentMode == RostokMode.Flight, "gate automatically returns to flight");
            yield return Capture(controller, "17_gate_opened_flight", 0);
            gate = controller.Spec.Sluices[1];
            sim.Flight.Teleport(gate.X - 1.5f, controller.Spec.Route.CenterAt(gate.X));
            yield return Signal(ControlState.Rest, 0f); Step(controller, .4f);
            yield return Signal(ControlState.Down, (gate.Min + gate.Max) * .5f);
            Step(controller, gate.HoldSeconds * .5f);
            Require(sim.CurrentMode == RostokMode.Gate && sim.ActiveForceChannel == 2, "second gate uses second channel");
            yield return Capture(controller, "18_gate_second_force", 0);

            Begin(controller, "greenhouse-heart"); sim = controller.Simulation;
            var flower = controller.Spec.Flowers[0]; flower.OpenFrom = 0f; flower.OpenUntil = 1000f;
            sim.Flight.Teleport(flower.X, flower.Y);
            yield return Signal(ControlState.Rest, 0f); Step(controller, StepSeconds);
            yield return Enter(controller);
            Require(sim.CurrentMode == RostokMode.Water, "short command enters watering");
            yield return Signal(ControlState.Up, (flower.Min + flower.Max) * .5f);
            Step(controller, flower.HoldSeconds * .5f);
            Require(sim.ActiveForceChannel == 1 && sim.ForceProgress > .4f, "first-channel watering force");
            yield return Capture(controller, "19_water_force", 0);
            Step(controller, flower.HoldSeconds * .6f);
            Require(sim.FlowerWatered[0] && sim.CurrentMode == RostokMode.Flight, "flower automatically returns to flight");
            yield return Capture(controller, "20_water_complete_flight", 0);

            // Open the heart's intervening gate through its real force mechanic before staging the final station.
            for (int i = 0; i < controller.Spec.Sluices.Count; i++)
            {
                if (sim.SluiceOpen[i]) continue;
                var remainingGate = controller.Spec.Sluices[i];
                sim.Flight.Teleport(remainingGate.X - 1.5f, controller.Spec.Route.CenterAt(remainingGate.X));
                yield return Signal(ControlState.Rest, 0f); Step(controller, .4f);
                yield return Signal(remainingGate.Channel, (remainingGate.Min + remainingGate.Max) * .5f);
                Step(controller, remainingGate.HoldSeconds + .1f);
                Require(sim.SluiceOpen[i], "intervening heart gate opened before final station");
            }
            yield return Signal(ControlState.Rest, 0f);
            var finalFlower = controller.Spec.Flowers[controller.Spec.FinalFlowerIndex];
            sim.Flight.Teleport(finalFlower.X - .8f, finalFlower.Y); Step(controller, StepSeconds);
            Require(!sim.FinaleStarted && sim.CurrentMode == RostokMode.Flight, "final flower waits for the same mode command");
            yield return Capture(controller, "21_finale_waiting_command", 0);
            yield return Enter(controller);
            Require(sim.FinaleStarted && sim.CurrentMode == RostokMode.Water, "final flower explicit water entry");
            yield return Signal(ControlState.Up, (finalFlower.Min + finalFlower.Max) * .5f);
            Step(controller, controller.Spec.FinaleHoldSeconds * .5f);
            yield return Capture(controller, "22_finale_water_progress", 0);

            Configure(false);
            SceneManager.LoadScene("Tutorial");
            yield return null;
            yield return Until(() => FindFirstObjectByType<TutorialController>() != null, 10f, "tutorial scene");
            yield return null;
            var tutorial = FindFirstObjectByType<TutorialController>();
            tutorial.enabled = false; Time.timeScale = 0f;
            var runner = Read<TutorialRunner>(tutorial, "_tutorial");
            var flight = Read<FlightModel>(tutorial, "_flight");
            runner.Begin(flight.Y, "both");
            var phase = tutorial.GetType().GetField("_phase", PrivateInstance);
            phase.SetValue(tutorial, Enum.Parse(phase.FieldType, "Lesson"));
            Invoke(tutorial, "ShowLesson");
            RostokApp.Instance.Signals.NavigationSuspended = true;
            RostokApp.Instance.Signals.UseSource(_source);
            yield return Signal(ControlState.Both, .7f);
            TutorialStep(tutorial, .3f);
            yield return Signal(ControlState.Rest, 0f);
            TutorialStep(tutorial, StepSeconds);
            Require(runner.GripActive, "lesson 6 short release");
            yield return Capture(tutorial, "12_tutorial_grip_entered");
            yield return Signal(ControlState.Down, (runner.GripBandMin + runner.GripBandMax) * .5f);
            TutorialStep(tutorial, .4f);
            Require(runner.GripProgress > .45f && runner.GripProgress < .55f, "lesson 6 half grip");
            yield return Capture(tutorial, "13_tutorial_grip_half");
            TutorialStep(tutorial, .42f);
            Require(runner.GripProgress >= 1f && Read<object>(tutorial, "_phase").ToString() == "LessonDone", "lesson 6 seed success");
            yield return Capture(tutorial, "14_tutorial_seed_gripped");
        }

        void Configure(bool pattern2)
        {
            var app = RostokApp.Instance;
            app.Settings.Source = pattern2 ? SignalSourceKind.HostPattern : SignalSourceKind.ChannelEmulator;
            app.Settings.PatternGestures = pattern2 ? 2 : 6;
            app.Settings.Difficulty = DifficultyLevel.Normal;
            app.Settings.CoContraction = CoContractionMode.Stand;
            app.Settings.Channels = new ChannelSettings();
            app.Settings.Accessibility.TouchMenus = true;
            app.SaveSettings();
            app.Signals.UseSource(_source);
            app.Signals.NavigationSuspended = true;
        }

        void Begin(LevelController controller, string roomId = "seed-hall")
        {
            controller.DebugBeginLevel(roomId);
            Time.timeScale = 0f;
            var sim = controller.Simulation;
            sim.SeedGripped += index => { _seedGrippedEvents++; _lastEventIndex = index; };
            sim.CapsuleCracked += index => { _capsuleCrackedEvents++; _lastEventIndex = index; };
            sim.CapsuleRegrown += index => { _capsuleRegrownEvents++; _lastEventIndex = index; };
            RostokApp.Instance.Signals.UseSource(_source);
            _source.ResetSignals();
        }

        static void StageSpot(LevelController controller, int index)
        {
            var spot = controller.Spec.GripSpots[index];
            controller.Simulation.Flight.Teleport(spot.X, spot.Y + LevelSimulation.GripHoverOffset);
        }

        IEnumerator Enter(LevelController controller)
        {
            yield return Signal(ControlState.Both, .7f);
            Step(controller, .3f);
            yield return Signal(ControlState.Rest, 0f);
            Step(controller, StepSeconds);
        }

        static void TutorialStep(TutorialController tutorial, float seconds)
        {
            float remaining = seconds;
            while (remaining > .000001f)
            {
                float dt = Mathf.Min(StepSeconds, remaining);
                Invoke(tutorial, "StepLesson", RostokApp.Instance.Signals.Current, dt);
                remaining -= dt;
            }
        }

        IEnumerator Signal(ControlState state, float intensity)
        {
            var settings = RostokApp.Instance.Settings.Channels;
            float Raw(float threshold)
            {
                float off = threshold - settings.Hysteresis;
                return Mathf.Clamp01(off + intensity / settings.Sensitivity * (1f - off));
            }
            _source.Value = new SignalFrame(state == ControlState.Up || state == ControlState.Both ? Raw(settings.Threshold1) : 0f,
                state == ControlState.Down || state == ControlState.Both ? Raw(settings.Threshold2) : 0f);
            yield return Until(() =>
            {
                var signal = RostokApp.Instance.Signals.Current;
                return signal.State == state && (state == ControlState.Rest ||
                    Mathf.Abs((state == ControlState.Down ? signal.Intensity2 : signal.Intensity1) - intensity) < .003f);
            }, 5f, "processed " + state + " signal");
            // Keep exactly the same projection on the UI before manual simulation steps.
            yield return null;
        }

        static void Step(LevelController controller, float seconds)
        {
            float remaining = seconds;
            while (remaining > .000001f)
            {
                float dt = Mathf.Min(StepSeconds, remaining);
                controller.Simulation.Step(RostokApp.Instance.Signals.Current, dt);
                controller.World.UpdateCorridor(controller.Simulation, dt);
                remaining -= dt;
            }
        }

        static void AdvanceUntil(LevelController controller, Func<bool> condition, float limit, string description)
        {
            int guard = Mathf.CeilToInt(limit / StepSeconds);
            while (!condition() && guard-- > 0) Step(controller, StepSeconds);
            Require(condition(), "Could not stage " + description);
        }

        IEnumerator Capture(LevelController controller, string name, int spotIndex)
        {
            Time.timeScale = 0f;
            var sim = controller.Simulation;
            var point = controller.World.Point(sim.Flight.X, sim.Flight.Y);
            // Invoke the same robot pose path as gameplay, including capsule reach and an empty claw.
            Invoke(controller, "SyncVisuals", 1f);
            Invoke(controller, "SyncVisuals", 1f); // Reach is assigned after Apply; settle that pose before the frozen shot.
            controller.World.FollowCamera?.Snap(point);
            controller.World.Sync(sim, 1f);
            controller.DebugRefreshHud();
            yield return null;
            controller.DebugRefreshHud();
            yield return new WaitForEndOfFrame();
            var signal = RostokApp.Instance.Signals.Current;
            var shot = new Shot
            {
                room = controller.Spec.Id, controllerPhase = controller.PhaseName,
                mode = sim.CurrentMode.ToString(), source = RostokApp.Instance.Settings.Source.ToString(),
                nearGripIndex = sim.NearGripIndex, activeGripIndex = sim.ActiveGripIndex,
                gripProgress = sim.GripProgress, gripEntryProgress = sim.GripEntryProgress,
                gripForce = sim.GripForce, gripBandMin = sim.GripBandMin, gripBandMax = sim.GripBandMax,
                pauseProgress = sim.PauseProgress, isPaused = sim.IsPaused, simulationSeconds = sim.Time,
                capsuleAvailable = sim.IsCapsuleAvailable(spotIndex), capsuleTaken = sim.GripTaken[spotIndex],
                x = sim.Flight.X, y = sim.Flight.Y, seedsCollected = sim.Result.SeedsCollected,
                seedsGripped = sim.Result.SeedsGripped, capsuleCracks = sim.Result.CapsuleCracks,
                capsulesMissed = sim.Result.CapsulesMissed, activeForceChannel = sim.ActiveForceChannel,
                forceBandMin = sim.ForceBandMin, forceBandMax = sim.ForceBandMax, forceProgress = sim.ForceProgress,
                forwardSpeedScale = sim.ForwardSpeedScale, clawEmpty = controller.World.Robot && !controller.World.Robot.HasPayload
            };
            if (controller.World.SceneCamera && controller.World.Robot)
                shot.robotViewport = controller.World.SceneCamera.WorldToViewportPoint(controller.World.Robot.transform.position);
            SaveShot(controller.GetComponent<UiRoot>(), name, shot, signal);
        }

        IEnumerator Capture(TutorialController controller, string name)
        {
            Time.timeScale = 0f;
            var runner = Read<TutorialRunner>(controller, "_tutorial");
            var flight = Read<FlightModel>(controller, "_flight");
            yield return Until(() => Read<LessonCaptionView>(controller, "_caption").resolvedStyle.opacity > .99f, 2f, "tutorial caption fade");
            Invoke(controller, "SyncVisuals", 1f);
            controller.Camera?.Snap(controller.transform.position + new Vector3(flight.X, flight.Y, 0));
            yield return null;
            Invoke(controller, "SyncVisuals", .2f);
            yield return new WaitForEndOfFrame();
            var signal = RostokApp.Instance.Signals.Current;
            var shot = new Shot
            {
                room = "tutorial-lesson-6", controllerPhase = Read<object>(controller, "_phase").ToString(),
                mode = runner.GripActive ? "Grip" : "Flight", source = RostokApp.Instance.Settings.Source.ToString(),
                nearGripIndex = runner.GripCracked || runner.GripProgress >= 1f ? -1 : 0,
                activeGripIndex = runner.GripActive ? 0 : -1,
                gripProgress = runner.GripProgress, gripEntryProgress = runner.GripEntryProgress,
                gripForce = runner.GripForce, gripBandMin = runner.GripBandMin, gripBandMax = runner.GripBandMax,
                capsuleAvailable = !runner.GripCracked && runner.GripProgress < 1f, capsuleTaken = runner.GripProgress >= 1f,
                x = flight.X, y = flight.Y, seedsCollected = runner.GripProgress >= 1f ? 1 : 0,
                seedsGripped = runner.GripProgress >= 1f ? 1 : 0, capsuleCracks = runner.CapsulesCracked
            };
            SaveShot(controller.GetComponent<UiRoot>(), name, shot, signal);
        }

        void SaveShot(UiRoot ui, string name, Shot shot, ProcessedSignal signal)
        {
            var bounds = ui.Safe.worldBound;
            var g1 = ui.Gauges.Q<VisualElement>(className: "gauge--up");
            var g2 = ui.Gauges.Q<VisualElement>(className: "gauge--down");
            shot.firstGaugeLeft = g1.worldBound.center.x < bounds.center.x;
            shot.secondGaugeRight = g2.worldBound.center.x > bounds.center.x;
            shot.safeGauges = bounds.Contains(g1.worldBound.min) && bounds.Contains(g1.worldBound.max) &&
                bounds.Contains(g2.worldBound.min) && bounds.Contains(g2.worldBound.max);
            Require(shot.firstGaugeLeft && shot.secondGaugeRight && shot.safeGauges, "gauge edges and safe area");
            shot.controlState = signal.State.ToString(); shot.intensity1 = signal.Intensity1; shot.intensity2 = signal.Intensity2;
            shot.amplitude1 = signal.Smoothed1; shot.amplitude2 = signal.Smoothed2;
            shot.width = Screen.width; shot.height = Screen.height; shot.file = name + ".png";
            shot.seedGrippedEvents = _seedGrippedEvents; shot.capsuleCrackedEvents = _capsuleCrackedEvents;
            shot.capsuleRegrownEvents = _capsuleRegrownEvents; shot.lastEventIndex = _lastEventIndex;
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            Require(texture.width == _manifest.requestedWidth && texture.height == _manifest.requestedHeight, "native screenshot dimensions");
            File.WriteAllBytes(Path.Combine(_folder, shot.file), texture.EncodeToPNG());
            Destroy(texture);
            _manifest.shots.Add(shot); WriteManifest();
            Debug.Log("[GripCapture] " + JsonUtility.ToJson(shot));
        }

        static IEnumerator Until(Func<bool> condition, float timeout, string description)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("Grip capture timed out: " + description);
                yield return null;
            }
        }

        static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Grip capture: " + description);
        }

        void SnapshotPreferences()
        {
            foreach (string key in new[] { "rostok.settings.v1", "rostok.progress.v1", "rostok.meta.v1" })
                _strings[key] = (PlayerPrefs.HasKey(key), PlayerPrefs.GetString(key));
            foreach (string room in LevelCatalog.Ids)
                foreach (string suffix in new[] { "stars", "complete" })
                {
                    string key = "rostok.levels.v1." + room + "." + suffix;
                    _integers[key] = (PlayerPrefs.HasKey(key), PlayerPrefs.GetInt(key));
                }
        }

        void RestorePreferences()
        {
            if (_restored) return;
            _restored = true;
            foreach (var item in _strings)
                if (item.Value.existed) PlayerPrefs.SetString(item.Key, item.Value.value); else PlayerPrefs.DeleteKey(item.Key);
            foreach (var item in _integers)
                if (item.Value.existed) PlayerPrefs.SetInt(item.Key, item.Value.value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save();
        }

        void WriteManifest() => File.WriteAllText(Path.Combine(_folder, "capture-manifest.json"), JsonUtility.ToJson(_manifest, true));
        void OnApplicationQuit() => RestorePreferences();
    }
}
