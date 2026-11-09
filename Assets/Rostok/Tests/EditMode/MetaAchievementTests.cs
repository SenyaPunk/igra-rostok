using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Meta;

namespace Rostok.Tests
{
    /// <summary>Проверки накопления достижений и независимого снимка истории.</summary>
    public sealed class MetaAchievementTests
    {
        static bool Has(IEnumerable<AchievementDefinition> achievements, string id) => achievements.Any(a => a.Id == id);

        [Test]
        public void Catalog_HasFifteenUniqueDescriptions()
        {
            Assert.AreEqual(15, AchievementCatalog.All.Count);
            Assert.AreEqual(15, AchievementCatalog.All.Select(a => a.Id).Distinct().Count());
            Assert.IsTrue(AchievementCatalog.All.All(a => !string.IsNullOrWhiteSpace(a.Title) && !string.IsNullOrWhiteSpace(a.Description)));
        }

        [Test]
        public void EmptyProgress_DoesNotUnlockAnything()
        {
            Assert.IsEmpty(new AchievementTracker(new ProgressData()).Evaluate());
        }

        [Test]
        public void SeedEvent_UnlocksOnlyOnceAcrossReload()
        {
            var progress = new ProgressData();
            var tracker = new AchievementTracker(progress);
            tracker.Emit(GameEvent.Of(GameEventType.SeedCollected, 1));
            Assert.IsTrue(Has(tracker.Evaluate(), "first_seed"));
            Assert.IsEmpty(tracker.Evaluate());
            Assert.IsEmpty(new AchievementTracker(progress).Evaluate());
        }

        [Test]
        public void TenSessions_ExcludeFailedAttempts()
        {
            var progress = new ProgressData();
            for (int i = 0; i < 9; i++) progress.Sessions.Add(new SessionRecord { Completed = true });
            progress.Sessions.Add(new SessionRecord { Completed = false });
            var tracker = new AchievementTracker(progress);
            Assert.IsFalse(Has(tracker.Evaluate(), "sessions_10"));
            progress.Sessions.Add(new SessionRecord { Completed = true });
            Assert.IsTrue(Has(tracker.Evaluate(), "sessions_10"));
        }

        [Test]
        public void WeekStreak_UsesDistinctLocalCalendarDays()
        {
            var progress = new ProgressData();
            for (int day = 1; day <= 7; day++)
            {
                progress.Sessions.Add(new SessionRecord { DateIso = $"2026-11-{day:00}T00:15:00+03:00" });
                progress.Sessions.Add(new SessionRecord { DateIso = $"2026-11-{day:00}T23:00:00+03:00" });
            }
            Assert.IsTrue(Has(new AchievementTracker(progress).Evaluate(), "week_streak"));
        }

        [Test]
        public void WeekStreak_GapAndBadDatesDoNotCount()
        {
            var progress = new ProgressData();
            foreach (int day in new[] { 1, 2, 3, 5, 6, 7, 8 })
                progress.Sessions.Add(new SessionRecord { DateIso = $"2026-11-{day:00}" });
            progress.Sessions.Add(new SessionRecord { DateIso = "invalid" });
            progress.Sessions.Add(new SessionRecord { DateIso = "2026-11-04", Completed = false });
            Assert.IsFalse(Has(new AchievementTracker(progress).Evaluate(), "week_streak"));
        }

        [Test]
        public void IsolationThreshold_IsInclusiveAndNeedsMeasuredDuration()
        {
            var progress = new ProgressData();
            var session = new SessionRecord { IsolationPercent = 95f, DurationSeconds = 0f };
            progress.Sessions.Add(session);
            var tracker = new AchievementTracker(progress);
            Assert.IsFalse(Has(tracker.Evaluate(), "isolation_95"));
            session.DurationSeconds = 60f;
            Assert.IsTrue(Has(tracker.Evaluate(), "isolation_95"));
        }

