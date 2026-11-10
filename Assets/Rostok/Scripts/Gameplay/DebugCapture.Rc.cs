using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using Rostok.UI;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        bool _rcOnly;
        string _rcMetaBackup;
        bool _rcHadMeta;
        readonly Dictionary<string, (bool exists, int value)> _rcLevelBackup = new Dictionary<string, (bool, int)>();
        [Serializable] sealed class RcTiming
        {
            public string method = "Runtime signal pilot; no teleport or completion writes. Menu and diagnostic loss excluded; screenshot time counts if the simulation is running.";
            public float calibrationSeconds, tutorialSeconds, introSeconds, sessionSeconds;
            public List<RcLevelTiming> levels = new List<RcLevelTiming>();
        }
        [Serializable] sealed class RcLevelTiming
        {
            public string id; public float seconds, firstChannelSeconds, secondChannelSeconds;
            public int seeds, anchors, gates, flowers, commands, wallBumps;
            public int seedsTotal, gripped, capsulesMissed, capsuleCracks;
            public float reactionDelaySeconds, presentationSeconds;
        }
        readonly RcTiming _rcTiming = new RcTiming();

        void BackupRcPreferences()
        {
            if (!_rcOnly) return;
            _rcHadMeta = PlayerPrefs.HasKey("rostok.meta.v1");
            _rcMetaBackup = PlayerPrefs.GetString("rostok.meta.v1", "");
            PlayerPrefs.DeleteKey("rostok.meta.v1");
            foreach(var key in new[]{"rostok.station.lesson.Grip","rostok.station.lesson.Gate","rostok.station.lesson.Water","rostok.notebook.seenAchievements","rostok.notebook.seenMissions"})
                _rcLevelBackup[key]=(PlayerPrefs.HasKey(key),PlayerPrefs.GetInt(key));
            foreach (var id in LevelCatalog.Ids) foreach (var suffix in new[] { "stars", "complete" })
            {
                string key = "rostok.levels.v1." + id + "." + suffix;
                _rcLevelBackup[key] = (PlayerPrefs.HasKey(key), PlayerPrefs.GetInt(key));
                PlayerPrefs.DeleteKey(key);
            }
        }
        void RestoreRcPreferences()
        {
            if (!_rcOnly) return;
            if (_rcHadMeta) PlayerPrefs.SetString("rostok.meta.v1", _rcMetaBackup); else PlayerPrefs.DeleteKey("rostok.meta.v1");
            foreach(var key in new[]{"rostok.station.lesson.Grip","rostok.station.lesson.Gate","rostok.station.lesson.Water","rostok.notebook.seenAchievements","rostok.notebook.seenMissions"})
                _rcLevelBackup[key]=(PlayerPrefs.HasKey(key),PlayerPrefs.GetInt(key));
            foreach (var pair in _rcLevelBackup)
                if (pair.Value.exists) PlayerPrefs.SetInt(pair.Key, pair.Value.value); else PlayerPrefs.DeleteKey(pair.Key);
        }

        IEnumerator RunRc()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-rostokM7Scroll") >= 0) { yield return RunM7Scroll(); yield break; }
            if (Array.IndexOf(args, "-rostokM5Quick") >= 0) { yield return RunM5Quick(); yield break; }
            if (Array.IndexOf(args, "-rostokM5A") >= 0) { yield return RunM5Addendum(); yield break; }
            if (Array.IndexOf(args, "-rostokM5") >= 0) { yield return RunM5(); yield break; }
            if (Array.IndexOf(args, "-rostokRcIntros") >= 0) { yield return RcIntrosOnly(); yield break; }
            if (Array.IndexOf(args, "-rostokRcSelection") >= 0) { yield return RcSelectionOnly(); yield break; }
            if (Array.IndexOf(args, "-rostokRcTutorial") >= 0) { yield return RcTutorialOnly(); yield break; }
            if (Array.IndexOf(args, "-rostokRcPattern") >= 0) { yield return RcPattern(); yield break; }
            if (Array.IndexOf(args, "-rostokRcLoss") >= 0) { yield return RcLevelLoss(); yield break; }
            AttachSource();
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.HealthyHand = HealthyHand.Right;
            app.Settings.CoContraction = CoContractionMode.Stand;
            app.Settings.Channels = new ChannelSettings();
            app.SaveSettings(); AttachSource();
            yield return Capture("01_menu");
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu, "RC main menu missing");
            yield return Confirm();
            float calibrationStarted = Time.realtimeSinceStartup;
            yield return FirstRunCalibration(menu);
            _rcTiming.calibrationSeconds = Time.realtimeSinceStartup - calibrationStarted;
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<TutorialController>(), 8, "tutorial after calibration");
            yield return new WaitForSecondsRealtime(.5f);
            yield return RcTutorial(false);
            var tutorial = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            yield return Confirm();
            yield return Until(() => Read<object>(tutorial, "_phase").ToString() == "Difficulty", 5, "mode after real tutorial");
            yield return Capture("20_mode_choice");
            while (tutorial.DifficultySigns.Index != 1) yield return Tap(1 < tutorial.DifficultySigns.Index);
            yield return Confirm();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<LevelController>(), 8, "first room after mode");
            for (int i = 0; i < LevelCatalog.Ids.Count; i++)
            {
                var level = UnityEngine.Object.FindFirstObjectByType<LevelController>();
                AttachSource(); SetIntent(0, 0);
                float introStarted = Time.realtimeSinceStartup;
                yield return Until(() => level.Spec != null, 8, "room initialized");
                if (level.PhaseName == "Intro")
                {
                    yield return new WaitForSecondsRealtime(.7f);
                    RcRequireIntroLayout(level.GetComponent<UiRoot>());
                    yield return Capture("3" + i + "_" + level.Spec.Id + "_00_intro");
                }
                yield return Until(() => level.IsPlaying, 15, "playing room");
                _rcTiming.introSeconds += Time.realtimeSinceStartup - introStarted;
                Require(level.Spec.Id == LevelCatalog.Ids[i], "Room order changed");
                yield return RcPlayLevel(level, "3" + i + "_" + level.Spec.Id);
                yield return RcChooseLevelRow(level, i + 1 == LevelCatalog.Ids.Count ? "Итоги занятия" : "Дальше");
                if (i + 1 < LevelCatalog.Ids.Count)
                    yield return Until(() => UnityEngine.Object.FindFirstObjectByType<LevelController>() != level, 8, "next room scene");
            }
            var final = UnityEngine.Object.FindFirstObjectByType<LevelController>();
            Require(final.PhaseName == "SessionResults", "Three-room flow did not reach session results");
            yield return Capture("40_session_results_right");
            app.Settings.HealthyHand = HealthyHand.Left; app.SaveSettings(); AttachSource();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("41_session_results_left");
            yield return RcChooseLevelRow(final, "В главное меню");
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>(), 8, "menu after session");
            menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            yield return new WaitForSecondsRealtime(.6f);
            menu.OpenMetaNotebook(); yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("42_notebook_left");
            menu.ShowMetaMissions(); yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("43_missions_left");
            yield return Tap(false); yield return Capture("44_missions_next_left");
            menu.ShowMetaAchievements(); yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("45_achievements_left");
            app.Settings.HealthyHand = HealthyHand.Right; app.SaveSettings(); AttachSource();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("46_achievements_right");
            menu.ShowMetaMissions(); yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("47_missions_right");
            menu.MetaNotebook.List.Select(0); yield return Confirm();
            menu.MetaNotebook.List.Select(0); yield return Confirm();
            yield return RcSettings(menu);
            yield return SelectSign(menu, "Выйти");
            yield return Capture("60_exit_ready");
            bool quitRequested = false;
            Func<bool> deferQuit = () => { quitRequested = true; return false; };
            Application.wantsToQuit += deferQuit;
            yield return Confirm();
            Application.wantsToQuit -= deferQuit;
            Require(quitRequested, "Exit sign did not request application quit");
            _rcTiming.sessionSeconds = _rcTiming.calibrationSeconds + _rcTiming.tutorialSeconds + _rcTiming.introSeconds;
            foreach (var room in _rcTiming.levels) _rcTiming.sessionSeconds += room.seconds + room.presentationSeconds;
            File.WriteAllText(Path.Combine(_folder, "session-timing.json"), JsonUtility.ToJson(_rcTiming, true));
            Debug.Log("[RostokRC] runtime session seconds=" + _rcTiming.sessionSeconds);
        }

        static void RcRequireIntroLayout(UiRoot ui)
        {
            Require(HintOverlay.Active != null, "Intro card did not attach");
            var card = ui.Root.Q("hint-card");
            Require(card != null, "Intro card element is missing");
            var safe = ui.Safe.worldBound; var bounds = card.worldBound;
            Require(bounds.xMin >= safe.xMin - 1 && bounds.yMin >= safe.yMin - 1 &&
                bounds.xMax <= safe.xMax + 1 && bounds.yMax <= safe.yMax + 1, "Intro card outside safe area");
            Require(Vector2.Distance(bounds.center, safe.center) <= 2f, "Intro card not centered");
            Require(Mathf.Abs(bounds.width - Mathf.Min(980f, safe.width - 48f)) <= 2f &&
                Mathf.Abs(bounds.height - Mathf.Min(680f, safe.height - 48f)) <= 2f, "Intro card size collapsed");
            Require(HintOverlay.Active.Player.worldBound.height > 160f, "Intro diagram collapsed");
        }

        IEnumerator RcIntrosOnly()
        {
            AttachSource();
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.CoContraction = CoContractionMode.Stand;
            app.Settings.Channels = new ChannelSettings();
            app.SaveSettings(); AttachSource(); SetIntent(0, 0);
            LevelIntroCard.BeginSession();
            foreach (var id in LevelCatalog.Ids)
            {
                LevelSession.SelectedId = id; LevelSession.ShowSelection = false;
                SceneManager.LoadScene(LevelSession.SceneName);
                yield return null;
                yield return Until(() => FindFirstObjectByType<LevelController>()?.PhaseName == "Intro", 10, "fresh room intro");
                var level = FindFirstObjectByType<LevelController>();
                AttachSource(); SetIntent(0, 0);
                yield return new WaitForSecondsRealtime(.7f);
                RcRequireIntroLayout(level.GetComponent<UiRoot>());
                yield return Capture(id + "_intro_early");
                yield return new WaitForSecondsRealtime(2.8f);
                RcRequireIntroLayout(level.GetComponent<UiRoot>());
                yield return Capture(id + "_intro_action");
                yield return Until(() => level.IsPlaying, 15, "intro automatic completion");
            }
        }

        IEnumerator RcSelectionOnly()
        {
            AttachSource();
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.CoContraction = CoContractionMode.Stand;
            app.Settings.Channels = new ChannelSettings();
            // Presentation fixture unlocks the room menu; the common RC backup restores progress.
            app.Progress.TutorialCompleted = true;
            app.SaveSettings(); AttachSource(); SetIntent(0, 0);
            LevelSession.OpenSelection();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<LevelController>(), 8, "room selection scene");
            var controller = UnityEngine.Object.FindFirstObjectByType<LevelController>();
            yield return Until(() => controller.PhaseName == "Selection" && controller.Spec != null, 5, "room selection initialized");
            foreach (var hand in new[] { HealthyHand.Right, HealthyHand.Left })
            {
                app.Settings.HealthyHand = hand; app.SaveSettings(); AttachSource(); SetIntent(0, 0);
                yield return new WaitForSecondsRealtime(.8f);
                Require(controller.PhaseName == "Selection", "Room menu unexpectedly opened gameplay");
                Require(controller.World.LevelSigns && controller.World.LevelSigns.Current != null, "Room selection signs missing");
                yield return Capture(hand == HealthyHand.Right ? "selection_right" : "selection_left");
            }
        }

        IEnumerator RcTutorialOnly()
        {
            AttachSource();
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.HealthyHand = HealthyHand.Right;
            app.Settings.CoContraction = CoContractionMode.Stand;
            app.Settings.Channels = new ChannelSettings();
            app.SaveSettings(); AttachSource();
            yield return Capture("01_menu");
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu, "Tutorial reshoot main menu missing");
            yield return Confirm();
            float calibrationStarted = Time.realtimeSinceStartup;
            yield return FirstRunCalibration(menu);
            _rcTiming.calibrationSeconds = Time.realtimeSinceStartup - calibrationStarted;
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<TutorialController>(), 8, "tutorial reshoot after calibration");
            yield return new WaitForSecondsRealtime(.5f);
            yield return RcTutorial(false);
            _rcTiming.sessionSeconds = _rcTiming.calibrationSeconds + _rcTiming.tutorialSeconds;
            File.WriteAllText(Path.Combine(_folder, "session-timing.json"), JsonUtility.ToJson(_rcTiming, true));
        }

        IEnumerator RcTutorial(bool pattern)
        {
            var app = RostokApp.Instance;
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            Require(controller, "Tutorial controller missing");
            yield return Capture(pattern ? "pattern_intro" : "06_tutorial_intro");
            yield return Confirm();
            var runner = Read<TutorialRunner>(controller, "_tutorial");
            var captured = new HashSet<string>();
            var visited = new HashSet<string>();
            int last = -1;
            float began = Time.unscaledTime, lessonBegan = began, deadline = Time.realtimeSinceStartup + 230;
            float bandIntent = pattern ? .8f : .42f;
            float bandSecondSeenAt = -1f;
            while (Time.realtimeSinceStartup < deadline)
            {
                AttachSource();
                string phase = Read<object>(controller, "_phase").ToString();
                var flight = Read<FlightModel>(controller, "_flight");
                if (last != runner.Index) { last = runner.Index; lessonBegan = Time.unscaledTime; }
                float elapsed = Time.unscaledTime - lessonBegan;
                if (phase == "Lesson")
                {
                    var lesson = runner.Current; visited.Add(lesson.Id);
                    switch (lesson.Kind)
                    {
                        case LessonKind.Explore:
                            if (elapsed < .6f) SetIntent(pattern ? 1 : .7f, 0);
                            else if (elapsed < .9f) SetIntent(0, 0);
                            else if (elapsed < 1.6f) SetIntent(0, pattern ? 1 : .7f);
                            else SetIntent(0, 0);
                            break;
                        case LessonKind.ReachHeight:
                            SteerTo(flight, runner.TargetY, 1.2f);
                            if (pattern) BoostGestureIntent();
                            break;
                        case LessonKind.HoldRest: SetIntent(0, 0); break;
                        case LessonKind.HoldBand:
                            bool up = lesson.Channel == ControlState.Up;
                            if (pattern)
                            {
                                float actual = up ? app.Signals.Current.Smoothed1 : app.Signals.Current.Smoothed2;
                                bandIntent = Mathf.Clamp(bandIntent + (.43f - actual) * Time.unscaledDeltaTime * .45f, .1f, 1);
                            }
                            SetIntent(up ? bandIntent : 0, up ? 0 : bandIntent);
                            if (runner.BandSecondHalf && bandSecondSeenAt < 0f) bandSecondSeenAt = Time.unscaledTime;
                            if (runner.BandSecondHalf && Time.unscaledTime - bandSecondSeenAt >= .5f &&
                                controller.GetComponent<UiRoot>().Safe.Q<Label>(className: "caption__text")?.text == lesson.Instruction &&
                                captured.Add("band-second"))
                                yield return Capture(pattern ? "pattern_band_second" : "14_force_second_channel");
                            break;
                        case LessonKind.Grip:
                            PilotTutorialGrip(runner, elapsed);
                            if (runner.GripActive && runner.GripProgress > .15f && captured.Add("grip-filling"))
                                yield return Capture(pattern ? "pattern_grip_filling" : "16_grip_filling");
                            break;
                        case LessonKind.Deliver:
                            SteerTo(flight, flight.Route.CenterAt(Mathf.Min(flight.Route.Length, flight.X + .55f)), 1.4f);
                            if (pattern) BoostGestureIntent();
                            if (flight.X > 7.8f && Read<int>(controller, "_storedTrainingSeeds") > 0 && captured.Add("delivery-middle"))
                                yield return Capture(pattern ? "pattern_delivery_middle" : "18_delivery_middle");
                            break;
                    }
                    if (elapsed > .32f && captured.Add(lesson.Id))
                        yield return Capture((pattern ? "pattern_lesson_" : "1" + runner.Index + "_lesson_") + lesson.Id);
                    if (pattern) Require(app.Signals.Current.State != ControlState.Both, "Two gestures emitted action 3");
                }
                else
                {
                    SetIntent(0, 0);
                    if (phase == "Results") break;
                    Require(phase != "Paused", "Tutorial signal pilot opened pause");
                    if (phase == "LessonDone" && runner.Current?.Kind == LessonKind.Grip && captured.Add("seed-gripped"))
                    {
                        Require(runner.GripProgress >= 1f, "Grip lesson completed without a seed");
                        yield return Capture(pattern ? "pattern_seed_gripped" : "17_seed_gripped");
                    }
                }
                yield return null;
            }
            Require(runner.Finished && visited.Count == 7 && Read<object>(controller, "_phase").ToString() == "Results", "Seven signal lessons did not complete");
            Require(captured.Contains("band-second"), "Second channel force exercise missing");
            _rcTiming.tutorialSeconds = Time.unscaledTime - began;
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture(pattern ? "pattern_tutorial_results" : "19_tutorial_results");
        }

        IEnumerator RcChooseLevelRow(LevelController controller, string label)
        {
            var list = Read<TagList>(controller, "_choices");
            Require(list != null, "Level notebook choices missing");
            int index = -1;
            for (int i = 0; i < list.Items.Count; i++) if (list.Items[i].Label.text == label) index = i;
            Require(index >= 0, "Level notebook row missing: " + label);
            while (list.Index != index) yield return Tap(index < list.Index);
            yield return Confirm();
        }

        IEnumerator RcSettings(MainMenuScreen menu)
        {
            yield return SelectSign(menu, "Настройки"); yield return Confirm();
            yield return Capture("50_settings_sections");
            yield return RcSelectSettings(menu, "Удобство"); yield return Confirm();
            yield return RcSelectSettings(menu, "Здоровая рука");
            yield return Capture("51_hand_right");
            yield return Confirm(); yield return Tap(true); yield return Confirm();
            Require(RostokApp.Instance.Settings.HealthyHand == HealthyHand.Left, "Hand setting did not select Left");
            yield return Capture("52_hand_left");
            yield return RcSelectSettings(menu, "Графика");
            yield return Capture("53_quality_high");
            yield return Confirm(); yield return Tap(false); yield return Confirm();
            Require(RostokApp.Instance.Settings.GraphicsQuality == GraphicsQualityLevel.Economy, "Economy setting failed");
            yield return Capture("54_quality_economy");
            yield return RcSelectSettings(menu, "Назад к разделам"); yield return Confirm();
            yield return RcSelectSettings(menu, "Управление"); yield return Confirm();
            yield return RcSelectSettings(menu, "Жесты СПППР");
            yield return Capture("55_six_gestures");
            yield return Confirm(); yield return Tap(true); yield return Confirm();
            Require(RostokApp.Instance.Settings.PatternGestures == 2, "Two-gesture setting failed");
            yield return Capture("56_two_gestures");
            yield return Confirm(); yield return Tap(true); yield return Confirm();
            Require(RostokApp.Instance.Settings.PatternGestures == 6, "Six-gesture setting failed");
            yield return Capture("57_six_gestures_saved");
            yield return RcSelectSettings(menu, "Назад к разделам"); yield return Confirm();
            yield return RcSelectSettings(menu, "Назад в меню"); yield return Confirm();
        }
        IEnumerator RcSelectSettings(MainMenuScreen menu, string label)
        {
            var list = SettingsList(menu); int index = -1;
            for (int i = 0; i < list.Items.Count; i++) if (list.Items[i].Label.text == label) index = i;
            Require(index >= 0, "Settings row missing: " + label);
            while (list.Index != index) yield return Tap(index < list.Index);
            yield return new WaitForSecondsRealtime(.2f);
        }

        IEnumerator RcPattern()
        {
            var app = RostokApp.Instance;
            _selectedSourceMode = true;
            app.Settings.Source = SignalSourceKind.PatternStreamEmulator;
            app.Settings.PatternGestures = 2;
            app.Settings.Channels = new ChannelSettings();
            app.SaveSettings(); Time.timeScale = 1;
            SceneManager.LoadScene("Tutorial");
            yield return new WaitForSecondsRealtime(1);
            yield return RcTutorial(true);
            yield return Confirm();
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            yield return Until(() => Read<object>(controller, "_phase").ToString() == "Difficulty", 5, "two-gesture mode choice");
            while (controller.DifficultySigns.Index != 1) yield return Tap(1 < controller.DifficultySigns.Index);
            yield return Confirm();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<LevelController>(), 8, "two-gesture room");
            var level = UnityEngine.Object.FindFirstObjectByType<LevelController>();
            yield return Until(() => level.Spec != null && level.IsPlaying, 5, "two-gesture room initialized");
            Require(!level.Spec.Action3Available, "Two-gesture level still requires action 3");
            yield return RcPlayLevel(level, "pattern_seed-hall");
            Require(app.Signals.PatternStream.Decoder.PacketsAccepted > 0, "Two-gesture flow did not use packet decoder");
            File.WriteAllText(Path.Combine(_folder, "session-timing.json"), JsonUtility.ToJson(_rcTiming, true));
        }

        IEnumerator RcLevelLoss()
        {
            _selectedSourceMode = true;
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.HostEmg; app.SaveSettings();
            LevelSession.SelectedId = "seed-hall"; LevelSession.ShowSelection = false;
            SceneManager.LoadScene(LevelSession.SceneName);
            yield return new WaitForSecondsRealtime(.7f);
            var level = UnityEngine.Object.FindFirstObjectByType<LevelController>();
            yield return Until(() => level.Spec != null && level.Simulation != null, 5, "signal loss room initialized");
            var source = new HostEmgSource(); app.Signals.UseSource(source);
            long sequence = 1;
            float until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until)
            { source.Push(160, 0, sequence++, Time.realtimeSinceStartup * 1000); yield return null; }
            yield return new WaitForSecondsRealtime(.4f);
            Require(app.Signals.Connection.Holding && !app.Signals.Connection.Paused, "Short level loss must hold");
            Require(Mathf.Abs(app.Signals.Raw.Channel1 - 160f / 255f) < .001f, "Short level loss changed held amplitude");
            yield return Capture("loss_01_short_hold");
            yield return new WaitForSecondsRealtime(1.3f);
            Require(app.Signals.Connection.Paused && Time.timeScale == 0, "Long level loss failed to pause");
            float time = level.Simulation.Time, x = level.Simulation.Flight.X;
            yield return Capture("loss_02_paused");
            yield return new WaitForSecondsRealtime(.5f);
            Require(level.Simulation.Time == time && level.Simulation.Flight.X == x, "Level advanced during lost signal");
            bool countdown = false; until = Time.realtimeSinceStartup + 1.6f; float next = 0;
            while (Time.realtimeSinceStartup < until)
            {
                if (Time.realtimeSinceStartup >= next)
                { source.Push(0, 0, sequence++, Time.realtimeSinceStartup * 1000); next = Time.realtimeSinceStartup + .09f; }
                if (!countdown && app.Signals.Connection.Paused && app.Signals.Connection.ResumeRemaining < .7f)
                { yield return Capture("loss_03_countdown"); countdown = true; }
                yield return null;
            }
            Require(countdown && !app.Signals.Connection.Paused && Time.timeScale == 1 && level.Simulation.Time > time, "Fresh level stream failed to resume");
            yield return Capture("loss_04_resumed");
            app.Settings.Source = SignalSourceKind.ChannelEmulator; app.SaveSettings();
        }
    }
}
