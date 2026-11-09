using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Meta;

namespace Rostok.Tests
{
    /// <summary>Проверки формулы, истории, опроса и полного пути событий через фасад.</summary>
    public sealed class MetaServiceTests
    {
        static ScoreMetrics Perfect() => new ScoreMetrics
        {
            Accuracy = 1, ActionCount = 10, AverageReactionSeconds = 0,
            CollectedCount = 5, AvailableCollectibles = 5
        };

        static MetaService Started(ProgressData progress = null, string date = "2026-11-08")
        {
            var meta = new MetaService(progress, new[] { new MissionLevelContext { LevelId = "seeds", TotalSeeds = 5 } }, new[] { "seeds" });
            meta.StartSession(date);
            meta.Emit(GameEvent.Of(GameEventType.LevelStarted, 0, levelId: "seeds"));
            return meta;
        }

        [TestCase(DifficultyLevel.Gentle)]
        [TestCase(DifficultyLevel.Normal)]
        [TestCase(DifficultyLevel.Precise)]
        public void PerfectControl_GetsFullScoreAndThreeStars(DifficultyLevel mode)
        {
            var result = ScoreCalculator.Calculate(Perfect(), mode);
            Assert.AreEqual(1000, result.Score);
            Assert.AreEqual(3, result.Stars);
        }

        [Test] public void EmptyMetrics_DoNotAwardPointsForMissingEvidence()
        {
            var result = ScoreCalculator.Calculate(new ScoreMetrics(), DifficultyLevel.Gentle);
            Assert.AreEqual(0, result.Score);
            Assert.AreEqual(0, result.Stars);
        }

        [Test] public void FailedAttempt_HasNoStarsAndReducedScore()
        {
            var result = ScoreCalculator.Calculate(Perfect(), DifficultyLevel.Precise, false);
            Assert.AreEqual(500, result.Score);
            Assert.AreEqual(0, result.Stars);
        }

        [Test] public void SameQuality_HasStricterStarsInPreciseMode()
        {
            var metrics = Perfect(); metrics.AverageReactionSeconds = 1.5f;
            Assert.AreEqual(3, ScoreCalculator.Calculate(metrics, DifficultyLevel.Gentle).Stars);
            Assert.AreEqual(2, ScoreCalculator.Calculate(metrics, DifficultyLevel.Precise).Stars);
        }

        [Test] public void AccidentalCoActivation_LowersScore()
        {
            var metrics = Perfect(); metrics.AccidentalCoActivations = 5;
            Assert.Less(ScoreCalculator.Calculate(metrics, DifficultyLevel.Normal).Score, 1000);
        }

        [Test] public void InvalidAndExcessiveMetrics_StayInScoreRange()
        {
            var metrics = new ScoreMetrics { Accuracy = float.NaN, ActionCount = -1, AverageReactionSeconds = float.PositiveInfinity, CollectedCount = int.MaxValue, AvailableCollectibles = 1 };
            var result = ScoreCalculator.Calculate(metrics, DifficultyLevel.Gentle);
            Assert.That(result.Score, Is.InRange(0, 1000));
            Assert.That(result.Performance, Is.InRange(0f, 1f));
        }

        [Test] public void NullMetrics_AreRejected() => Assert.Throws<ArgumentNullException>(() => ScoreCalculator.Calculate(null, DifficultyLevel.Normal));

        [Test] public void LevelWithoutCollectibles_CanStillReceiveThreeStars()
        {
            var metrics = Perfect(); metrics.AvailableCollectibles = 0; metrics.CollectedCount = 0;
            Assert.AreEqual(3, ScoreCalculator.Calculate(metrics, DifficultyLevel.Precise).Stars);
        }

        [Test] public void Progress_AccumulatesScoreAndKeepsBestStars()
        {
            var data = new ProgressData();
            data.AddSession(new SessionRecord { LevelId = "a", Score = 1000, Stars = 3 });
            data.AddSession(new SessionRecord { LevelId = "a", Score = 500, Stars = 1 });
            Assert.AreEqual(1500, data.TotalScore);
            Assert.AreEqual(2, data.PlayerLevel);
            Assert.AreEqual(3, data.LevelStars.Single().Stars);
        }

        [Test] public void FailedRecord_DoesNotGrantBestStars()
        {
            var data = new ProgressData();
            var record = new SessionRecord { LevelId = "a", Completed = false, Stars = 3, Score = 20 };
            data.AddSession(record);
            Assert.AreEqual(0, record.Stars);
            Assert.IsEmpty(data.LevelStars);
        }

        [Test] public void Progress_TotalScoreCannotOverflow()
        {
            var data = new ProgressData { TotalScore = int.MaxValue - 1 };
            data.AddSession(new SessionRecord { Score = 100 });
            Assert.AreEqual(int.MaxValue, data.TotalScore);
            Assert.Greater(data.PlayerLevel, 0);
        }

