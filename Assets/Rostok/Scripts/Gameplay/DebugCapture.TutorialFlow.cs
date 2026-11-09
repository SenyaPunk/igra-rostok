using System;
using System.Collections;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        bool _flowOnly;

        bool _gripPilotInMode;
        float _gripPilotForceIntent, _gripPilotSettleUntil;

        void PilotTutorialGrip(TutorialRunner tutorial, float elapsed)
        {
            var app = RostokApp.Instance;
            bool pattern = app.Signals.Source is PatternStreamSource;
            if (!tutorial.GripActive)
            {
                _gripPilotInMode = false;
                if (tutorial.Current.UseHoverEntry || tutorial.GripCracked) SetIntent(0, 0);
                else { float command = elapsed % 2f < .55f ? (pattern ? 1f : .65f) : 0f; SetIntent(command, command); }
                return;
            }
            if (!_gripPilotInMode)
            {
                _gripPilotInMode = true;
                _gripPilotSettleUntil = Time.unscaledTime + .3f;
                _gripPilotForceIntent = pattern ? .82f : .58f;
            }
            if (Time.unscaledTime < _gripPilotSettleUntil) { SetIntent(0, 0); return; }
            float target = (tutorial.GripBandMin + tutorial.GripBandMax) * .5f;
            _gripPilotForceIntent = Mathf.Clamp(_gripPilotForceIntent + (target - app.Signals.Current.Intensity2) * Time.unscaledDeltaTime * .6f,
                pattern ? .61f : .2f, 1f);
            SetIntent(0, _gripPilotForceIntent);
        }


        /// <summary>Runtime chain acceptance: real lessons and signal confirmations, without lesson completion writes or teleport.</summary>
        IEnumerator RunTutorialFlow()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            AttachSource();
            yield return Capture("01_menu");
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu, "Main menu missing before tutorial flow");
            yield return SelectSign(menu, "Настройки");
            yield return Confirm();
            yield return Capture("04_settings");
            yield return BackSignal();
            var app = RostokApp.Instance;
            app.Progress.CalibrationOffered = true;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.Channels = new ChannelSettings();
            app.SaveSettings();
            SetIntent(0f, 0f);
            SceneManager.LoadScene("Tutorial");
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<TutorialController>(), 8f, "Tutorial scene");
            yield return new WaitForSecondsRealtime(.4f);
            AttachSource();
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            Require(Read<object>(controller, "_phase").ToString() == "Intro", "flow must start at tutorial intro");
            yield return Confirm();
            var runner = Read<TutorialRunner>(controller, "_tutorial");
            var visited = new HashSet<string>();
            var captured = new HashSet<string>();
            int lastLesson = -1;
            float lessonStarted = Time.unscaledTime;
            float deadline = Time.realtimeSinceStartup + 110f;
            while (Time.realtimeSinceStartup < deadline)
            {
                AttachSource();
                string phase = Read<object>(controller, "_phase").ToString();
                if (runner.Index != lastLesson)
                {
                    lastLesson = runner.Index;
                    lessonStarted = Time.unscaledTime;
                    Debug.Log("[RostokTutorialFlow] lesson=" + runner.Current?.Id);
                }
                var flight = Read<FlightModel>(controller, "_flight");
                float elapsed = Time.unscaledTime - lessonStarted;
                if (phase == "Lesson")
                {
                    var lesson = runner.Current;
                    visited.Add(lesson.Id);
                    switch (lesson.Kind)
                    {
                        case LessonKind.Explore:
                            if (elapsed < .45f) SetIntent(.7f, 0f);
                            else if (elapsed < .7f) SetIntent(0f, 0f);
                            else if (elapsed < 1.2f) SetIntent(0f, .7f);
                            else SetIntent(0f, 0f);
                            break;
                        case LessonKind.ReachHeight:
                            SteerTo(flight, runner.TargetY, 1.2f);
                            if (lesson.Id == "up" && elapsed > .3f && captured.Add("up"))
                                yield return Capture("07_lesson_up");
                            break;
                        case LessonKind.HoldRest:
                            SetIntent(0f, 0f);
                            break;
                        case LessonKind.HoldBand:
                            SetIntent(lesson.Channel == ControlState.Up ? .42f : 0f,
                                lesson.Channel == ControlState.Down ? .42f : 0f);
                            if (elapsed > .4f && captured.Add("band"))
                                yield return Capture("08_lesson_band");
                            break;
                        case LessonKind.Grip:
                            PilotTutorialGrip(runner, elapsed);
                            break;
                        case LessonKind.Deliver:
                            SteerTo(flight, flight.Route.CenterAt(Mathf.Min(flight.Route.Length, flight.X + .55f)), 1.4f);
                            if (flight.X > 7.8f && Read<int>(controller, "_storedTrainingSeeds") > 0 && captured.Add("delivery"))
                                yield return Capture("10_delivery_flight");
                            break;
                    }
                }
                else
                {
                    SetIntent(0f, 0f);
                    if (phase == "Results") break;
                    Require(phase != "Paused", "signal pilot unexpectedly opened pause");
                }
                yield return null;
            }
            Require(Read<object>(controller, "_phase").ToString() == "Results", "tutorial did not reach Results");
            Require(captured.Count == 3, "All tutorial documentation frames must be captured");
            Require(runner.Finished && visited.Count == 7, "must complete all seven lessons through signals");
            Require(app.Progress.TutorialCompleted, "real tutorial completion was not saved");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("01_tutorial_results");
            yield return Confirm();
            yield return Until(() => Read<object>(controller, "_phase").ToString() == "Difficulty", 6f, "difficulty notebook");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("02_difficulty");
            while (controller.DifficultySigns.Index != 1) yield return Tap(1 < controller.DifficultySigns.Index);
            yield return Confirm();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<LevelController>(), 8f, "first level scene");
            var level = UnityEngine.Object.FindFirstObjectByType<LevelController>();
            yield return Until(() => level.Spec != null && level.Simulation != null, 5f, "initialized first level");
            Require(SceneManager.GetActiveScene().name == LevelSession.SceneName && level.IsPlaying,
                "difficulty confirmation did not enter a playing level");
            Require(level.Spec.Id == "seed-hall" && app.Settings.Difficulty == DifficultyLevel.Normal,
                "difficulty selection must save Normal and launch seed-hall");
            SetIntent(0f, 0f);
            yield return Capture("03_first_level");
            Debug.Log("[RostokTutorialFlow] PASS: seven signal lessons -> Results -> Difficulty Normal -> seed-hall Playing");
        }
    }
}