        [Test]
        public void ForceAndReaction_IncludeExactThresholds()
        {
            var progress = new ProgressData();
            progress.Sessions.Add(new SessionRecord { DurationSeconds = 60f, ForceControlPercent = 80f, AverageReactionSeconds = 0.6f });
            var newly = new AchievementTracker(progress).Evaluate();
            Assert.IsTrue(Has(newly, "force_80"));
            Assert.IsTrue(Has(newly, "quick_reaction"));
        }

        [Test]
        public void MissingReaction_DoesNotUnlockFastReaction()
        {
            var progress = new ProgressData();
            progress.Sessions.Add(new SessionRecord { AverageReactionSeconds = -1f });
            progress.Sessions.Add(new SessionRecord { AverageReactionSeconds = 0f });
            Assert.IsFalse(Has(new AchievementTracker(progress).Evaluate(), "quick_reaction"));
        }

        [Test]
        public void FiftyAnchors_UseEventsAndRestoreHistoricalTotals()
        {
            var progress = new ProgressData();
            progress.Sessions.Add(new SessionRecord { AnchorGrabs = 49 });
            var tracker = new AchievementTracker(progress);
            Assert.IsFalse(Has(tracker.Evaluate(), "anchors_50"));
            tracker.Emit(GameEvent.Of(GameEventType.AnchorGrab, 1));
            Assert.IsTrue(Has(tracker.Evaluate(), "anchors_50"));
            Assert.AreEqual(50, progress.Statistics.AnchorGrabs);
        }

        [Test]
        public void RecordedEvents_AreNotAddedTwiceOnEvaluate()
        {
            var progress = new ProgressData();
            var tracker = new AchievementTracker(progress);
            for (int i = 0; i < 30; i++) tracker.Emit(GameEvent.Of(GameEventType.AnchorGrab, i));
            progress.Sessions.Add(new SessionRecord { AnchorGrabs = 30 });
            Assert.IsFalse(Has(tracker.Evaluate(), "anchors_50"));
            Assert.AreEqual(30, progress.Statistics.AnchorGrabs);
        }

        [Test]
        public void EventTotals_UnlockSeedsGatesAndFlowers()
        {
            var progress = new ProgressData();
            var tracker = new AchievementTracker(progress);
            for (int i = 0; i < 100; i++) tracker.Emit(GameEvent.Of(GameEventType.SeedCollected, i));
            for (int i = 0; i < 10; i++) tracker.Emit(GameEvent.Of(GameEventType.GateOpened, i));
            for (int i = 0; i < 20; i++) tracker.Emit(GameEvent.Of(GameEventType.FlowerWatered, i, 1f));
            var newly = tracker.Evaluate();
            Assert.IsTrue(Has(newly, "seeds_100"));
            Assert.IsTrue(Has(newly, "gates_10"));
            Assert.IsTrue(Has(newly, "flowers_20"));
        }

        [Test]
        public void PreciseAndCleanLevel_RequireCompletion()
        {
            var progress = new ProgressData();
            var record = new SessionRecord { Completed = false, Difficulty = DifficultyLevel.Precise, DurationSeconds = 60 };
            progress.Sessions.Add(record);
            var tracker = new AchievementTracker(progress);
            var first = tracker.Evaluate();
            Assert.IsFalse(Has(first, "precise_level"));
            Assert.IsFalse(Has(first, "clean_level"));
            record.Completed = true;
            var second = tracker.Evaluate();
            Assert.IsTrue(Has(second, "precise_level"));
            Assert.IsTrue(Has(second, "clean_level"));
        }

        [Test]
        public void AllStars_NeedsEveryExplicitlyRequiredLevel()
        {
            var progress = new ProgressData();
            progress.LevelStars.Add(new LevelStarRecord { LevelId = "seeds", Stars = 3 });
            var tracker = new AchievementTracker(progress, new[] { "seeds", "gates" });
            Assert.IsFalse(Has(tracker.Evaluate(), "all_stars"));
            progress.LevelStars.Add(new LevelStarRecord { LevelId = "gates", Stars = 3 });
            Assert.IsTrue(Has(tracker.Evaluate(), "all_stars"));
            Assert.IsFalse(Has(new AchievementTracker(new ProgressData()).Evaluate(), "all_stars"));
        }

