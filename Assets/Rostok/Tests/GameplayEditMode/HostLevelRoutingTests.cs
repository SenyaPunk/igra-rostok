using NUnit.Framework;
using Rostok.Runtime;
using Rostok.Core;

namespace Rostok.Tests
{
    public sealed class HostLevelRoutingTests
    {
        [TestCase("seed-hall", "Level")]
        [TestCase("water-channels", "Level")]
        [TestCase("greenhouse-heart", "Level")]
        [TestCase("tutorial", "Tutorial")]
        [TestCase("Tutorial", "Tutorial")]
        [TestCase("Level", "Level")]
        [TestCase("MainMenu", "MainMenu")]
        public void HostRoutesEveryRoomAndExistingSceneCommand(string level, string scene)
            => Assert.That(RostokHostBridge.ResolveScene(new HostCommand { level = level }), Is.EqualTo(scene));

        [Test] public void NewHostSessionClearsPriorCorridorAndChannelMeasurements()
        {
            var metrics = new TrainingMetrics();
            metrics.Step(new ProcessedSignal(.4f, 0f, true, false, ControlState.Up, .4f, 0f), 2f, .2f, .6f);
            metrics.StepCorridor(3f, 3f, 1f, 2f);
            metrics.Reset();
            var result = HostResult.Build(new GameSettings(), metrics, new string[0], new string[0]);
            Assert.That(result.channel1Share, Is.Zero);
            Assert.That(result.channel2Share, Is.Zero);
            Assert.That(result.metrics.Seconds, Is.Zero);
            Assert.That(result.metrics.CorridorSeconds, Is.Zero);
            Assert.That(result.metrics.CorridorMiddlePercent, Is.Null);
            metrics.StepCorridor(5f, 3f, 1f, 1f);
            Assert.That(metrics.CorridorMiddlePercent, Is.EqualTo(0));
        }

        [Test] public void LessonWithoutLevelRoutesToTraining()
            => Assert.That(RostokHostBridge.ResolveScene(new HostCommand { lesson = "band" }), Is.EqualTo("Tutorial"));
    }
}
