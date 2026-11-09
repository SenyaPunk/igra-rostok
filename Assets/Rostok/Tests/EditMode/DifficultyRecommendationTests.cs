using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public sealed class DifficultyRecommendationTests
    {
        static TrainingMetrics Metrics(int iso, int force, float reaction, int bumps = 0) => new TrainingMetrics
        { ActiveSeconds = 100, BothSeconds = 100 - iso, InBandSeconds = force, ReactionSamples = 1, ReactionTotal = reaction, WallBumps = bumps };

        [Test] public void MissingReactionDoesNotPretendToBeFast()
        {
            var metrics = new TrainingMetrics { ActiveSeconds = 100, InBandSeconds = 90 };
            Assert.AreEqual(DifficultyLevel.Gentle, metrics.Recommend());
            StringAssert.Contains("мало данных", metrics.RecommendationEvidence(ControlTerms.Emg));
            StringAssert.DoesNotContain("0 с", metrics.RecommendationEvidence(ControlTerms.Emg));
        }
        [TestCase(84, 80, 1f, 0, "84%")]
        [TestCase(94, 80, 3.1f, 0, "3,1 с")]
        [TestCase(94, 80, 1f, 4, "4")]
        public void GentleExplainsTheFailedGate(int iso, int force, float reaction, int bumps, string fact)
        {
            var m = Metrics(iso, force, reaction, bumps);
            Assert.AreEqual(DifficultyLevel.Gentle, m.Recommend());
            StringAssert.Contains(fact, m.RecommendationEvidence(ControlTerms.Emg));
        }
        [Test] public void NormalDoesNotClaimForceWasARequirement()
        {
            var m = Metrics(94, 0, 2.5f, 3);
            Assert.AreEqual(DifficultyLevel.Normal, m.Recommend());
            string evidence = m.RecommendationEvidence(ControlTerms.Emg);
            StringAssert.Contains("94%", evidence); StringAssert.Contains("2,5 с", evidence); StringAssert.Contains("3", evidence);
            StringAssert.DoesNotContain("сила", evidence);
        }
        [Test] public void PreciseExplainsAllFourGates()
        {
            var m = Metrics(95, 45, 1.5f, 1);
            Assert.AreEqual(DifficultyLevel.Precise, m.Recommend());
            var evidence = m.RecommendationEvidence(ControlTerms.Emg);
            foreach (string fact in new[] { "95%", "45%", "1,5 с", "стен: 1" }) StringAssert.Contains(fact, evidence);
        }
        [TestCase(94, 71, 1f, 0)]
        [TestCase(99, 44, 1f, 0)]
        [TestCase(99, 71, 1.6f, 0)]
        [TestCase(99, 71, 1f, 2)]
        public void PreciseFailureStillGetsNormal(int iso, int force, float reaction, int bumps)
            => Assert.AreEqual(DifficultyLevel.Normal, Metrics(iso, force, reaction, bumps).Recommend());
        [Test] public void PatternEvidenceAndCalibrationVocabularyHaveNoMuscles()
        {
            foreach (var m in new[] { Metrics(80, 30, 2), Metrics(90, 70, 2), Metrics(99, 70, 1) })
                StringAssert.DoesNotContain("мышц", m.RecommendationEvidence(ControlTerms.Pattern));
            foreach (string text in ControlTerms.Pattern.CalibrationSteps) StringAssert.DoesNotContain("мышц", text);
            StringAssert.DoesNotContain("мышц", ControlTerms.Pattern.DifficultyBackHint);
        }
        [Test] public void PreviewProfilesMakeTheThreeChoicesVisiblyDifferent()
        {
            var gentle = DifficultyProfile.For(DifficultyLevel.Gentle);
            var normal = DifficultyProfile.For(DifficultyLevel.Normal);
            var precise = DifficultyProfile.For(DifficultyLevel.Precise);
            Assert.Greater(gentle.CorridorHalfHeight, normal.CorridorHalfHeight);
            Assert.Greater(normal.CorridorHalfHeight, precise.CorridorHalfHeight);
            Assert.Less(gentle.ForwardSpeed, normal.ForwardSpeed);
            Assert.Less(normal.ForwardSpeed, precise.ForwardSpeed);
            Assert.Greater(gentle.BandMax - gentle.BandMin, normal.BandMax - normal.BandMin);
            Assert.Greater(normal.BandMax - normal.BandMin, precise.BandMax - precise.BandMin);
        }
    }
}
