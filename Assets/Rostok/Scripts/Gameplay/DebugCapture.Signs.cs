using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
        bool _signsOnly, _signLayoutsOnly;

        IEnumerator RunSignLayouts()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            AttachSource();
            var menu = Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu && menu.Signs, "Sign layout capture requires MainMenu.");
            yield return Capture("01_menu_five_signs");
            menu.enabled = false;
            menu.Signs.Build(new List<MenuEntry> {
                new MenuEntry { Label = "Обучение" }, new MenuEntry { Label = "Оранжерея" },
                new MenuEntry { Label = "Настройки" }, new MenuEntry { Label = "Выйти" }
            });
            yield return new WaitForSecondsRealtime(.7f);
            yield return Capture("02_menu_four_signs");
            float end = Time.unscaledTime + .6f;
            while (Time.unscaledTime < end)
            {
                menu.Signs.Handle(NavEvent.None, 1f, ControlState.Up);
                yield return null;
            }
            yield return Capture("03_menu_grip");
            SceneManager.LoadScene("Tutorial");
            yield return new WaitForSecondsRealtime(.8f);
            var controller = Object.FindFirstObjectByType<TutorialController>();
            controller.SendMessage("ShowDifficulty", SendMessageOptions.RequireReceiver);
            yield return new WaitForSecondsRealtime(1f);
            yield return Capture("04_mode_signs");
        }

        IEnumerator RunSigns()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            AttachSource();
            var menu = Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu && menu.Signs && menu.Signs.Robot, "Sign motion capture requires MainMenu.");
            menu.enabled = false;
            menu.GetComponent<UIDocument>().enabled = false;
            var signs = menu.Signs;
            signs.enabled = false;
            var allSigns = Read<List<MenuSign>>(signs, "_signs");
            Require(allSigns.Count > 0, "Sign capture requires generated suspension.");
            var sign = allSigns[0];
            // Keep the next sign and the whole post visible to expose any overlap in the movie.
            for (int i = 2; i < allSigns.Count; i++) allSigns[i].gameObject.SetActive(false);
            foreach (var item in allSigns) item.enabled = false;
            if (allSigns.Count > 1)
                allSigns[1].ConfigureSupport(Mathf.Abs(sign.transform.position.y - allSigns[1].transform.position.y), true, 0f);
            _animationRig = signs.Robot;
            _animationPosition = sign.RobotAnchor.position;
            var camera = Camera.main;
            camera.transform.rotation = Quaternion.identity;
            camera.fieldOfView = 35f;
            var centre = sign.Label.transform.position;
            camera.transform.position = new Vector3(centre.x - .45f, centre.y - .08f, -5.2f);
            var csv = new StringBuilder("event,seconds,swing_deg,pitch_deg,twist_deg,tilt_deg,ropeGapL,ropeGapR\n");
            foreach (string kind in new[] { "select", "grab", "locked" })
            {
                sign.ResetMotion();
                WriteCaptureField(sign, "_seed", 23f);
                sign.SetEnabled(kind != "locked");
                sign.SetProgress(0f, false);
                _animationRig.Grip(false);
                _animationRig.SetReachTarget(kind == "grab" ? sign.GripPoint.position : (Vector3?)null, kind == "grab" ? 1f : 0f);
                yield return new WaitForSecondsRealtime(.65f);
                if (kind == "select") sign.SetSelected(true);
                else if (kind == "grab") { sign.Confirmed(_animationPosition); _animationRig.Grip(true); }
                else sign.Locked();
                for (int frame = 0; frame <= 180; frame++)
                {
                    float t = frame / 30f;
                    sign.AdvanceMotion(frame == 0 ? 0f : 1f / 30f, t);
                    if (kind == "grab") _animationRig.SetReachTarget(sign.GripPoint.position, 1f);
                    Require(sign.RopeGapL < .001f && sign.RopeGapR < .001f,
                        "Rope endpoint detached at " + kind + " frame " + frame);
                    Require(Mathf.Abs(sign.TiltDegrees) <= 2.5001f, "Board tilt exceeds 2.5 degrees.");
                    csv.Append(kind).Append(',').Append(t.ToString("F6", CultureInfo.InvariantCulture));
                    foreach (float value in new[] { sign.SwingDegrees, sign.PitchDegrees, sign.TwistDegrees,
                        sign.TiltDegrees, sign.RopeGapL, sign.RopeGapR })
                        csv.Append(',').Append(value.ToString("F8", CultureInfo.InvariantCulture));
                    csv.Append('\n');
                    if (frame < 120) yield return Capture("sign_" + kind + "_" + frame.ToString("D3"));
                }
            }
            File.WriteAllText(Path.Combine(_folder, "sign_swing.csv"), csv.ToString());
            _animationRig.SetReachTarget(null, 0f);
            _animationRig = null;
            yield return TutorialFlythrough();
        }

        IEnumerator TutorialFlythrough()
        {
            SceneManager.LoadScene("Tutorial");
            yield return new WaitForSecondsRealtime(.8f);
            var controller = Object.FindFirstObjectByType<TutorialController>();
            Require(controller && controller.Camera && controller.Robot, "Flythrough requires Tutorial.");
            controller.enabled = false;
            controller.Camera.enabled = false;
            controller.DifficultySigns.SetVisible(false);
            controller.GetComponent<UIDocument>().enabled = false;
            var flight = Read<FlightModel>(controller, "_flight");
            controller.Corridor.Show(flight.Route, DifficultyProfile.For(DifficultyLevel.Gentle).CorridorHalfHeight, Vector3.zero);
            var camera = Camera.main;
            camera.transform.rotation = Quaternion.identity;
            _animationRig = controller.Robot;
            for (int frame = 0; frame < 300; frame++)
            {
                float x = Mathf.Lerp(0f, 26f, frame / 299f);
                float y = flight.Route.CenterAt(x);
                _animationPosition = new Vector3(x, y, 0f);
                camera.transform.position = new Vector3(x + controller.Camera.Offset.x,
                    controller.Camera.BaseY + (y - controller.Camera.BaseY) * controller.Camera.VerticalFollow + controller.Camera.Offset.y,
                    controller.Camera.Offset.z);
                yield return Capture("tutorial_flythrough_" + frame.ToString("D3"));
            }
            _animationRig = null;
        }
    }
}
