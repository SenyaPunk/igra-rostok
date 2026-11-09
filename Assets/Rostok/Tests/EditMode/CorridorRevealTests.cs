using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public sealed class CorridorRevealTests
    {
        static FlightRoute Straight() => new FlightRoute(new[] { (0f, 2f), (20f, 2f) });
        [TestCase(0f, .05f)]
        [TestCase(.55f, .05f)]
        [TestCase(.95f, .8f)]
        [TestCase(1f, .8f)]
        [TestCase(-1f, .8f)]
        public void NormalHasQuietCenterAndVisibleWall(float offset, float expected)
            => Assert.That(CorridorReveal.ProximityAlpha(offset, DifficultyLevel.Normal), Is.EqualTo(expected).Within(.0001));

        [Test] public void PreciseRevealsLaterAndHasShorterTrail()
        {
            Assert.AreEqual(.05f, CorridorReveal.ProximityAlpha(.7f, DifficultyLevel.Precise));
            Assert.Greater(CorridorReveal.ProximityAlpha(.7f, DifficultyLevel.Normal), .2f);
            Assert.That(CorridorReveal.ProximityAlpha(.97f, DifficultyLevel.Precise), Is.EqualTo(.8f).Within(.0001));
            Assert.AreEqual(3f, CorridorReveal.TrailSeconds(DifficultyLevel.Precise));
            Assert.AreEqual(4.5f, CorridorReveal.TrailSeconds(DifficultyLevel.Normal));
        }

        [Test] public void BendWarnsAtUnchangedHeightWithinOneSecond()
        {
            var bend = new FlightRoute(new[] { (0f, 2f), (3f, 2f), (4.2f, 4f), (8f, 4f) });
            Assert.AreEqual(.38f, CorridorReveal.EdgeTarget(bend, 3f, 3f, 2f, .9f, 1.8f, DifficultyLevel.Normal, false));
            Assert.Greater(CorridorReveal.EdgeTarget(bend, 4.2f, 3f, 2f, .9f, 1.8f, DifficultyLevel.Normal, false), .75f);
            Assert.That(CorridorReveal.EdgeTarget(bend, 5f, 3f, 2f, .9f, 1.8f, DifficultyLevel.Normal, false), Is.EqualTo(.78f).Within(.0001));
        }

        [Test] public void DistantEdgesAndPassedTrailFadeOut()
        {
            Assert.AreEqual(0f, CorridorReveal.TrailAlpha(2f, 3f, 1.8f, DifficultyLevel.Normal));
            Assert.AreEqual(.25f, CorridorReveal.TrailAlpha(4f, 3f, 1.8f, DifficultyLevel.Normal));
            Assert.AreEqual(0f, CorridorReveal.TrailAlpha(12f, 3f, 1.8f, DifficultyLevel.Normal));
            Assert.AreEqual(.38f, CorridorReveal.EdgeTarget(Straight(), 16f, 3f, 2f, .9f, 1.8f, DifficultyLevel.Normal, false));
        }

        [TestCase(4f)]
        [TestCase(0f)]
        public void PredictionIncludesExactlyOneSecondForBothBendDirections(float height)
        {
            var bend = new FlightRoute(new[] { (0f, 2f), (1f, height), (3f, height) });
            Assert.AreEqual(.78f, CorridorReveal.EdgeTarget(bend, 1f, 0, 2, .9f, 1f, DifficultyLevel.Normal, false));
            Assert.AreEqual(.78f, CorridorReveal.EdgeTarget(bend, 1.01f, 0, 2, .9f, 1f, DifficultyLevel.Normal, false));
        }

        [TestCase(DifficultyLevel.Gentle, false)]
        [TestCase(DifficultyLevel.Normal, true)]
        [TestCase(DifficultyLevel.Precise, true)]
        public void GentleAndAccessibilityShowWholeCorridor(DifficultyLevel mode, bool always)
            => Assert.AreEqual(always?.55f:.44f, CorridorReveal.EdgeTarget(Straight(), 16f, 3f, 2f, .9f, 1.8f, mode, always));

        [Test] public void SmoothingHasPointFifteenSecondTimeConstant()
        {
            var a = new CorridorAlpha(.05f);
            Assert.That(a.Step(.8f, .15f), Is.EqualTo(.05f + .75f * (1f - 1f / (float)System.Math.E)).Within(.00001));
            Assert.That(a.Step(.8f, 0), Is.LessThan(.8f));
        }

        [Test] public void HysteresisSuppressesSmallJitterWithoutThresholdFlashing()
        {
            var a = new CorridorAlpha(CorridorReveal.ProximityAlpha(.75f, DifficultyLevel.Normal));
            float initial = a.Value;
            for (int i = 0; i < 240; i++)
                a.Step(CorridorReveal.ProximityAlpha(i % 2 == 0 ? .751f : .749f, DifficultyLevel.Normal), 1f / 60);
            Assert.AreEqual(initial, a.Value);
            for (int i = 0; i < 60; i++) a.Step(.8f, 1f / 60);
            Assert.Greater(a.Value, .79f);
            for (int i = 0; i < 60; i++) a.Step(.05f, 1f / 60);
            Assert.Less(a.Value, .06f);
        }

        [Test] public void ResponseIsIndependentOfFrameRate()
        {
            var slow = new CorridorAlpha(.05f); var fast = slow;
            for (int i = 0; i < 15; i++) slow.Step(.8f, 1f / 30);
            for (int i = 0; i < 60; i++) fast.Step(.8f, 1f / 120);
            Assert.That(slow.Value, Is.EqualTo(fast.Value).Within(.00001));
        }

        [Test] public void AccessibilityDefaultsFollowTextAndContrastUntilExplicitChoice()
        {
            var a = new AccessibilitySettings(); Assert.IsFalse(a.ShowCorridor);
            a.LargeText = true; Assert.IsTrue(a.ShowCorridor);
            a.LargeText = false; a.HighContrast = true; Assert.IsTrue(a.ShowCorridor);
            a.SetAlwaysShowCorridor(false); Assert.IsFalse(a.ShowCorridor);
            a.HighContrast = false; a.LargeText = true; Assert.IsFalse(a.ShowCorridor);
            a.SetAlwaysShowCorridor(true); a.LargeText = false; Assert.IsTrue(a.ShowCorridor);
        }

        [Test] public void MiddleMetricCountsDeliveryTimeAndUsesActualCollisionTolerance()
        {
            var m = new TrainingMetrics(); Assert.IsNull(m.CorridorMiddlePercent);
            m.StepCorridor(2, 2, 1, 3);
            m.StepCorridor(2.8f, 2, 1, 1);
            m.StepCorridor(2.81f, 2, 1, 1);
            m.StepCorridor(2, 2, 1, 0);
            Assert.AreEqual(80, m.CorridorMiddlePercent);
        }
    }
}