        [Test] public void MissingSerializedLists_AreRestored()
        {
            var data = new ProgressData { Sessions = null, LevelStars = null, Statistics = null, LastPlannedMissionIds = null };
            data.AddSession(new SessionRecord { LevelId = "a" });
            Assert.AreEqual(1, data.Sessions.Count);
            Assert.NotNull(data.Statistics);
            Assert.NotNull(data.LastPlannedMissionIds);
        }

        [TestCase(0, false)]
        [TestCase(1, true)]
        [TestCase(5, true)]
        [TestCase(6, false)]
        public void SurveyRating_HasOneToFiveBounds(int rating, bool valid)
            => Assert.AreEqual(valid, new FeedbackSurvey { Rating = rating }.IsValid());

        [Test] public void Survey_RejectsUnknownDuplicateAndContradictoryTags()
        {
            Assert.False(new FeedbackSurvey { Rating = 3, Tags = new List<string> { "чужой тег" } }.IsValid());
            Assert.False(new FeedbackSurvey { Rating = 3, Tags = new List<string> { "устаёт рука", "устаёт рука" } }.IsValid());
            Assert.False(new FeedbackSurvey { Rating = 3, Tags = new List<string> { "всё понятно", "устаёт рука" } }.IsValid());
        }

        [Test] public void Survey_SavesIndependentTagList()
        {
            var record = new SessionRecord();
            var survey = new FeedbackSurvey { Rating = 4, Tags = new List<string> { "путаю мышцы" } };
            survey.ApplyTo(record); survey.Tags.Clear();
            Assert.AreEqual(4, record.SurveyRating);
            Assert.AreEqual("путаю мышцы", record.DifficultyTags.Single());
        }

        [Test] public void Facade_ProducesPersistedResultAndAwards()
        {
            var meta = Started();
            meta.Emit(GameEvent.Of(GameEventType.SeedCollected, 1, 1, "seeds"));
            meta.Step(new ProcessedSignal(.4f, .4f, true, true, ControlState.Both, .4f, .4f), 2f, true);
            meta.Emit(GameEvent.Of(GameEventType.SeedGripped, 2, 0, "seeds"));
            meta.Emit(GameEvent.Of(GameEventType.CapsuleCracked, 2.5f, 1, "seeds"));
            var result = meta.CompleteLevel(Perfect(), 10);
            Assert.AreEqual(1000, result.Score.Score);
            Assert.AreEqual(3, result.Record.Stars);
            Assert.AreEqual(1, result.Record.SeedsCollected);
            Assert.AreEqual(1, result.Record.SeedsGripped);
            Assert.AreEqual(1, result.Record.CapsuleCracks);
            Assert.AreEqual(10, result.Record.DurationSeconds);
            Assert.AreSame(result.Record, meta.Progress.Sessions.Single());
            Assert.That(result.NewAchievements.Select(x => x.Id), Does.Contain("first_seed"));
            Assert.That(result.NewAchievements.Select(x => x.Id), Does.Contain("all_stars"));
        }

        [Test] public void CapsuleEvents_CountCracksWithoutDuplicatingSeedsOrReducingScore()
        {
            var meta = Started();
            meta.Emit(GameEvent.Of(GameEventType.SeedCollected, 1f, 1, "seeds"));
            meta.Emit(GameEvent.Of(GameEventType.SeedGripped, 1f, 0, "seeds"));
            var scoreBeforeCrack = ScoreCalculator.Calculate(meta.CurrentScoreMetrics(5), DifficultyLevel.Normal).Score;
            meta.Emit(GameEvent.Of(GameEventType.CapsuleCracked, 1.2f, 1, "seeds"));
            meta.Emit(GameEvent.Of(GameEventType.CapsuleRegrown, 2.7f, 1, "seeds"));
            Assert.That(ScoreCalculator.Calculate(meta.CurrentScoreMetrics(5), DifficultyLevel.Normal).Score,
                Is.EqualTo(scoreBeforeCrack));
            var result = meta.CompleteLevel(Perfect(), 3f);
            Assert.That(result.Record.SeedsCollected, Is.EqualTo(1));
            Assert.That(result.Record.SeedsGripped, Is.EqualTo(1));
            Assert.That(result.Record.CapsuleCracks, Is.EqualTo(1));
            Assert.That(result.Record.AccidentalCoActivations, Is.Zero);
            Assert.That(result.Score.Score, Is.EqualTo(1000));
            var export = SessionExport.Create(meta.Progress, "2026-11-09");
            Assert.That(export.Sessions.Single().CapsuleCracks, Is.EqualTo(1));
            Assert.That(export.Sessions.Single().SeedsGripped, Is.EqualTo(1));
            result.Record.CapsuleCracks = 99;
            Assert.That(export.Sessions.Single().CapsuleCracks, Is.EqualTo(1));
        }

