using System;
using System.Linq;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Meta;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    public sealed class MetaIntegrationTests
    {
        [Test] public void ContinuousBandTime_IsNotAddedAgainByHoldEvents()
        {
            var mission = MissionCatalog.All.First(x => x.Kind == MissionKind.BandHold);
            var tracker = new MissionTracker(new[] { mission });
            tracker.Emit(GameEvent.Of(GameEventType.LevelStarted, 0, levelId: "room"));
            tracker.RecordBandTime(4);
            tracker.Emit(GameEvent.Of(GameEventType.BandHoldCompleted, 4, 4, "room"));
            Assert.AreEqual(4, tracker.ActiveMissions[0].Value);
            tracker.RecordBandTime(6);
            Assert.IsTrue(tracker.ActiveMissions[0].Completed);
            CollectionAssert.AreEqual(new[] { mission.Id }, tracker.DrainCompleted());
            Assert.IsEmpty(tracker.DrainCompleted());
        }

        [Test] public void DailyMissionProgress_SurvivesRestartAndResetsOnNewDay()
        {
            var context = new[] { new MissionLevelContext { LevelId = "room", TotalSeeds = 5 } };
            MetaService meta = null;
            string date = null;
            for (int day = 1; day <= 28; day++)
            {
                date = "2026-11-" + day.ToString("00");
                meta = new MetaService(unlockedLevels: context);
                meta.StartSession(date);
                if (meta.ActiveMissions.Any(x => x.Mission.Kind == MissionKind.CollectSeeds)) break;
            }
            Assert.IsTrue(meta.ActiveMissions.Any(x => x.Mission.Kind == MissionKind.CollectSeeds));
            meta.Emit(GameEvent.Of(GameEventType.LevelStarted, 0, levelId: "room"));
            meta.Emit(GameEvent.Of(GameEventType.SeedCollected, 1, 1, "room"));
            var restored = new MetaService(meta.Progress, context);
            restored.StartSession(date);
            Assert.AreEqual(1, restored.ActiveMissions.First(x => x.Mission.Kind == MissionKind.CollectSeeds).Value);
            restored.StartSession(DateTime.Parse(date).AddDays(1).ToString("yyyy-MM-dd"));
            Assert.IsTrue(restored.ActiveMissions.All(x => x.Value == 0 && !x.Completed));
        }

        [Test] public void PatternMetaCatalogs_DoNotMentionMusclesAndRefreshAfterSourceChange()
        {
            var before = ControlTerms.Current;
            try
            {
                ControlTerms.Current = ControlTerms.Emg;
                StringAssert.Contains("мышц", AchievementCatalog.All.First(x => x.Id == "isolation_95").Title);
                ControlTerms.Current = ControlTerms.Pattern;
                foreach (var item in AchievementCatalog.All)
                    StringAssert.DoesNotContain("мышц", (item.Title + item.Description).ToLowerInvariant(), item.Id);
                foreach (var item in MissionCatalog.All)
                    StringAssert.DoesNotContain("мышц", item.Text.ToLowerInvariant(), item.Id);
                foreach (var tag in FeedbackSurvey.AllowedTags) StringAssert.DoesNotContain("мышц", tag);
                Assert.IsTrue(new FeedbackSurvey { Rating = 3, Tags = { ControlTerms.Current.FeedbackConfusionTag } }.IsValid());
                Assert.AreEqual("Один жест", AchievementCatalog.All.First(x => x.Id == "isolation_95").Title);
            }
            finally { ControlTerms.Current = before; }
        }

        [Test] public void RuntimeScore_UsesTheActualLevelBandAndNormalizedForce()
        {
            var profile = LevelCatalog.Create("seed-hall", DifficultyLevel.Gentle).Profile;
            var meta = new MetaService();
            meta.StartSession("2026-11-09");
            meta.Emit(GameEvent.Of(GameEventType.LevelStarted, 0, levelId: "seed-hall", difficulty: DifficultyLevel.Gentle));
            // .19 is inside the level's widened band but outside the base profile's .20 lower limit.
            meta.Step(new ProcessedSignal(.45f, 0, true, false, ControlState.Up, .19f, 0), 1,
                bandMin: profile.BandMin, bandMax: profile.BandMax);
            // Raw amplitude remains inside the band, normalized force is too high.
            meta.Step(new ProcessedSignal(.45f, 0, true, false, ControlState.Up, .90f, 0), 2,
                bandMin: profile.BandMin, bandMax: profile.BandMax);
            var result = meta.CompleteLevel(meta.CurrentScoreMetrics(0), 2);
            Assert.AreEqual(50, result.Record.ForceControlPercent);
            Assert.AreEqual(100, result.Record.IsolationPercent);
        }

        [Test] public void RestBeforeGate_AllowsTimeForTheGateHold()
        {
            var mission = MissionCatalog.All.First(x => x.Kind == MissionKind.RestBeforeGates);
            var tracker = new MissionTracker(new[] { mission }, new[] { new MissionLevelContext { LevelId = "room", HasGates = true, TotalGates = 1 } });
            tracker.Emit(GameEvent.Of(GameEventType.LevelStarted, 0, levelId: "room"));
            tracker.Emit(GameEvent.Of(GameEventType.RestHoldCompleted, 3, 3, "room"));
            tracker.Emit(GameEvent.Of(GameEventType.BandHoldCompleted, 5.5f, 2.5f, "room"));
            tracker.Emit(GameEvent.Of(GameEventType.GateOpened, 5.5f, levelId: "room"));
            tracker.Emit(GameEvent.Of(GameEventType.LevelCompleted, 6, levelId: "room"));
            Assert.IsTrue(tracker.ActiveMissions[0].Completed);
        }
    }
}
