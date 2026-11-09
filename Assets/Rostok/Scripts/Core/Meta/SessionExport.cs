using System;
using System.Collections.Generic;

namespace Rostok.Core.Meta
{
    /// <summary>Независимый снимок истории для выгрузки через JsonUtility врачу, команде или жюри.</summary>
    [Serializable]
    public sealed class SessionExport
    {
        public int Version = 1;
        public string ExportedAtIso;
        public List<SessionRecord> Sessions = new List<SessionRecord>();
        public List<string> UnlockedAchievementIds = new List<string>();
        public List<string> CompletedMissionIds = new List<string>();
        public string LastMissionDateIso;
        public string PreviousMissionDateIso;
        public List<string> LastPlannedMissionIds = new List<string>();
        public List<string> PreviousMissionIds = new List<string>();
        public List<LevelStarRecord> LevelStars = new List<LevelStarRecord>();
        public int TotalScore;
        public int PlayerLevel;
        public MetaStatistics Statistics = new MetaStatistics();

        public static SessionExport Create(ProgressData progress, string exportedAtIso)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            var result = new SessionExport
            {
                ExportedAtIso = exportedAtIso,
                TotalScore = progress.TotalScore,
                PlayerLevel = progress.PlayerLevel,
                LastMissionDateIso = progress.LastMissionDateIso,
                PreviousMissionDateIso = progress.PreviousMissionDateIso
            };
            if (progress.Sessions != null)
                foreach (var session in progress.Sessions)
                    if (session != null) result.Sessions.Add(Copy(session));
            if (progress.UnlockedAchievementIds != null) result.UnlockedAchievementIds.AddRange(progress.UnlockedAchievementIds);
            if (progress.CompletedMissionIds != null) result.CompletedMissionIds.AddRange(progress.CompletedMissionIds);
            if (progress.LastPlannedMissionIds != null) result.LastPlannedMissionIds.AddRange(progress.LastPlannedMissionIds);
            if (progress.PreviousMissionIds != null) result.PreviousMissionIds.AddRange(progress.PreviousMissionIds);
            if (progress.LevelStars != null)
                foreach (var level in progress.LevelStars)
                    if (level != null) result.LevelStars.Add(new LevelStarRecord { LevelId = level.LevelId, Stars = level.Stars });
            if (progress.Statistics != null)
            {
                var s = progress.Statistics;
                result.Statistics = new MetaStatistics
                {
                    SeedsCollected = s.SeedsCollected, AnchorGrabs = s.AnchorGrabs, GatesOpened = s.GatesOpened,
                    FlowersWatered = s.FlowersWatered, ModeSwitches = s.ModeSwitches,
                    AccidentalCoActivations = s.AccidentalCoActivations, WallBumps = s.WallBumps
                };
            }
            return result;
        }

        static SessionRecord Copy(SessionRecord s)
        {
            return new SessionRecord
            {
                DateIso = s.DateIso, LevelId = s.LevelId, Difficulty = s.Difficulty,
                DurationSeconds = s.DurationSeconds, IsolationPercent = s.IsolationPercent,
                ForceControlPercent = s.ForceControlPercent, AverageReactionSeconds = s.AverageReactionSeconds,
                AccidentalCoActivations = s.AccidentalCoActivations, IntentionalCoActivations = s.IntentionalCoActivations,
                WallBumps = s.WallBumps, Score = s.Score, Stars = s.Stars, Fatigued = s.Fatigued,
                SurveyRating = s.SurveyRating, Completed = s.Completed, SeedsCollected = s.SeedsCollected,
                AnchorGrabs = s.AnchorGrabs, GatesOpened = s.GatesOpened, FlowersWatered = s.FlowersWatered,
                SuccessfulModeSwitches = s.SuccessfulModeSwitches, CapsuleCracks = s.CapsuleCracks, SeedsGripped = s.SeedsGripped, CapsulesMissed = s.CapsulesMissed,
                DifficultyTags = s.DifficultyTags == null ? new List<string>() : new List<string>(s.DifficultyTags)
            };
        }
    }
}