        [Test]
        public void ThreeStars_CanUnlockFromPersistedBestResult()
        {
            var progress = new ProgressData();
            progress.LevelStars.Add(new LevelStarRecord { LevelId = "seeds", Stars = 3 });
            Assert.IsTrue(Has(new AchievementTracker(progress).Evaluate(), "three_stars"));
        }

        [Test]
        public void NullCollections_AreRecoveredWithoutVacuousAwards()
        {
            var progress = new ProgressData { Sessions = null, LevelStars = null, Statistics = null, UnlockedAchievementIds = null };
            Assert.IsEmpty(new AchievementTracker(progress).Evaluate());
        }

        [Test]
        public void InvalidEventTime_IsIgnoredAndCountersSaturate()
        {
            var progress = new ProgressData();
            var tracker = new AchievementTracker(progress);
            tracker.Emit(GameEvent.Of(GameEventType.SeedCollected, float.NaN));
            tracker.Emit(GameEvent.Of(GameEventType.SeedCollected, -1));
            Assert.AreEqual(0, progress.Statistics.SeedsCollected);
            progress.Statistics.SeedsCollected = int.MaxValue;
            tracker.Emit(GameEvent.Of(GameEventType.SeedCollected, 1));
            Assert.AreEqual(int.MaxValue, progress.Statistics.SeedsCollected);
        }

        [Test]
        public void Export_IsDeepSnapshotOfAllMutableLists()
        {
            var progress = new ProgressData { TotalScore = 400, PlayerLevel = 2 };
            progress.Sessions.Add(new SessionRecord { Score = 400, DifficultyTags = new List<string> { "устаёт рука" } });
            progress.LevelStars.Add(new LevelStarRecord { LevelId = "seeds", Stars = 2 });
            progress.UnlockedAchievementIds.Add("first_seed");
            progress.CompletedMissionIds.Add("clean");
            progress.LastMissionDateIso = "2026-11-08";
            progress.PreviousMissionDateIso = "2026-11-07";
            progress.LastPlannedMissionIds.Add("clean");
            progress.PreviousMissionIds.Add("force");
            progress.Statistics.SeedsCollected = 3;
            var export = SessionExport.Create(progress, "2026-11-08T12:00:00+03:00");
            progress.Sessions[0].Score = 0;
            progress.Sessions[0].DifficultyTags.Clear();
            progress.LevelStars[0].Stars = 0;
            progress.UnlockedAchievementIds.Clear();
            progress.CompletedMissionIds.Clear();
            progress.LastPlannedMissionIds.Clear();
            progress.PreviousMissionIds.Clear();
            progress.Statistics.SeedsCollected = 0;
            Assert.AreEqual(400, export.Sessions[0].Score);
            Assert.AreEqual(1, export.Sessions[0].DifficultyTags.Count);
            Assert.AreEqual(2, export.LevelStars[0].Stars);
            Assert.AreEqual(1, export.UnlockedAchievementIds.Count);
            Assert.AreEqual(1, export.CompletedMissionIds.Count);
            Assert.AreEqual("2026-11-08", export.LastMissionDateIso);
            Assert.AreEqual("2026-11-07", export.PreviousMissionDateIso);
            Assert.AreEqual(1, export.LastPlannedMissionIds.Count);
            Assert.AreEqual(1, export.PreviousMissionIds.Count);
            Assert.AreEqual(3, export.Statistics.SeedsCollected);
            Assert.AreEqual(400, export.TotalScore);
            Assert.AreEqual(2, export.PlayerLevel);
        }
    }
}
