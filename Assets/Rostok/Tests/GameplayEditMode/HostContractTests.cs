using NUnit.Framework;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.Tests
{
    public class HostContractTests
    {
        const string Valid = "{\"version\":1,\"hand\":\"left\",\"thresholds\":[0,255],\"source\":\"emg\"}";
        [Test] public void CommandPreservesFullHostRangeAndAppliesHandImmediately()
        {
            Assert.IsTrue(HostCommand.TryParse(Valid, out var c));
            var settings = new GameSettings(); c.Apply(settings);
            Assert.AreEqual(0f, settings.Channels.Threshold1); Assert.AreEqual(1f, settings.Channels.Threshold2);
            Assert.AreEqual(HealthyHand.Left, settings.HealthyHand); Assert.AreEqual(1f, settings.Channels.Sensitivity);
            Assert.AreEqual(SignalSourceKind.HostEmg, settings.Source);
        }
        [TestCase("{}")] [TestCase("no json")]
        [TestCase("{\"version\":2,\"hand\":\"left\",\"thresholds\":[1,2],\"source\":\"emg\"}")]
        [TestCase("{\"version\":1,\"hand\":\"left\",\"thresholds\":[-1,256],\"source\":\"emg\"}")]
        public void InvalidCommandsAreRejected(string json) => Assert.IsFalse(HostCommand.TryParse(json, out _));
        [Test] public void ResultUsesCurrentCalibrationAndOnlySessionCompletions()
        {
            var s = new GameSettings(); s.Channels.Threshold1 = 128f / 255f; s.Channels.Sensitivity = 1.2f;
            var metrics = new TrainingMetrics(); metrics.Seconds = 12f;
            var result = JsonUtility.FromJson<HostResult>(HostResult.Build(s, metrics, new[] { "up" }, new[] { "tutorial" }).ToJson());
            Assert.AreEqual(128, result.thresholds[0]); Assert.AreEqual(1.2f, result.sensitivity);
            Assert.AreEqual(12f, result.metrics.Seconds); CollectionAssert.AreEqual(new[] { "up" }, result.completedLessons);
        }
        [Test] public void EmgNormalizesAndIgnoresRepeatedPackets()
        {
            var source = new HostEmgSource(); source.Push(128, 255, 1, 100);
            source.Push(0, 0, 1, 101); source.ResetSignals();
            Assert.AreEqual(128f / 255f, source.Read(1).Channel1); Assert.AreEqual(1, source.PacketSequence);
        }
        [TestCase("pattern2", 2)] [TestCase("pattern6", 6)]
        public void PatternModeAndSensitivityAreParsed(string source, int count)
        {
            Assert.IsTrue(HostCommand.TryParse(Valid.Replace("emg", source).Replace("\"source\"", "\"sensitivity\":1.7,\"source\""), out var c));
            var s = new GameSettings(); c.Apply(s); Assert.AreEqual(count, s.PatternGestures); Assert.AreEqual(1.7f, s.Channels.Sensitivity);
        }
    }
}
