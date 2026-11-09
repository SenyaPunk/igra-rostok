using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class LevelIntroPolicyTests
    {
        [Test] public void FirstVisitToEachRoomIsShownWhenRepeatsAreDisabled()
        {
            var policy = new LevelIntroPolicy();
            Assert.IsTrue(policy.ShouldShow("seed-hall", false));
            Assert.IsTrue(policy.ShouldShow("water-channels", false));
            Assert.IsTrue(policy.ShouldShow("greenhouse-heart", false));
            Assert.IsFalse(policy.ShouldShow("seed-hall", false));
        }

        [Test] public void EnabledRepeatsAreShownAndPreferenceCanChangeWithinSession()
        {
            var policy = new LevelIntroPolicy();
            Assert.IsTrue(policy.ShouldShow("seed-hall", true));
            Assert.IsTrue(policy.ShouldShow("seed-hall", true));
            Assert.IsFalse(policy.ShouldShow("seed-hall", false));
            Assert.IsTrue(policy.ShouldShow("seed-hall", true));
        }

        [Test] public void NewSessionShowsAllRoomsAgain()
        {
            var policy = new LevelIntroPolicy();
            policy.ShouldShow("seed-hall", false);
            Assert.IsFalse(policy.ShouldShow("seed-hall", false));
            policy.BeginSession();
            Assert.IsTrue(policy.ShouldShow("seed-hall", false));
        }

        [Test] public void SettingsDefaultToShowingRepeatsAndStoreOptOut()
        {
            var settings = new GameSettings();
            Assert.IsTrue(settings.ShowRepeatedRoomIntros);
            settings.ShowRepeatedRoomIntros = false;
            settings.Sanitize();
            Assert.IsTrue(settings.SkipRepeatedRoomIntros);
            Assert.IsFalse(settings.ShowRepeatedRoomIntros);
        }
    }
}
