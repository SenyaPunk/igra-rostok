using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Gameplay;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class TutorialControlDirectionTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        sealed class Source : ISignalSource
        {
            public SignalFrame Value;
            public string DisplayName => "Tutorial direction regression";
            public SignalFrame Read(float dt) => Value;
            public void ResetSignals() => Value = SignalFrame.Rest;
        }
        static object Field(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);
        static void Call(object owner, string name) => owner.GetType().GetMethod(name, Private).Invoke(owner, null);

        [UnityTest]
        public IEnumerator StrengthLessonKeepsMovementLabelsAndDiagramOnTheSameChannels()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Tutorial");
            yield return new WaitForSecondsRealtime(.2f);
            var controller = Object.FindFirstObjectByType<TutorialController>();
            var app = RostokApp.Instance;
            var source = new Source();
            app.Signals.UseSource(source);
            Call(controller, "BeginLessons");
            var runner = (TutorialRunner)Field(controller, "_tutorial");
            runner.Begin(controller.StationY, "band");
            Call(controller, "ShowLesson");
            yield return new WaitForSecondsRealtime(.2f);
            var band = runner.StrengthFlight;
            var caption = (LessonCaptionView)Field(controller, "_caption");
            var gauges = controller.GetComponent<UiRoot>().Gauges;
            Assert.That(band.Channel, Is.EqualTo(ControlState.Up));
            Assert.That(runner.Current.Instruction, Does.Contain(ControlTerms.GaugeSide(1)));
            Assert.That((float)Field(caption.Diagram, "_loopStart"), Is.Zero, "Illustrate channel 1 for ascent.");
            Assert.That(gauges.Q<VisualElement>(className: "gauge--up").Q<Label>(className: "gauge__word").text, Is.EqualTo(ControlTerms.Current.GaugeUp));
            Assert.That(gauges.Q<VisualElement>(className: "gauge--down").Q<Label>(className: "gauge__word").text, Is.EqualTo(ControlTerms.Current.GaugeDown));

            var channels = app.Settings.Channels;
            float off = channels.Threshold1 - channels.Hysteresis;
            float up = off + band.BandCenter / channels.Sensitivity * (1f - off);
            float start = band.Height;
            source.Value = new SignalFrame(up, 0f);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(band.Height, Is.GreaterThan(start + .1f), "Channel 1 must move the actual lesson upward.");
            float deadline = Time.realtimeSinceStartup + 4f;
            while (band.RingsPassed < 1 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(band.RingsPassed, Is.EqualTo(1));
            source.Value = SignalFrame.Rest;
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(band.Channel, Is.EqualTo(ControlState.Down));
            Assert.That(runner.Current.Instruction, Does.Contain(ControlTerms.GaugeSide(2)));
            Assert.That((float)Field(caption.Diagram, "_loopStart"), Is.EqualTo(2.6f), "Illustrate channel 2 for descent.");
            off = channels.Threshold2 - channels.Hysteresis;
            float down = off + band.BandCenter / channels.Sensitivity * (1f - off);
            start = band.Height;
            source.Value = new SignalFrame(0f, down);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(band.Height, Is.LessThan(start - .1f), "Channel 2 must move the actual lesson downward.");
            source.Value = SignalFrame.Rest;
            yield return new ExitPlayMode();
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
