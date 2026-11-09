using System;
using System.Collections;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        // Acceptance scenario selects the input source using the shipped settings callbacks.
        IEnumerator SelectNotebook(MainMenuScreen menu, string label)
        {
            for (int n = 0; n < 25; n++)
            {
                var list = SettingsList(menu);
                if (list.Items[list.Index].Label.text == label) yield break;
                yield return Tap(false);
            }
            throw new InvalidOperationException("Notebook row missing: " + label);
        }

        IEnumerator SelectSign(MainMenuScreen menu, string label)
        {
            for (int i = 0; i < 6; i++)
            {
                if (menu.Signs.Current.Label.StartsWith(label, StringComparison.Ordinal)) yield break;
                var entries = Read<System.Collections.Generic.List<MenuEntry>>(menu.Signs, "_entries");
                int desired = entries.FindIndex(e => e.Label.StartsWith(label, StringComparison.Ordinal));
                Require(desired >= 0, "Missing main menu sign: " + label);
                yield return Tap(desired < menu.Signs.Index);
            }
            throw new InvalidOperationException("Sign missing: " + label);
        }

        IEnumerator EscapeBack()
        {
            // Headless-output captures have no OS focus. Isolate a synthetic keyboard
            // and allow its events while the player runs in the background.
            var background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return new WaitForSecondsRealtime(.25f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
            }
        }

        IEnumerator BackSignal()
        {
            SetIntent(0, 0);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 5, "rest before back");
            SetIntent(1, 1);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Both, 5, "action 3 before back");
            yield return new WaitForSecondsRealtime(2.15f);
            SetIntent(0, 0);
            yield return new WaitForSecondsRealtime(.8f);
        }

        IEnumerator RunControlTerms()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-rostokLargeText") >= 0)
            {
                RostokApp.Instance.Settings.Accessibility.LargeText = true;
                RostokApp.Instance.SaveSettings();
            }
            AttachSource();
            if (_difficultyChoiceOnly) yield return Capture("01_menu");
            yield return Tap(false); yield return Tap(false); yield return Confirm();
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu && Read<bool>(menu, "_settingsOpen"), "Settings did not open.");
            Require(SettingsList(menu).Index == 1, "Sections must initially select first content row.");
            yield return Capture("01_sections");
            yield return Confirm();
            yield return SelectNotebook(menu, "Источник сигнала");
            yield return Confirm();
            _selectedSourceMode = true;
            yield return Tap(true); // EMG -> Pattern using real SettingsScreen.OnAdjust.
            Require(RostokApp.Instance.Settings.Source == SignalSourceKind.PatternStreamEmulator, "Pattern source was not selected.");
            Require(ControlTerms.Current == ControlTerms.Pattern, "Source change did not update terms immediately.");
            if (!_capturePattern)
            {
                yield return Tap(true); // Pattern -> EMG using the same settings callback.
                _selectedSourceMode = false; AttachSource();
                Require(ControlTerms.Current == ControlTerms.Emg, "EMG terms did not refresh.");
            }
            yield return Confirm();
            yield return SelectNotebook(menu, "Калибровка");
            if (_capturePattern)
                Require(!SettingsList(menu).Items[SettingsList(menu).Index].Enabled, "Pattern calibration must be disabled.");
            yield return Capture("02_control_calibration");
            if (!_capturePattern)
            {
                yield return Confirm();
                var screen = Read<CalibrationScreen>(Read<SettingsScreen>(menu, "_settings"), "_calibration");
                Require(screen.IsOpen, "EMG calibration should open.");
                yield return Capture("02a_calibration_back");
                if (_difficultyChoiceOnly)
                {
                    Require(Read<TagList>(screen, "_backList").Items.Count == 2, "Settings calibration has no bypass.");
                    yield return MeasureCalibration(screen, "02b");
                }
                yield return BackSignal();
                Require(!screen.IsOpen, "Calibration Back should return to control settings.");
            }
            yield return BackSignal();
            Require(Read<bool>(menu, "_settingsOpen"), "First Back should return to sections.");
            Require(SettingsList(menu).Items[SettingsList(menu).Index].Label.text == "Управление", "Back did not return to sections.");
            yield return BackSignal();
            Require(!Read<bool>(menu, "_settingsOpen"), "Second Back should return to menu.");
            yield return Capture("03_menu_source");
            yield return SelectSign(menu, "Об игре"); yield return Confirm();
            Require(Read<bool>(menu, "_aboutOpen"), "About should open.");
            yield return Capture("03a_about");
            yield return Confirm();
            yield return Capture("03b_about_document");
            yield return BackSignal();
            Require(Read<bool>(menu, "_aboutOpen"), "Document Back should return to About contents.");
            yield return BackSignal();
            Require(!Read<bool>(menu, "_aboutOpen"), "About Back should return to menu.");
            if (_difficultyChoiceOnly && !_capturePattern)
            {
                RostokApp.Instance.Progress.CalibrationOffered = false;
                RostokApp.Instance.SaveProgress();
            }
            yield return SelectSign(menu, "Обучение"); yield return Confirm();
            if (!_capturePattern && Read<CalibrationScreen>(menu, "_calibration").IsOpen)
                yield return FirstRunCalibration(menu);
            yield return Until(() => SceneManager.GetActiveScene().name == "Tutorial", 12, "tutorial with selected source");
            SetIntent(0, 0); yield return new WaitForSecondsRealtime(.8f);
            yield return Capture("04_intro");
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            yield return BackSignal();
            Require(Read<object>(controller, "_phase").ToString() == "Paused", "Action 3 must open pause.");
            yield return Capture("05_pause");
            yield return EscapeBack();
            Require(Read<object>(controller, "_phase").ToString() == "Intro", "Input System Escape must resume pause.");
            yield return Confirm();
            var tutorial = Read<TutorialRunner>(controller, "_tutorial");
            int lastLesson = -1;
            float started = Time.unscaledTime, deadline = Time.realtimeSinceStartup + 210;
            bool explore = false, band = false, both = false;
            float bandIntent = _capturePattern ? .8f : .48f;
            while (Time.realtimeSinceStartup < deadline)
            {
                var phase = Read<object>(controller, "_phase").ToString();
                var flight = Read<FlightModel>(controller, "_flight");
                if (lastLesson != tutorial.Index) { lastLesson = tutorial.Index; started = Time.unscaledTime; }
                float elapsed = Time.unscaledTime - started;
                if (phase == "Lesson")
                {
                    switch (tutorial.Current.Kind)
                    {
                        case LessonKind.Explore:
                            if (!explore) { yield return Capture("06_lesson1"); explore = true; }
                            if (elapsed < .8f) SetIntent(1, 0);
                            else if (elapsed < 1.5f) SetIntent(0, 0);
                            else if (elapsed < 2.5f) SetIntent(0, 1);
                            else SetIntent(0, 0);
                            break;
                        case LessonKind.ReachHeight:
                            SteerTo(flight, tutorial.TargetY, 1.15f);
                            if (_capturePattern)
                            {
                                // Confidence is remapped by the real decoder before reaching the flight model.
                                if (_intentUp > 0) SetIntent(Mathf.Lerp(.60f, 1, _intentUp), 0);
                                else if (_intentDown > 0) SetIntent(0, Mathf.Lerp(.60f, 1, _intentDown));
                            }
                            break;
                        case LessonKind.HoldRest: SetIntent(0, 0); break;
                        case LessonKind.HoldBand:
                            if (!band)
                            {
                                SetIntent(0, 0);
                                // The caption starts at zero opacity when this lesson opens.
                                yield return Until(() => Read<LessonCaptionView>(controller, "_caption").resolvedStyle.opacity > .99f,
                                    2, "lesson 5 caption fade");
                                yield return Capture("07_lesson5");
                                band = true;
                            }
                            bool bandUp = tutorial.Current.Channel == ControlState.Up;
                            float actual = bandUp ? RostokApp.Instance.Signals.Current.Smoothed1 : RostokApp.Instance.Signals.Current.Smoothed2;
                            bandIntent = Mathf.Clamp(bandIntent + (.43f - actual) * Time.unscaledDeltaTime * .45f, .1f, 1);
                            SetIntent(bandUp ? bandIntent : 0, bandUp ? 0 : bandIntent);
                            break;
                        case LessonKind.CoActivationDemo:
                            if (elapsed % 3f < 1.35f) SetIntent(1, 1); else SetIntent(0, 0);
                            if (!both && RostokApp.Instance.Signals.Current.State == ControlState.Both)
                            {
                                yield return Capture("08_lesson6_turn"); both = true;
                            }
                            break;
                        case LessonKind.Deliver:
                            SteerTo(flight, flight.Route.CenterAt(Mathf.Min(flight.Route.Length, flight.X + .55f)), 1.4f);
                            if (_capturePattern)
                            {
                                if (_intentUp > 0) SetIntent(Mathf.Lerp(.6f, 1, _intentUp), 0);
                                else if (_intentDown > 0) SetIntent(0, Mathf.Lerp(.6f, 1, _intentDown));
                            }
                            break;
                    }
                }
                else
                {
                    SetIntent(0, 0);
                    if (phase == "Results")
                    {
                        Require(explore && band && both, "A required lesson was not captured.");
                        yield return new WaitForSecondsRealtime(.5f);
                        yield return Capture("09_results");
                        if (_capturePattern) Require(RostokApp.Instance.Signals.PatternStream.Decoder.PacketsAccepted > 0, "Pattern decoder was not used.");
                        int sessionsAtResults = RostokApp.Instance.Progress.SessionsPlayed;
                        yield return Confirm();
                        Require(Read<object>(controller, "_phase").ToString() == "Difficulty", "Results must proceed to choice.");
                        yield return new WaitForSecondsRealtime(.6f);
                        yield return Capture("10_choice");
                        yield return DifficultyModeScreenshots(controller);
                        Require(RostokApp.Instance.Progress.SessionsPlayed == sessionsAtResults, "Choice must not count the same training twice.");
                        yield break;
                    }
                }
                yield return null;
            }
            throw new TimeoutException("Control terms tutorial did not finish.");
        }
    }
}