        [Test] public void Facade_ConsumesContractScoreAndIgnoresDuplicateCompletion()
        {
            var meta = Started();
            var completed = GameEvent.Of(GameEventType.LevelCompleted, 4, 700, "seeds", 2);
            meta.Emit(completed); meta.Emit(completed);
            Assert.AreEqual(700, meta.Progress.TotalScore);
            Assert.AreEqual(1, meta.Progress.Sessions.Count);
            Assert.AreEqual(2, meta.LastResult.Record.Stars);
        }

        [Test] public void Facade_IgnoresEventsFromOtherLevels()
        {
            var meta = Started();
            meta.Emit(GameEvent.Of(GameEventType.SeedCollected, 1000, 1, "other"));
            meta.Emit(GameEvent.Of(GameEventType.SeedCollected, 1, 1, "seeds"));
            meta.CompleteLevel(Perfect(), 2);
            Assert.AreEqual(1, meta.Progress.Statistics.SeedsCollected);
        }

        [Test] public void Facade_NewSessionCanRestartClockAtZero()
        {
            var meta = Started(); meta.CompleteLevel(Perfect(), 20);
            meta.Emit(GameEvent.Of(GameEventType.SessionStarted, 0));
            meta.Emit(GameEvent.Of(GameEventType.LevelStarted, 0, levelId: "seeds"));
            meta.CompleteLevel(Perfect(), 2);
            Assert.AreEqual(2, meta.Progress.Sessions.Count);
        }

        [Test] public void Facade_PlanSurvivesReloadAndAvoidsYesterday()
        {
            var data = new ProgressData();
            var first = Started(data, "2026-11-07");
            var yesterday = first.ActiveMissions.Select(x => x.Mission.Id).ToArray();
            first.CompleteLevel(Perfect(), 2);
            var next = Started(data, "2026-11-08");
            var today = next.ActiveMissions.Select(x => x.Mission.Id).ToArray();
            var reload = Started(data, "2026-11-08");
            CollectionAssert.AreEqual(today, reload.ActiveMissions.Select(x => x.Mission.Id));
            Assert.IsEmpty(yesterday.Intersect(today));
        }

        [Test] public void Facade_ReceivesFatigueWarningAndLowersDifficulty()
        {
            var meta = Started(); int warnings = 0;
            meta.Warning += _ => warnings++;
            meta.Step(new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0), 901);
            var result = meta.CompleteLevel(Perfect(), 902);
            Assert.AreEqual(1, warnings);
            Assert.AreEqual(FatigueLevel.Rest, result.Fatigue);
            Assert.True(result.Record.Fatigued);
            Assert.Less(meta.Adaptive.Coefficient, .5f);
        }

        [Test] public void Facade_SurveyUpdatesSavedRecord()
        {
            var meta = Started(); meta.CompleteLevel(Perfect(), 1);
            meta.SubmitSurvey(new FeedbackSurvey { Rating = 5, Tags = new List<string> { "всё понятно" } });
            Assert.AreEqual(5, meta.Progress.Sessions.Single().SurveyRating);
            Assert.AreEqual(5, meta.LastResult.Record.SurveyRating);
        }

        [Test] public void Facade_RejectsInvalidDateAndMissingAttempt()
        {
            var meta = new MetaService();
            Assert.Throws<ArgumentException>(() => meta.StartSession("не дата"));
            Assert.Throws<InvalidOperationException>(() => meta.CompleteLevel(Perfect(), 1));
            Assert.Throws<InvalidOperationException>(() => meta.SubmitSurvey(new FeedbackSurvey { Rating = 2 }));
        }

        [Test] public void Facade_IntentionalBothDoesNotReduceIsolation()
        {
            var meta = Started();
            meta.Step(new ProcessedSignal(.4f, 0, true, false, ControlState.Up, .4f, 0), 1);
            meta.Step(new ProcessedSignal(.8f, .8f, true, true, ControlState.Both, .8f, .8f), 2, true);
            var result = meta.CompleteLevel(Perfect(), 3);
            Assert.AreEqual(100, result.Record.IsolationPercent);
            Assert.AreEqual(100, result.Record.ForceControlPercent);
        }

        [Test] public void Facade_ZeroReactionIsValidAndEndStopsMonitoring()
        {
            var meta = Started();
            meta.Emit(GameEvent.Of(GameEventType.Reaction, 1, 0));
            var result = meta.CompleteLevel(Perfect(), 2);
            Assert.AreEqual(0, result.Record.AverageReactionSeconds);
            meta.EndSession(); int warnings = 0; meta.Warning += _ => warnings++;
            meta.Step(new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0), 1000);
            Assert.AreEqual(0, warnings);
        }
    }
}
