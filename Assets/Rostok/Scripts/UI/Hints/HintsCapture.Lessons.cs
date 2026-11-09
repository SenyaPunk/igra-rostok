#if UNITY_EDITOR || UNITY_STANDALONE_LINUX
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Rostok.Core;
using Rostok.Gameplay;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    public sealed partial class HintsCapture
    {
        [Serializable] sealed class LessonShot
        {
            public string lesson, hand, file;
            public Rect diagram, robot, firstGauge, secondGauge;
            public bool stacked;
        }
        [Serializable] sealed class LessonManifest { public List<LessonShot> shots = new List<LessonShot>(); public List<ClockSample> clocks = new List<ClockSample>(); }
        [Serializable] sealed class ClockSample { public string scene; public int frames, updates, missed; public double maxDelta; public float duration; }
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        IEnumerator CaptureLessons()
        {
            var result = new LessonManifest();
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.GraphicsQuality = GraphicsQualityLevel.High; app.Settings.GraphicsInitialized = app.Settings.GraphicsAutoCalibrated = true;
            UiRoot.ForceTouch = true;
            foreach (var hand in new[] { HealthyHand.Left, HealthyHand.Right })
            foreach (string id in new[] { "explore", "up", "rest", "down", "band", "both", "deliver" })
            {
                app.Settings.HealthyHand = hand; app.SaveSettings();
                SceneManager.LoadScene("Tutorial"); yield return new WaitForSecondsRealtime(.35f);
                var controller = FindFirstObjectByType<TutorialController>();
                var runner = (TutorialRunner)typeof(TutorialController).GetField("_tutorial", Private).GetValue(controller);
                var flight = (FlightModel)typeof(TutorialController).GetField("_flight", Private).GetValue(controller);
                runner.Begin(flight.Y, id);
                typeof(TutorialController).GetMethod("ShowLesson", Private).Invoke(controller, null);
                // Keep the actual scene pose while inspecting the same production caption.
                // This fixture does not count as a gameplay playthrough.
                controller.enabled = false;
                var ui = controller.GetComponent<UiRoot>();
                var caption = ui.Content.Q<LessonCaptionView>();
                Require(caption.LessonId == id && caption.Diagram.Scene != null, "Lesson.Id must select the diagram");
                yield return new WaitForSecondsRealtime(.45f);
                foreach (float y in new[] { controller.StationMinY, controller.StationY, controller.StationMaxY })
                {
                    if (controller.Robot) controller.Robot.Apply(controller.transform.position + new Vector3(flight.X, y, 0), 0, ControlState.Rest, 0, .1f);
                    controller.Camera?.Snap(controller.Robot.transform.position);
                    yield return new WaitForEndOfFrame();
                    CheckLessonBounds(ui, caption, controller);
                }
                // Screenshot at the start station; all extreme poses above are checked too.
                controller.Robot.Apply(controller.transform.position + new Vector3(flight.X, controller.StationY, 0), 0, ControlState.Rest, 0, .1f);
                controller.Camera?.Snap(controller.Robot.transform.position);
                yield return new WaitForEndOfFrame();
                string file = "lesson_" + id + "_" + hand.ToString().ToLowerInvariant() + ".png";
                Capture(file);
                result.shots.Add(new LessonShot { lesson = id, hand = hand.ToString(), file = file,
                    diagram = caption.Diagram.worldBound, robot = RobotRect(ui, controller.Robot),
                    firstGauge = ui.Root.Q(className: "gauge--up").worldBound, secondGauge = ui.Root.Q(className: "gauge--down").worldBound,
                    stacked = caption.ClassListContains("caption--stacked") });
            }
            var lastUi = FindFirstObjectByType<UiRoot>();
            var area = new VisualElement(); area.style.position = Position.Absolute; area.style.left = area.style.top = 0; area.style.right = area.style.bottom = 0;
            area.style.backgroundColor = new Color(.95f, .93f, .86f); lastUi.Root.Add(area);
            var player = new VectorScenePlayer(); area.Add(player);
            int savedTarget = Application.targetFrameRate; var savedSync = QualitySettings.vSyncCount;
            Application.targetFrameRate = 120; QualitySettings.vSyncCount = 0;
            foreach (string scene in new[] { "lesson_up", "lesson_both", "intro_seed_hall", "intro_seed_hall_hover", "finale" })
            {
                player.Load(scene); yield return new WaitForEndOfFrame();
                int frames = 0, updates = player.AutomaticSamples, missed = player.MissedAutomaticFrames;
                float start = Time.unscaledTime;
                while (Time.unscaledTime - start < 2f) { frames++; yield return new WaitForEndOfFrame(); }
                result.clocks.Add(new ClockSample { scene = scene, frames = frames, updates = player.AutomaticSamples - updates,
                    missed = player.MissedAutomaticFrames - missed, maxDelta = player.MaximumAutomaticDelta, duration = Time.unscaledTime - start });
                Require(player.MissedAutomaticFrames - missed == 0, "Vector player skipped panel frames: " + scene);
                Require(player.AutomaticSamples - updates >= frames - 1, "Vector player must update each rendered frame: " + scene);
            }
            Application.targetFrameRate = savedTarget; QualitySettings.vSyncCount = savedSync;
            File.WriteAllText(Path.Combine(_folder, "lessons.json"), JsonUtility.ToJson(result, true));
        }
        static void CheckLessonBounds(UiRoot ui, LessonCaptionView caption, TutorialController controller)
        {
            Rect diagram = caption.Diagram.worldBound;
            Require(Inside(ui.Safe.worldBound, diagram), "Diagram outside safe area: " + caption.LessonId);
            Require(!diagram.Overlaps(ui.Root.Q(className: "gauge--up").worldBound), "Diagram overlaps first gauge: " + caption.LessonId);
            Require(!diagram.Overlaps(ui.Root.Q(className: "gauge--down").worldBound), "Diagram overlaps second gauge: " + caption.LessonId);
            Require(!diagram.Overlaps(RobotRect(ui, controller.Robot)), "Diagram overlaps Rostok: " + caption.LessonId);
        }
        static Rect RobotRect(UiRoot ui, RobotRig robot)
        {
            var camera = Camera.main; Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
            foreach (var renderer in robot.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is ParticleSystemRenderer) continue;
                var bounds = renderer.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = bounds.center + Vector3.Scale(bounds.extents, new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    Vector2 screen = RuntimePanelUtils.CameraTransformWorldToPanel(ui.Root.panel, point, camera);
                    lo = Vector2.Min(lo, screen); hi = Vector2.Max(hi, screen);
                }
            }
            return Rect.MinMaxRect(lo.x - 8, lo.y - 8, hi.x + 8, hi.y + 8);
        }
    }
}
#endif
