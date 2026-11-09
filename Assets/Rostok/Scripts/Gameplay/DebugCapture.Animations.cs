using System;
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
        bool _animationsOnly;
        RobotRig _animationRig;
        Vector3 _animationPosition;
        FollowCamera _animationCamera;
        MenuSign _swingSign;
        string _swingEvent;
        float _swingStarted;
        readonly StringBuilder _swingCsv = new StringBuilder("event,seconds,pitch_deg,swing_deg,twist_deg\n");

        // Animation-only runs pin the flight position while exercising the shipped procedural rig.
        // Screenshots use real rendered frames; the manifest records the actual animation time.
        void ApplyAnimationRig()
        {
            if (_animationRig)
                _animationRig.Apply(_animationPosition, 0f, ControlState.Rest, 0f, Time.unscaledDeltaTime);
            if (_animationCamera && _animationRig)
                _animationCamera.Follow(_animationRig.transform.position);
        }

        void LateUpdate()
        {
            if (!_swingSign) return;
            _swingCsv.Append(_swingEvent).Append(',')
                .Append((Time.unscaledTime - _swingStarted).ToString("F5", CultureInfo.InvariantCulture)).Append(',')
                .Append((Read<float>(_swingSign, "_pitch") * Mathf.Rad2Deg).ToString("F5", CultureInfo.InvariantCulture)).Append(',')
                .Append((Read<float>(_swingSign, "_swing") * Mathf.Rad2Deg).ToString("F5", CultureInfo.InvariantCulture)).Append(',')
                .Append((Read<float>(_swingSign, "_twist") * Mathf.Rad2Deg).ToString("F5", CultureInfo.InvariantCulture)).Append('\n');
        }

        IEnumerator RunAnimations()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            AttachSource();
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu && menu.Signs && menu.Signs.Robot, "Animation run requires the MainMenu scene.");
            menu.enabled = false;
            menu.GetComponent<UIDocument>().enabled = false;
            var signs = menu.Signs;
            var rig = signs.Robot;
            var allSigns = Read<List<MenuSign>>(signs, "_signs");
            Require(allSigns.Count > 0, "Animation run has no menu signs.");
            var sign = allSigns[0];
            for (int i = 1; i < allSigns.Count; i++) allSigns[i].gameObject.SetActive(false);
            var camera = UnityEngine.Camera.main;
            camera.transform.rotation = Quaternion.identity;
            camera.fieldOfView = 35f;
            Vector3 boardCenter = sign.Label.transform.position;
            camera.transform.position = new Vector3((rig.transform.position.x + boardCenter.x) * .5f + .15f,
                boardCenter.y + .12f, -5.2f);

            // Signal amplitude and visual hold progress are both 70%; confirmation stays disabled.
            SetIntent(.70f, 0f);
            float holdUntil = Time.unscaledTime + .7f;
            while (Time.unscaledTime < holdUntil)
            {
                signs.Handle(NavEvent.None, .70f, ControlState.Up);
                yield return null;
            }
            yield return Capture("claw_reach_sign");
            SetIntent(0f, 0f);
            signs.Handle(NavEvent.None, 0f, ControlState.Rest);
            signs.enabled = false;
            _animationRig = rig;
            _animationPosition = Read<Vector3>(rig, "_pos");
            rig.SetReachTarget(null, 0f);
            camera.transform.position = _animationPosition + new Vector3(.1f, .07f, -2.6f);
            rig.Grip(false);
            yield return new WaitForSecondsRealtime(.65f);
            yield return Capture("claw_open");
            rig.Grip(true);
            yield return new WaitForSecondsRealtime(.45f);
            yield return Capture("claw_closed");
            rig.Grip(false);

            camera.transform.position = new Vector3((rig.transform.position.x + boardCenter.x) * .5f + .15f,
                boardCenter.y + .12f, -5.2f);
            yield return CaptureSwing(sign, false);
            yield return CaptureSwing(sign, true);
            File.WriteAllText(Path.Combine(_folder, "sign_swing.csv"), _swingCsv.ToString());
            _animationRig = null;

            // Use the actual tutorial's assigned seed prefab and receiver, with scripted staging only.
            SceneManager.LoadScene("Tutorial");
            yield return new WaitForSecondsRealtime(.6f);
            var controller = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
            Require(controller && controller.Robot && controller.SeedPrefab, "Tutorial animation references are missing.");
            controller.enabled = false;
            controller.Camera.enabled = false;
            controller.DifficultySigns.enabled = false;
            controller.GetComponent<UIDocument>().enabled = false;
            rig = controller.Robot;
            _animationRig = rig;
            _animationPosition = Read<Vector3>(rig, "_pos");
            camera = UnityEngine.Camera.main;
            camera.fieldOfView = 35f;
            camera.transform.rotation = Quaternion.identity;
            camera.transform.position = _animationPosition + new Vector3(.35f, .12f, -3.4f);
            var seed = Instantiate(controller.SeedPrefab, _animationPosition + new Vector3(.72f, .02f, -.04f), Quaternion.identity);
            rig.Grip(false);
            // Same API and anticipation as AimClaw on approach; target follows the seed's bob.
            float reachUntil = Time.unscaledTime + .8f;
            while (Time.unscaledTime < reachUntil)
            {
                rig.SetReachTarget(seed.transform.position, .85f);
                yield return null;
            }
            yield return Capture("claw_reach_seed");
            Destroy(seed);
            rig.SetReachTarget(null, 0f);

            _animationPosition = controller.Receiver.position + new Vector3(-1.35f, 1.35f, -.1f);
            controller.Receiver.SendMessage("Bloom", SendMessageOptions.DontRequireReceiver);
            // Start the celebration beside the receiver, with headroom for the .85m jump.
            camera.fieldOfView = 35f;
            _animationCamera = controller.Camera;
            _animationCamera.enabled = true;
            _animationCamera.Follow(_animationPosition);
            _animationCamera.SetCelebration(false, _animationPosition, controller.Receiver.position);
            yield return new WaitForSecondsRealtime(.7f);
            rig.Celebrate(true);
            _animationCamera.SetCelebration(true, _animationPosition, controller.Receiver.position);
            float victoryStart = Time.unscaledTime;
            for (int i = 0; i < 16; i++)
            {
                float at = victoryStart + i * .18f;
                while (Time.unscaledTime < at) yield return null;
                yield return Capture("victory_" + i.ToString("D2"));
            }
            _animationCamera.SetCelebration(false, _animationPosition, controller.Receiver.position);
            yield return new WaitForSecondsRealtime(.7f);
            _animationCamera = null;
            _animationRig = null;
            Require(_manifest.screenshots.Count == 82, "Animation run must produce 82 requested frames.");
        }

        IEnumerator CaptureSwing(MenuSign sign, bool grab)
        {
            sign.SetSelected(false);
            sign.ResetMotion();
            WriteCaptureField(sign, "_seed", 23f);
            sign.SetProgress(0f, false);
            _swingEvent = grab ? "grab" : "select";
            _swingStarted = Time.unscaledTime;
            _swingSign = sign;
            if (grab) sign.Confirmed(_animationRig.transform.position);
            else sign.SetSelected(true);
            for (int i = 0; i <= 30; i++)
            {
                float at = _swingStarted + i * .1f;
                while (Time.unscaledTime < at) yield return null;
                yield return Capture("sign_swing_" + _swingEvent + "_" + i.ToString("D2"));
            }
            // Continue the angle log through six seconds to measure the decay envelope.
            while (Time.unscaledTime - _swingStarted < 6f) yield return null;
            _swingSign = null;
        }

        static void WriteCaptureField(object instance, string field, object value)
        {
            var info = instance.GetType().GetField(field, PrivateInstance);
            if (info == null) throw new MissingFieldException(instance.GetType().Name, field);
            info.SetValue(instance, value);
        }
    }
}
