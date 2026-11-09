using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        // Explicit presentation fixture outside the lesson runner. Settings use real navigation;
        // the movie advances the shipped FlightModel at 30 simulation steps/s, without OS timing jitter.
        IEnumerator RunCorridorReveal()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            AttachSource();
            yield return Tap(false); yield return Tap(false); yield return Confirm();
            var menu = Object.FindFirstObjectByType<MainMenuScreen>();
            yield return SelectNotebook(menu, "Удобство"); yield return Confirm();
            var a = RostokApp.Instance.Settings.Accessibility;
            Require(!a.ShowCorridor, "New standard settings use proximity reveal.");
            yield return SelectNotebook(menu, "Крупный текст"); yield return Confirm();
            Require(a.ShowCorridor, "Large text defaults to a visible corridor.");
            yield return SelectNotebook(menu, "Всегда показывать коридор");
            yield return CaptureNotebook("01_comfort_large_default", menu);
            yield return Confirm();
            Require(!a.ShowCorridor && a.CorridorVisibilityChosen, "Signals can explicitly disable the accessibility default.");
            var saved = JsonUtility.FromJson<GameSettings>(PlayerPrefs.GetString(SettingsKey));
            Require(saved.Accessibility.CorridorVisibilityChosen && !saved.Accessibility.ShowCorridor,
                "Explicit choice survives settings JSON.");
            yield return CaptureNotebook("02_comfort_explicit_off", menu);
            yield return SelectNotebook(menu, "Крупный текст"); yield return Confirm();
            yield return SelectNotebook(menu, "Высокая контрастность"); yield return Confirm();
            Require(!a.ShowCorridor, "Later contrast change preserves the explicit choice.");
            yield return SelectNotebook(menu, "Всегда показывать коридор"); yield return Confirm();
            Require(a.ShowCorridor, "Signals can enable the corridor.");
            yield return CaptureNotebook("03_comfort_contrast_on", menu);
            a.HighContrast = a.LargeText = false; a.SetAlwaysShowCorridor(false);
            RostokApp.Instance.Settings.Difficulty = DifficultyLevel.Normal;
            RostokApp.Instance.SaveSettings();
            SetIntent(0, 0);

            SceneManager.LoadScene("Tutorial"); yield return new WaitForSecondsRealtime(.8f);
            var controller = Object.FindFirstObjectByType<TutorialController>();
            controller.enabled = false; controller.Camera.enabled = false;
            var profile = DifficultyProfile.For(DifficultyLevel.Normal);
            WriteCaptureField(controller, "_profile", profile);
            controller.SendMessage("StartDelivery", SendMessageOptions.RequireReceiver);
            var flight = Read<FlightModel>(controller, "_flight");
            controller.Corridor.Show(flight.Route, profile.CorridorHalfHeight, controller.transform.position, DifficultyLevel.Normal);
            var lessons = new TutorialRunner().Lessons;
            foreach (var lesson in lessons)
                if (lesson.Kind == LessonKind.Deliver) Read<LessonCaptionView>(controller, "_caption").Show(6, lessons.Count, lesson.Title, lesson.Instruction);
            RostokApp.Instance.Signals.NavigationSuspended = true;
            var metrics = Read<TrainingMetrics>(controller, "_metrics");
            var csv = new StringBuilder("frame,seconds,x,y,center,edge_target,touch_seconds,blocked\n");
            bool nearShot = false, touchShot = false;
            bool stills = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rostokCorridorStills") >= 0;
            for (int frame = 0; frame < 240; frame++)
            {
                const float dt = 1f / 30;
                float t = frame * dt;
                float offset = t < 2 ? 0 : t < 3 ? .85f * (profile.CorridorHalfHeight - FlightModel.RobotRadius)
                    : t < 3.7f ? 1.3f : 0;
                float wanted = flight.Route.CenterAt(flight.X + .15f) + offset;
                float velocity = Mathf.Clamp((wanted - flight.Y) * 7, -profile.VerticalSpeed, profile.VerticalSpeed);
                float intensity = Mathf.Abs(velocity) / profile.VerticalSpeed;
                var state = Mathf.Abs(velocity) < .015f ? ControlState.Rest : velocity > 0 ? ControlState.Up : ControlState.Down;
                var signal = new ProcessedSignal(state == ControlState.Up ? intensity : 0, state == ControlState.Down ? intensity : 0,
                    state == ControlState.Up, state == ControlState.Down, state, intensity, intensity);
                flight.Step(signal, dt);
                foreach (var e in flight.Events)
                {
                    if (e == FlightEvent.WallBump) { controller.Corridor.NotifyTouch(flight.X, flight.Y); metrics.WallBumps++; }
                    if (e == FlightEvent.SeedCollected && !Read<GameObject>(controller, "_carried"))
                    {
                        var carried = Instantiate(controller.CarriedSeedPrefab); controller.Robot.Carry(carried);
                        WriteCaptureField(controller, "_carried", carried);
                    }
                }
                var seeds = Read<System.Collections.Generic.List<GameObject>>(controller, "_seedObjects");
                for (int i = 0; i < seeds.Count; i++) seeds[i].SetActive(!flight.Seeds[i].Collected);
                controller.Corridor.UpdateFlight(flight.X, flight.Y, dt);
                metrics.StepCorridor(flight.Y, flight.Route.CenterAt(flight.X), profile.CorridorHalfHeight - FlightModel.RobotRadius, dt);
                SetIntent(state == ControlState.Up ? intensity : 0, state == ControlState.Down ? intensity : 0);
                PlaceCorridorFixture(controller, flight, state, intensity, dt);
                csv.AppendFormat(CultureInfo.InvariantCulture, "{0},{1:F4},{2:F4},{3:F4},{4:F4},{5:F4},{6:F4},{7}\n",
                    frame, t, flight.X, flight.Y, flight.Route.CenterAt(flight.X), controller.Corridor.LocalEdgeAlpha,
                    controller.Corridor.TouchSecondsRemaining, flight.Blocked);
                if (frame == 30)
                {
                    Require(controller.Corridor.LocalEdgeAlpha < .06f, "Middle should have quiet walls.");
                    yield return Capture("04_normal_middle");
                }
                if (!nearShot && t > 2.5f && controller.Corridor.LocalEdgeAlpha > .5f && controller.Corridor.TouchSecondsRemaining == 0)
                { nearShot = true; yield return Capture("05_normal_edge"); }
                if (!touchShot && controller.Corridor.TouchSecondsRemaining > .3f)
                { touchShot = true; yield return Capture("06_normal_touch_amber"); }
                if (!stills) yield return Capture("corridor_" + frame.ToString("D3"));
                else yield return null;
            }
            Require(nearShot && touchShot, "Fixture must demonstrate proximity and a real FlightModel collision.");
            File.WriteAllText(Path.Combine(_folder, "corridor_reveal.csv"), csv.ToString());
            SetIntent(0, 0);
            flight.Teleport(7, flight.Route.CenterAt(7));
            controller.Corridor.Show(flight.Route, 1.6f, controller.transform.position, DifficultyLevel.Gentle);
            controller.Corridor.UpdateFlight(flight.X, flight.Y, 1);
            PlaceCorridorFixture(controller, flight, ControlState.Rest, 0, 0);
            yield return Capture("07_gentle_full");
            controller.Corridor.Show(flight.Route, 1.25f, controller.transform.position, DifficultyLevel.Normal, firstDelivery: true);
            controller.Corridor.UpdateFlight(flight.X, flight.Y, 1);
            Require(controller.Corridor.LocalEdgeAlpha == .8f, "First delivery always shows its walls.");
            yield return Capture("08_first_delivery_full");
            controller.Corridor.Show(flight.Route, .95f, controller.transform.position, DifficultyLevel.Precise);
            controller.Corridor.UpdateFlight(flight.X, flight.Y, 1);
            yield return Capture("09_precise_middle");
            flight.Teleport(12, flight.Route.CenterAt(12) + .72f);
            controller.Corridor.Show(flight.Route, 1.25f, controller.transform.position, DifficultyLevel.Normal);
            controller.Corridor.UpdateFlight(flight.X, flight.Y, 1);
            PlaceCorridorFixture(controller, flight, ControlState.Rest, 0, 0);
            Require(CorridorReveal.EdgeTarget(flight.Route, 13.3f, flight.X, flight.Y, .9f, 1.8f, DifficultyLevel.Normal, false) > .75f,
                "Descending bend should warn about future collision.");
            yield return Capture("10_normal_anticipation");
            controller.SendMessage("ShowResults", SendMessageOptions.RequireReceiver);
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("11_results_middle_percent");
            Require(metrics.CorridorMiddlePercent.HasValue, "Results have measured corridor time.");
        }

        static void PlaceCorridorFixture(TutorialController controller, FlightModel flight, ControlState state, float intensity, float dt)
        {
            var position = controller.transform.position + new Vector3(flight.X, flight.Y, 0);
            controller.Robot.Apply(position, flight.VerticalVelocity, state, intensity, dt > 0 ? dt : 1f);
            if (dt == 0) Require(Vector3.Distance(controller.Robot.transform.position, position) < .18f,
                "Static fixture robot pose must settle at the observed model position.");
            var camera = UnityEngine.Camera.main;
            camera.transform.position = new Vector3(flight.X + 2.8f, 3.8f, -12f);
            camera.transform.rotation = Quaternion.identity;
        }
    }
}
