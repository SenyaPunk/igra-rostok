using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Rostok.Core.Meta
{
    /// <summary>Проверки доступности, планирования и событий локальных целей.</summary>
    public sealed class MetaMissionTests
    {
        static MissionLevelContext Full(string id = "garden")
        {
            return new MissionLevelContext { LevelId = id, TotalSeeds = 2, TotalGates = 2,
                HasAnchors = true, HasGates = true, HasFlowers = true, HasModeSwitches = true, TrackGateAttempts = true };
        }

        static MissionTracker Tracker(MissionKind kind, MissionLevelContext context = null)
        {
            context = context ?? Full();
            var definition = MissionCatalog.All.First(m => m.Kind == kind);
            var tracker = new MissionTracker(new[] { definition }, new[] { context });
            tracker.Emit(GameEvent.Of(GameEventType.LevelStarted, 0, levelId: context.LevelId));
            return tracker;
        }

        static void Emit(MissionTracker tracker, GameEventType type, float value = 0, float time = 1,
            string level = "garden", int stars = 0, DifficultyLevel difficulty = DifficultyLevel.Normal)
        {
            tracker.Emit(GameEvent.Of(type, time, value, level, stars, difficulty));
        }

        static bool Done(MissionTracker tracker) => tracker.ActiveMissions[0].Completed;

        [Test] public void Catalog_HasAtLeastTwelveDistinctKindsAndIds()
        {
            Assert.GreaterOrEqual(MissionCatalog.All.Select(m => m.Kind).Distinct().Count(), 12);
            Assert.AreEqual(MissionCatalog.All.Count, MissionCatalog.All.Select(m => m.Id).Distinct().Count());
            Assert.IsTrue(MissionCatalog.All.All(m => !string.IsNullOrWhiteSpace(m.Text)));
        }

        [Test] public void Catalog_ReturnsIndependentData()
        {
            var first = MissionCatalog.All;
            string expected = first[0].Text;
            first[0].Text = "changed";
            Assert.AreEqual(expected, MissionCatalog.All[0].Text);
        }

        [Test] public void Planner_IsDeterministicAcrossLevelOrderAndDateTimeSuffix()
        {
            var planner = new MissionPlanner();
            var a = planner.Plan("2026-11-08", new[] { Full("b"), Full("a") });
            var b = planner.Plan("2026-11-08T23:00:00-12:00", new[] { Full("a"), Full("b") });
            CollectionAssert.AreEqual(a.Select(m => m.Id), b.Select(m => m.Id));
            CollectionAssert.AreEqual(a.Select(m => m.LevelId), b.Select(m => m.LevelId));
        }

        [Test] public void Planner_DoesNotRepeatYesterday()
        {
            var planner = new MissionPlanner();
            var yesterday = planner.Plan("2026-11-07", new[] { Full() });
            var today = planner.Plan("2026-11-08", new[] { Full() }, yesterday.Select(m => m.Id));
            Assert.AreEqual(3, today.Count);
            Assert.IsEmpty(today.Select(m => m.Id).Intersect(yesterday.Select(m => m.Id)));
        }

        [TestCase(0, 1)] [TestCase(1, 1)] [TestCase(2, 2)] [TestCase(3, 3)] [TestCase(99, 3)]
        public void Planner_ReturnsOneToThreeMissions(int requested, int expected)
        {
            Assert.AreEqual(expected, new MissionPlanner().Plan("2026-11-08", new[] { Full() }, count: requested).Count);
        }

        [Test] public void Planner_RestrictsToUnlockedMechanicsAndKnownTotals()
        {
            var simple = new MissionLevelContext { LevelId = "tutorial", AllowsPrecise = false };
            var seen = new HashSet<MissionKind>();
            for (int day = 1; day <= 28; day++)
                foreach (var mission in new MissionPlanner().Plan("2026-11-" + day.ToString("00"), new[] { simple }))
                    seen.Add(mission.Kind);
            Assert.IsFalse(seen.Contains(MissionKind.PreciseLevel));
            Assert.IsFalse(seen.Contains(MissionKind.AllSeeds));
            Assert.IsFalse(seen.Contains(MissionKind.AnchorStreak));
            Assert.IsFalse(seen.Contains(MissionKind.RestBeforeGates));
            Assert.IsFalse(seen.Contains(MissionKind.AccurateFlowers));
            Assert.IsFalse(seen.Contains(MissionKind.CleanModeSwitches));
            Assert.GreaterOrEqual(seen.Count, 3);
        }

        [Test] public void Planner_UnknownLevelsReturnNoImpossibleMissions_AndBadDateThrows()
        {
            Assert.IsEmpty(new MissionPlanner().Plan("2026-11-08", Array.Empty<MissionLevelContext>()));
            Assert.Throws<ArgumentException>(() => new MissionPlanner().Plan("invalid", new[] { Full() }));
            Assert.Throws<ArgumentException>(() => new MissionPlanner().Plan("11/08/2026", new[] { Full() }));
        }

        [Test] public void CleanLevel_WaitsForSuccessfulCompletion()
        {
            var tracker = Tracker(MissionKind.CleanLevel);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.SeedGripped);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsTrue(Done(tracker), "Хват семени не является случайным сокращением.");
        }

        [Test] public void CleanLevel_AccidentalCoActivationPreventsCompletion()
        {
            var tracker = Tracker(MissionKind.CleanLevel);
            Emit(tracker, GameEventType.CoActivationAccidental);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsFalse(Done(tracker));
        }

        [Test] public void NoWalls_IgnoresOtherLevelEvents()
        {
            var tracker = Tracker(MissionKind.NoWalls);
            Emit(tracker, GameEventType.WallBump, level: "other");
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void NoWalls_ActualBumpPreventsCompletion()
        {
            var tracker = Tracker(MissionKind.NoWalls);
            Emit(tracker, GameEventType.WallBump);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsFalse(Done(tracker));
        }

        [Test] public void BandHold_SumsDurations_RejectsInvalidValues()
        {
            var tracker = Tracker(MissionKind.BandHold);
            Emit(tracker, GameEventType.BandHoldCompleted, float.NaN);
            Emit(tracker, GameEventType.BandHoldCompleted, float.PositiveInfinity);
            Emit(tracker, GameEventType.BandHoldCompleted, -1);
            Emit(tracker, GameEventType.BandHoldCompleted, 4);
            Assert.AreEqual(4, tracker.ActiveMissions[0].Value);
            Emit(tracker, GameEventType.BandHoldCompleted, 6);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void Reactions_RequireThreeConsecutiveStrictlyBelowThreshold()
        {
            var tracker = Tracker(MissionKind.FastReactions);
            Emit(tracker, GameEventType.Reaction, 0.5f);
            Emit(tracker, GameEventType.Reaction, 0.5f);
            Emit(tracker, GameEventType.Reaction, 0.6f);
            Emit(tracker, GameEventType.Reaction, 0.5f);
            Emit(tracker, GameEventType.Reaction, 0.5f);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.Reaction, 0.59f);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void RemovedHookMission_IsAbsentAndOldSavedMissionIsIgnored()
        {
            Assert.IsFalse(MissionCatalog.All.Any(m => m.Kind == MissionKind.AnchorStreak));
            for (int day = 1; day <= 28; day++)
                Assert.IsFalse(new MissionPlanner().Plan("2026-11-" + day.ToString("00"), new[] { Full() })
                    .Any(m => m.Kind == MissionKind.AnchorStreak));
            var legacy = new MissionDefinition { Id = "anchor-streak", Kind = MissionKind.AnchorStreak, Target = 3 };
            Assert.IsEmpty(new MissionTracker(new[] { legacy }, new[] { Full() }).ActiveMissions);
        }

        [Test] public void AllSeeds_CountsDistinctIndicesAndRequiresCompletion()
        {
            var tracker = Tracker(MissionKind.AllSeeds);
            Emit(tracker, GameEventType.SeedCollected, 0);
            Emit(tracker, GameEventType.SeedCollected, 0);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.LevelStarted);
            Emit(tracker, GameEventType.SeedCollected, 0);
            Emit(tracker, GameEventType.SeedCollected, 1);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void FirstTryGates_DoNotInferAttemptsFromOpenedEvents()
        {
            var tracker = Tracker(MissionKind.AllGatesFirstAttempt);
            Emit(tracker, GameEventType.GateOpened);
            Emit(tracker, GameEventType.GateOpened);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsFalse(Done(tracker));
        }

        [Test] public void FirstTryGates_ExplicitSuccessfulAttemptsComplete()
        {
            var tracker = Tracker(MissionKind.AllGatesFirstAttempt);
            tracker.RecordGateAttempt("garden", true);
            Emit(tracker, GameEventType.GateOpened);
            tracker.RecordGateAttempt("garden", true);
            Emit(tracker, GameEventType.GateOpened);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void FirstTryGates_FailedAttemptPreventsCompletion()
        {
            var tracker = Tracker(MissionKind.AllGatesFirstAttempt);
            tracker.RecordGateAttempt("garden", false);
            tracker.RecordGateAttempt("garden", true);
            Emit(tracker, GameEventType.GateOpened);
            tracker.RecordGateAttempt("garden", true);
            Emit(tracker, GameEventType.GateOpened);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsFalse(Done(tracker));
        }

        [Test] public void RestBeforeGates_RequiresFreshRestForEachGate()
        {
            var tracker = Tracker(MissionKind.RestBeforeGates);
            Emit(tracker, GameEventType.RestHoldCompleted, 3, time: 3);
            Emit(tracker, GameEventType.GateOpened, time: 3);
            Emit(tracker, GameEventType.GateOpened, time: 3);
            Emit(tracker, GameEventType.LevelCompleted, time: 4);
            Assert.IsFalse(Done(tracker));
        }

        [Test] public void RestBeforeGates_AllGatesWithFreshRestComplete()
        {
            var tracker = Tracker(MissionKind.RestBeforeGates);
            Emit(tracker, GameEventType.RestHoldCompleted, 3, time: 3);
            Emit(tracker, GameEventType.GateOpened, time: 3.5f);
            Emit(tracker, GameEventType.RestHoldCompleted, 3, time: 7);
            Emit(tracker, GameEventType.GateOpened, time: 7);
            Emit(tracker, GameEventType.LevelCompleted, time: 8);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void AccurateFlowers_ThresholdInclusive_RejectsInvalidAccuracy()
        {
            var tracker = Tracker(MissionKind.AccurateFlowers);
            Emit(tracker, GameEventType.FlowerWatered, 0.79f);
            Emit(tracker, GameEventType.FlowerWatered, float.NaN);
            Emit(tracker, GameEventType.FlowerWatered, 1.01f);
            Emit(tracker, GameEventType.FlowerWatered, 0.8f);
            Emit(tracker, GameEventType.FlowerWatered, 1);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.FlowerWatered, 0.9f);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void ThreeStars_UsesCompletedLevelStars()
        {
            var tracker = Tracker(MissionKind.ThreeStars);
            Emit(tracker, GameEventType.LevelCompleted, stars: 3);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void PreciseLevel_RequiresPreciseMode()
        {
            var tracker = Tracker(MissionKind.PreciseLevel);
            Emit(tracker, GameEventType.LevelCompleted, difficulty: DifficultyLevel.Normal);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.LevelStarted);
            Emit(tracker, GameEventType.LevelCompleted, difficulty: DifficultyLevel.Precise);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void ModeSwitches_ErrorsResetAndRepeatedModeDoesNotCount()
        {
            var tracker = Tracker(MissionKind.CleanModeSwitches);
            Emit(tracker, GameEventType.ModeSwitched, 1);
            Emit(tracker, GameEventType.ModeSwitched, 0);
            Emit(tracker, GameEventType.FlowerMissed);
            Emit(tracker, GameEventType.ModeSwitched, 1);
            Emit(tracker, GameEventType.ModeSwitched, 1);
            Emit(tracker, GameEventType.ModeSwitched, 0);
            Emit(tracker, GameEventType.ModeSwitched, 1);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.ModeSwitched, 0);
            Assert.IsTrue(Done(tracker));
        }

        [Test] public void Completion_IsMonotonic_AndDrainOnlyReturnsNewIds()
        {
            var tracker = Tracker(MissionKind.CleanModeSwitches);
            for (int i = 0; i < 4; i++) Emit(tracker, GameEventType.ModeSwitched, i % 2 == 0 ? 2 : 0);
            Emit(tracker, GameEventType.FlowerMissed);
            Assert.IsTrue(Done(tracker));
            CollectionAssert.AreEqual(new[] { tracker.ActiveMissions[0].Mission.Id }, tracker.DrainCompleted());
            Assert.IsEmpty(tracker.DrainCompleted());
        }

        [Test] public void FailedOrUnstartedLevel_DoesNotCompleteCleanMission()
        {
            var definition = MissionCatalog.All.First(m => m.Kind == MissionKind.CleanLevel);
            var tracker = new MissionTracker(new[] { definition });
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsFalse(Done(tracker));
            Emit(tracker, GameEventType.LevelStarted);
            Emit(tracker, GameEventType.LevelFailed);
            Emit(tracker, GameEventType.LevelCompleted);
            Assert.IsFalse(Done(tracker));
        }

        [Test] public void CollectSeeds_AggregatesAcrossLevelsButIgnoresDuplicateEvents()
        {
            var tracker = Tracker(MissionKind.CollectSeeds);
            for (int i = 0; i < 3; i++) Emit(tracker, GameEventType.SeedCollected, i);
            Emit(tracker, GameEventType.SeedCollected, 0);
            Assert.AreEqual(3, tracker.ActiveMissions[0].Value);
            Emit(tracker, GameEventType.LevelCompleted);
            Emit(tracker, GameEventType.LevelStarted);
            Emit(tracker, GameEventType.SeedCollected, 0);
            Emit(tracker, GameEventType.SeedCollected, 1);
            Assert.IsTrue(Done(tracker));
        }
    }
}
