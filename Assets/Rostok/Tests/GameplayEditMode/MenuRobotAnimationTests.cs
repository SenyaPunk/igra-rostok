using System.Reflection;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class MenuRobotAnimationTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject _root;
        SignMenu _menu;
        RobotRig _robot;
        Quaternion _idle;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("menu animation test");
            var camera = new GameObject("menu test camera").AddComponent<Camera>();
            camera.transform.SetParent(_root.transform);
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(.4f, 2.55f, -9f);
            _robot = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab"), _root.transform).GetComponent<RobotRig>();
            typeof(RobotRig).GetMethod("Awake", Private).Invoke(_robot, null);
            _robot.BobAmplitude = 0f;
            _menu = new GameObject("test menu").AddComponent<SignMenu>();
            _menu.transform.SetParent(_root.transform);
            _menu.Top = new GameObject("top").transform;
            _menu.Top.SetParent(_menu.transform);
            _menu.Top.position = new Vector3(2.65f, 4.45f, 0f);
            _menu.Spacing = 1.02f;
            _menu.Robot = _robot;
            _menu.FaceViewerWhenIdle = true;
            _menu.SignPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/MenuSign.prefab").GetComponent<MenuSign>();
            _menu.Build(new[] {
                new MenuEntry { Label = "Обучение" }, new MenuEntry { Label = "Оранжерея" },
                new MenuEntry { Label = "Настройки" }, new MenuEntry { Label = "Блокнот" },
                new MenuEntry { Label = "Выйти" }
            });
            Step(1f);
            _idle = _robot.Body.rotation;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        void Step(float seconds, int fps = 60)
        {
            var animate = typeof(SignMenu).GetMethod("AnimateRobot", Private);
            for (int frame = 0; frame < Mathf.CeilToInt(seconds * fps); frame++)
                animate.Invoke(_menu, new object[] { 1f / fps, default(ProcessedSignal) });
        }

        void Hold(float progress) => typeof(SignMenu).GetField("_holdProgress", Private).SetValue(_menu, progress);

        Vector3 ActualEyeDirection()
        {
            Renderer left = null, right = null, chassis = null;
            foreach (var renderer in _robot.GetComponentsInChildren<Renderer>())
            {
                if (renderer.name == "RST_Eye_L") left = renderer;
                if (renderer.name == "RST_Eye_R") right = renderer;
                if (renderer.name == "RST_Internal_chassis") chassis = renderer;
            }
            Assert.That(left && right && chassis, Is.True, "Check the rendered geometry, not the flight axis or authored pose.");
            return Vector3.ProjectOnPlane((left.bounds.center + right.bounds.center) * .5f - chassis.bounds.center, Vector3.up).normalized;
        }

        [Test]
        public void IdleEyesActuallyFaceCameraDespiteImportedPrefabRotation()
        {
            Vector3 viewer = Vector3.ProjectOnPlane(Camera.main.transform.position - _robot.transform.position, Vector3.up).normalized;
            Assert.That(Vector3.Dot(ActualEyeDirection(), viewer), Is.GreaterThan(.999f), "The eyes must face the viewer, not return to the sideways prefab rotation.");
        }

        void AssertTurnToward(MenuSign sign)
        {
            Vector3 viewer = Vector3.ProjectOnPlane(Camera.main.transform.position - _robot.transform.position, Vector3.up);
            Vector3 board = Vector3.ProjectOnPlane(sign.GripPoint.position - _robot.transform.position, Vector3.up);
            float wanted = Vector3.SignedAngle(viewer, board, Vector3.up);
            float actual = Vector3.SignedAngle(viewer, ActualEyeDirection(), Vector3.up);
            Assert.That(Mathf.Abs(actual), Is.InRange(46f, 49f), "Turn partly toward the button, keeping the face visible.");
            Assert.That(Mathf.Sign(actual), Is.EqualTo(Mathf.Sign(wanted)), "Turn toward the button, never away from it.");
        }

        [TestCase(30)] [TestCase(60)] [TestCase(120)]
        public void SelectionTurnsSmoothlyThenReturnsToViewer(int fps)
        {
            _menu.Select(4);
            Step(1f / fps, fps);
            Assert.That(Quaternion.Angle(_idle, _robot.Body.rotation), Is.LessThan(15f), "Selection must start a smooth turn.");
            Step(.55f, fps);
            var sign = _menu.transform.Find("Sign_4").GetComponent<MenuSign>();
            AssertTurnToward(sign);
            Step(2f, fps);
            Assert.That(Quaternion.Angle(_idle, _robot.Body.rotation), Is.LessThan(.5f), "No input must restore the pose facing the viewer.");
        }

        [TestCase(0)] [TestCase(2)] [TestCase(4)]
        public void HoldingReachesBoardWithActualFingersAndReleaseRestoresIdle(int index)
        {
            _menu.Select(index);
            Step(2f);
            var finger = (Transform)typeof(RobotRig).GetField("_fingerIn", Private).GetValue(_robot);
            Quaternion open = finger.localRotation;
            Vector3 bodyPosition = _robot.transform.position;
            Hold(1f);
            Step(1.5f);
            var sign = _menu.transform.Find("Sign_" + index).GetComponent<MenuSign>();
            Assert.That(Vector3.Distance(_robot.GripPoint.position, sign.GripPoint.position), Is.LessThan(.15f), "Physical finger tips must reach the board edge.");
            Assert.That(Vector3.Distance(bodyPosition, _robot.transform.position), Is.LessThan(.02f), "Reaching must not teleport the body.");
            Assert.That(Quaternion.Angle(open, finger.localRotation), Is.GreaterThan(20f), "Holding must close the actual claw.");
            AssertTurnToward(sign);
            Hold(0f);
            Step(2f);
            Assert.That(Quaternion.Angle(_idle, _robot.Body.rotation), Is.LessThan(.5f));
            Assert.That(Quaternion.Angle(open, finger.localRotation), Is.LessThan(5f), "Releasing must reopen the claw.");
        }

        [Test]
        public void OpeningNotebookReleasesClawAndViewerPoseWithoutAnotherMenuFrame()
        {
            Hold(1f);
            Step(1.5f);
            _menu.SetVisible(false);
            Vector3 position = _robot.transform.position;
            for (int frame = 0; frame < 120; frame++)
                _robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
            Assert.That(Quaternion.Angle(_idle, _robot.Body.rotation), Is.LessThan(.5f));
            Assert.That((float)typeof(RobotRig).GetField("_gripTarget", Private).GetValue(_robot), Is.Zero);
            Assert.That((float)typeof(RobotRig).GetField("_reachWeight", Private).GetValue(_robot), Is.Zero);
        }

        [TestCase(0f)] [TestCase(20f)] [TestCase(35f)] [TestCase(60f)]
        public void EverySignMenuOverridesOldSerializedAnimationSettingsWhenEnabled(float previousDegrees)
        {
            string angle = previousDegrees.ToString(System.Globalization.CultureInfo.InvariantCulture);
            EditorJsonUtility.FromJsonOverwrite("{\"MenuTurnDegrees\":" + angle + ",\"FaceViewerWhenIdle\":false}", _menu);
            // Unity may already invoke OnEnable during FromJsonOverwrite; both reload paths
            // must end with the shared style, not the old serialized field initializer.
            typeof(SignMenu).GetMethod("OnEnable", Private).Invoke(_menu, null);
            Assert.That(_menu.MenuTurnDegrees, Is.EqualTo(48f));
            Assert.That(_menu.FaceViewerWhenIdle, Is.True);

            _menu.Select(1);
            Step(.55f);
            AssertTurnToward(_menu.transform.Find("Sign_1").GetComponent<MenuSign>());
        }

        [Test]
        public void NotebookUsesSameTurnAndClawEvenWhenPausedAndStationWritesPose()
        {
            float oldTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                Vector3 position = _robot.transform.position;
                Vector3 button = position + Vector3.right * .7f;
                var finger = (Transform)typeof(RobotRig).GetField("_fingerIn", Private).GetValue(_robot);
                Quaternion open = finger.localRotation;
                for (int frame = 0; frame < 90; frame++)
                {
                    _robot.PresentMenuChoice(button, 1f, frame == 0);
                    // A paused level still writes its station pose before RobotRig.Apply.
                    _robot.SetStationFacing(position + Vector3.left);
                    _robot.SetArmTarget(position + Vector3.left * .5f);
                    _robot.Grip(false);
                    _robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
                }
                Vector3 viewer = Vector3.ProjectOnPlane(Camera.main.transform.position - position, Vector3.up);
                float turn = Vector3.SignedAngle(viewer, ActualEyeDirection(), Vector3.up);
                Assert.That(Mathf.Abs(turn), Is.InRange(46f, 49f));
                Assert.That(Quaternion.Angle(open, finger.localRotation), Is.GreaterThan(20f));
                Assert.That(Vector3.Distance(position, _robot.transform.position), Is.LessThan(.01f));
                for (int frame = 0; frame < 120; frame++)
                {
                    _robot.PresentMenuChoice(button, 0f);
                    _robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
                }
                Assert.That(Vector3.Dot(ActualEyeDirection(), viewer.normalized), Is.GreaterThan(.999f));
                Assert.That(Quaternion.Angle(open, finger.localRotation), Is.LessThan(5f));
            }
            finally { Time.timeScale = oldTimeScale; }
        }

        [Test]
        public void ClosingNotebookReturnsArmAndGripControlToGameplay()
        {
            Vector3 position = _robot.transform.position;
            _robot.PresentMenuChoice(position + Vector3.right, 1f, confirmed: true);
            _robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
            _robot.ClearMenuChoice();
            Vector3 station = position + Vector3.left * .5f;
            for (int frame = 0; frame < 60; frame++)
            {
                _robot.SetStationFacing(null);
                _robot.SetArmTarget(station);
                _robot.SetGripForce(.3f);
                _robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
            }
            Assert.That((float)typeof(RobotRig).GetField("_gripTarget", Private).GetValue(_robot), Is.EqualTo(.3f));
            Assert.That((Vector3?)typeof(RobotRig).GetField("_reachTarget", Private).GetValue(_robot), Is.EqualTo(station));
            Assert.That(Vector3.Angle(_robot.StationFacingDirection, _robot.Forward), Is.LessThan(.5f));
        }

        [Test]
        public void DetachedNotebookCannotKeepOwningRobotPose()
        {
            Vector3 position = _robot.transform.position;
            _robot.PresentMenuChoice(position + Vector3.right, 1f, confirmed: true);
            _robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
            for (int frame = 0; frame < 20; frame++) _robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
            Assert.That((bool)typeof(RobotRig).GetField("_menuChoiceOwned", Private).GetValue(_robot), Is.False);
            Assert.That((float)typeof(RobotRig).GetField("_gripTarget", Private).GetValue(_robot), Is.Zero);
        }
    }
}
