using System;
using System.Collections;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        IEnumerator RunContract()
        {
            yield return new WaitForSecondsRealtime(1);
            foreach (var hand in new[] { HealthyHand.Right, HealthyHand.Left })
            {
                var app = RostokApp.Instance;
                app.Settings.HealthyHand = hand;
                app.SaveSettings();
                Time.timeScale = 1f;
                SceneManager.LoadScene("MainMenu");
                yield return new WaitForSecondsRealtime(1);
                var prefix = hand == HealthyHand.Left ? "left" : "right";
                yield return Capture(prefix + "_menu");
                SceneManager.LoadScene("Tutorial");
                yield return new WaitForSecondsRealtime(1);
                CheckHandLayout(hand);
                yield return Capture(prefix + "_tutorial");
                SubmitPauseButton();
                yield return new WaitForSecondsRealtime(.2f);
                yield return Capture(prefix + "_pause");
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-rostokPattern2Contract") >= 0)
                yield return RunPatternTwo();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-rostokLossContract") >= 0)
                yield return RunSignalLoss();
        }
        IEnumerator RunSignalLoss()
        {
            _selectedSourceMode = true;
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.HostEmg; app.SaveSettings();
            SceneManager.LoadScene("Tutorial");
            yield return new WaitForSecondsRealtime(.6f);
            var source = new HostEmgSource(); app.Signals.UseSource(source);
            long sequence = 1;
            float until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until)
            { source.Push(160, 0, sequence++, Time.realtimeSinceStartup * 1000); yield return null; }
            yield return new WaitForSecondsRealtime(.4f);
            Require(app.Signals.Connection.Holding && !app.Signals.Connection.Paused, "Short loss must hold without pausing");
            Require(Mathf.Abs(app.Signals.Raw.Channel1 - 160f / 255f) < .001f, "Short loss changed the held sample");
            yield return Capture("signal_short_hold");
            yield return new WaitForSecondsRealtime(1.3f);
            Require(app.Signals.Connection.Paused && Time.timeScale == 0f, "Long loss must pause gameplay");
            yield return Capture("signal_lost_pause");
            bool countdown = false;
            until = Time.realtimeSinceStartup + 1.5f;
            float next = 0;
            while (Time.realtimeSinceStartup < until)
            {
                if (Time.realtimeSinceStartup >= next)
                { source.Push(0, 0, sequence++, Time.realtimeSinceStartup * 1000); next = Time.realtimeSinceStartup + .09f; }
                if (!countdown && app.Signals.Connection.Paused && app.Signals.Connection.ResumeRemaining < .7f)
                { yield return Capture("signal_return_countdown"); countdown = true; }
                yield return null;
            }
            Require(countdown && !app.Signals.Connection.Paused && Time.timeScale == 1f, "Fresh stream must resume after countdown");
            yield return Capture("signal_resumed");
            app.Settings.Source = SignalSourceKind.ChannelEmulator; app.SaveSettings();
        }
        IEnumerator RunPatternTwo()
        {
            var app = RostokApp.Instance;
            _selectedSourceMode = true;
            app.Settings.Source = SignalSourceKind.PatternStreamEmulator;
            app.Settings.PatternGestures = 2;
            app.SaveSettings();
            Time.timeScale = 1;
            SceneManager.LoadScene("Tutorial");
            yield return new WaitForSecondsRealtime(1);
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            yield return Confirm();
            var tutorial = Read<TutorialRunner>(controller, "_tutorial");
            float deadline = Time.realtimeSinceStartup + 210;
            float started = Time.unscaledTime;
            int last = -1;
            float bandIntent = .8f;
            bool filling = false, hooked = false, secondBand = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                var phase = Read<object>(controller, "_phase").ToString();
                var flight = Read<FlightModel>(controller, "_flight");
                if (last != tutorial.Index) { last = tutorial.Index; started = Time.unscaledTime; }
                float elapsed = Time.unscaledTime - started;
                if (phase == "Lesson")
                {
                    switch (tutorial.Current.Kind)
                    {
                        case LessonKind.Explore:
                            if (elapsed < .8f) SetIntent(1, 0);
                            else if (elapsed < 1.5f) SetIntent(0, 0);
                            else if (elapsed < 2.5f) SetIntent(0, 1);
                            else SetIntent(0, 0);
                            break;
                        case LessonKind.ReachHeight:
                            SteerTo(flight, tutorial.TargetY, 1.15f);
                            BoostGestureIntent();
                            break;
                        case LessonKind.HoldRest: SetIntent(0, 0); break;
                        case LessonKind.HoldBand:
                            bool up = tutorial.Current.Channel == ControlState.Up;
                            if (!up && !secondBand) { yield return new WaitForSecondsRealtime(.3f); yield return Capture("pattern2_band_second"); secondBand = true; }
                            float actual = up ? app.Signals.Current.Smoothed1 : app.Signals.Current.Smoothed2;
                            bandIntent = Mathf.Clamp(bandIntent + (.43f - actual) * Time.unscaledDeltaTime * .45f, .1f, 1);
                            SetIntent(up ? bandIntent : 0, up ? 0 : bandIntent);
                            break;
                        case LessonKind.Grip:
                            PilotTutorialGrip(tutorial, elapsed);
                            if (!filling && tutorial.GripEntryProgress > .25f && tutorial.GripEntryProgress < 1)
                            { yield return Capture("pattern2_grip_entry"); filling = true; }
                            break;
                        case LessonKind.Deliver:
                            SteerTo(flight, flight.Route.CenterAt(Mathf.Min(flight.Route.Length, flight.X + .55f)), 1.4f); BoostGestureIntent();
                            break;
                    }
                    Require(app.Signals.Current.State != ControlState.Both, "Pattern2 produced action 3");
                }
                else
                {
                    SetIntent(0, 0);
                    if (!hooked && tutorial.Current?.Kind == LessonKind.Grip && phase == "LessonDone")
                    { Require(tutorial.GripProgress >= 1f, "Grip lesson completed without seed"); yield return Capture("pattern2_seed_gripped"); hooked = true; }
                    if (phase == "Results")
                    {
                        Require(filling && hooked && secondBand, "Pattern2 grip frames missing");
                        Require(app.Signals.PatternStream.Decoder.PacketsAccepted > 0, "Pattern2 did not use emulator packets");
                        yield return new WaitForSecondsRealtime(.5f);
                        yield return Capture("pattern2_results");
                        yield break;
                    }
                }
                yield return null;
            }
            throw new TimeoutException("Pattern2 tutorial did not finish");
        }
        void BoostGestureIntent()
        {
            if (_intentUp > 0) SetIntent(Mathf.Lerp(.6f, 1, _intentUp), 0);
            else if (_intentDown > 0) SetIntent(0, Mathf.Lerp(.6f, 1, _intentDown));
        }
        static void CheckHandLayout(HealthyHand hand)
        {
            var ui = UnityEngine.Object.FindFirstObjectByType<UiRoot>();
            var bounds = ui.Safe.worldBound;
            var button = ui.Safe.Q<Button>(className: "pause-button");
            var g1 = ui.Gauges.Q<VisualElement>(className: "gauge--up");
            var g2 = ui.Gauges.Q<VisualElement>(className: "gauge--down");
            foreach (var element in new VisualElement[] { button, g1, g2 })
            {
                var rect = element.worldBound;
                Require(bounds.Contains(rect.min) && bounds.Contains(rect.max), "Touch control outside safe area");
            }
            Require(g1.worldBound.center.x < bounds.center.x, "Channel 1 must stay at the left edge");
            Require(g2.worldBound.center.x > bounds.center.x, "Channel 2 must stay at the right edge");
            Require(hand == HealthyHand.Left ? button.worldBound.center.x < bounds.center.x : button.worldBound.center.x > bounds.center.x,
                "Pause is on the wrong hand side");
            Require(!g1.worldBound.Overlaps(g2.worldBound), "Touch gauges overlap");
            Require(!button.worldBound.Overlaps(g1.worldBound) && !button.worldBound.Overlaps(g2.worldBound), "Pause overlaps a gauge");
        }
    }
}
