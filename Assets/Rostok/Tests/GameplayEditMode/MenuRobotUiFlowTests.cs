using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Gameplay;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class MenuRobotUiFlowTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        sealed class RestSource : ISignalSource
        {
            public string DisplayName => "Menu animation test";
            public SignalFrame Read(float dt) => SignalFrame.Rest;
            public void ResetSignals() { }
        }

        static object Field(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);

        static float FaceTurn(RobotRig robot)
        {
            Renderer left = null, right = null, chassis = null;
            foreach (var renderer in robot.GetComponentsInChildren<Renderer>())
            {
                if (renderer.name == "RST_Eye_L") left = renderer;
                if (renderer.name == "RST_Eye_R") right = renderer;
                if (renderer.name == "RST_Internal_chassis") chassis = renderer;
            }
            var face = Vector3.ProjectOnPlane((left.bounds.center + right.bounds.center) * .5f - chassis.bounds.center, Vector3.up);
            var viewer = Vector3.ProjectOnPlane(Camera.main.transform.position - robot.transform.position, Vector3.up);
            return Mathf.Abs(Vector3.SignedAngle(viewer, face, Vector3.up));
        }

        [UnityTest]
        public IEnumerator NotebookDifficultyAndRoomSignsAnimateInActualScenes()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("MainMenu");
            yield return new WaitForSecondsRealtime(.5f);
            var menu = Object.FindFirstObjectByType<MainMenuScreen>();
            var mainLegend = menu.GetComponent<UiRoot>().Content.Q("menu-legend");
            Assert.That(mainLegend.Query(className: "legend__item").ToList().Count, Is.EqualTo(4));
            Assert.That(mainLegend.Q<Button>("menu-legend-back"), Is.Not.Null);
            RostokApp.Instance.Signals.UseSource(new RestSource());
            typeof(MainMenuScreen).GetMethod("OpenSettings", Private).Invoke(menu, null);
            yield return new WaitForSecondsRealtime(.3f);
            var settings = (SettingsScreen)Field(menu, "_settings");
            var list = (TagList)Field(settings, "_list");
            list.Handle(NavEvent.Next, 0f, ControlState.Rest);
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That((bool)Field(menu.Signs.Robot, "_menuChoiceOwned"), Is.True, "The visible notebook must drive the actual scene robot.");
            Assert.That(FaceTurn(menu.Signs.Robot), Is.InRange(44f, 50f), "Settings row selection");
            list.Handle(NavEvent.Confirm, 0f, ControlState.Rest);
            Assert.That(Field(settings, "_list"), Is.SameAs(list), "Keep the page visible while the claw closes.");
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(Field(settings, "_list"), Is.Not.SameAs(list), "Run the selected action after the gesture.");

            yield return SceneManager.LoadSceneAsync("Tutorial");
            yield return new WaitForSecondsRealtime(.3f);
            var tutorial = Object.FindFirstObjectByType<TutorialController>();
            typeof(TutorialController).GetMethod("ShowDifficulty", Private).Invoke(tutorial, null);
            Assert.That(tutorial.Robot.gameObject.activeInHierarchy, Is.True);
            Assert.That(tutorial.DifficultySigns.Robot, Is.SameAs(tutorial.Robot));
            Assert.That(tutorial.DifficultySigns.FaceViewerWhenIdle, Is.True);
            yield return new WaitForSecondsRealtime(1.6f);
            Assert.That(FaceTurn(tutorial.Robot), Is.LessThan(1f), "Idle difficulty selection must face the viewer.");
            var difficultyUi = tutorial.GetComponent<UiRoot>();
            Assert.That(difficultyUi.Content.Q("difficulty-reason"), Is.Null);
            Assert.That(difficultyUi.Content.Q("menu-legend").Query(className: "legend__item").ToList().Count, Is.EqualTo(4));
            var signs = tutorial.DifficultySigns.GetComponentsInChildren<MenuSign>();
            var rootScales = new Vector3[signs.Length];
            var rootPositions = new Vector3[signs.Length];
            var supportScales = new Vector3[signs.Length];
            for (int i = 0; i < signs.Length; i++)
            {
                rootScales[i] = signs[i].transform.localScale;
                rootPositions[i] = signs[i].transform.localPosition;
                supportScales[i] = signs[i].SupportPost.localScale;
            }
            int next = (tutorial.DifficultySigns.Index + 1) % 3;
            tutorial.DifficultySigns.Select(next);
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(FaceTurn(tutorial.Robot), Is.InRange(44f, 50f), "Difficulty sign selection");
            for (int i = 0; i < signs.Length; i++)
            {
                var sign = signs[i];
                Assert.That(sign.transform.localScale, Is.EqualTo(rootScales[i]), "Selection must preserve the suspension scale.");
                Assert.That(sign.transform.localPosition, Is.EqualTo(rootPositions[i]), "Selection must preserve the support position.");
                Assert.That(sign.SupportPost.localScale, Is.EqualTo(supportScales[i]), "Selection must preserve the post height.");
                float expected = tutorial.DifficultySigns.IndexOf(sign) == next ? 1.08f : 1f;
                Assert.That(sign.Board.localScale.x, Is.EqualTo(expected).Within(.002f), "Only the board grows.");
                Assert.That(sign.RopeGapL, Is.LessThan(.001f));
                Assert.That(sign.RopeGapR, Is.LessThan(.001f));
            }

            LevelSession.OpenSelection();
            yield return new WaitForSecondsRealtime(1.5f);
            var level = Object.FindFirstObjectByType<LevelController>();
            var rooms = level.World.LevelSigns;
            Assert.That(rooms.Robot, Is.SameAs(level.World.Robot));
            Assert.That(rooms.FaceViewerWhenIdle, Is.True);
            Assert.That(rooms.MenuTurnDegrees, Is.EqualTo(48f));
            rooms.Select((rooms.Index + 1) % 3);
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(FaceTurn(rooms.Robot), Is.InRange(44f, 50f), "Room sign selection");
            yield return new ExitPlayMode();
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
