using NUnit.Framework;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.Tests
{
    public class HandSettingsTests
    {
        [Test] public void StandaloneDefaultsRightAndHandSurvivesSaveRoundTrip()
        {
            var settings = new GameSettings(); Assert.AreEqual(HealthyHand.Right, settings.HealthyHand);
            settings.HealthyHand = HealthyHand.Left;
            var read = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(settings)); read.Sanitize();
            Assert.AreEqual(HealthyHand.Left, read.HealthyHand);
        }
        [Test] public void HostRightOverridesSavedLeft()
        {
            var s = new GameSettings { HealthyHand = HealthyHand.Left };
            Assert.IsTrue(HostCommand.TryParse("{\"version\":1,\"hand\":\"right\",\"thresholds\":[40,70],\"source\":\"emg\"}", out var command));
            command.Apply(s); Assert.AreEqual(HealthyHand.Right, s.HealthyHand);
        }
    }
}
