using System;
using System.Collections.Generic;

namespace Rostok.Core.Meta
{
    /// <summary>Итоги одного занятия или попытки уровня; проценты хранятся в диапазоне 0–100.</summary>
    [Serializable]
    public sealed class SessionRecord
    {
        public string DateIso;
        public string LevelId;
        public DifficultyLevel Difficulty;
        public float DurationSeconds;
        public float IsolationPercent;
        public float ForceControlPercent;
        // -1 означает, что задания на реакцию не было.
        public float AverageReactionSeconds = -1f;
        public int AccidentalCoActivations;
        public int IntentionalCoActivations;
        public int WallBumps;
        public int Score;
        public int Stars;
        public bool Fatigued;
        public int SurveyRating;
        public List<string> DifficultyTags = new List<string>();
        public bool Completed = true;
        public int SeedsCollected;
        public int AnchorGrabs;
        public int GatesOpened;
        public int FlowersWatered;
        public int SuccessfulModeSwitches;
        public int CapsuleCracks, SeedsGripped, CapsulesMissed;
    }

    /// <summary>Лучший результат уровня; список заменяет словарь для совместимости с JsonUtility.</summary>
    [Serializable]
    public sealed class LevelStarRecord
    {
        public string LevelId;
        public int Stars;
    }

    /// <summary>Накопительные счётчики игровых событий, включая ещё не завершённую попытку.</summary>
    [Serializable]
    public sealed class MetaStatistics
    {
        public int SeedsCollected;
        public int AnchorGrabs;
        public int GatesOpened;
        public int FlowersWatered;
        public int ModeSwitches;
        public int AccidentalCoActivations;
        public int WallBumps;
    }

    /// <summary>Локальная история, награды и план миссий; сохраняется одним объектом JsonUtility.</summary>
    [Serializable]
    public sealed class ProgressData
    {
        public int Version = 1;
        public List<SessionRecord> Sessions = new List<SessionRecord>();
        public List<string> UnlockedAchievementIds = new List<string>();
        public List<LevelStarRecord> LevelStars = new List<LevelStarRecord>();
        public int TotalScore;
        public int PlayerLevel = 1;
        public List<string> CompletedMissionIds = new List<string>();
        public MetaStatistics Statistics = new MetaStatistics();
        public List<MissionProgress> DailyMissions = new List<MissionProgress>();
        public string LastMissionDateIso;
        public List<string> LastPlannedMissionIds = new List<string>();
        public string PreviousMissionDateIso;
        public List<string> PreviousMissionIds = new List<string>();

        public void EnsureInitialized()
        {
            Sessions ??= new List<SessionRecord>();
            UnlockedAchievementIds ??= new List<string>();
            LevelStars ??= new List<LevelStarRecord>();
            CompletedMissionIds ??= new List<string>();
            Statistics ??= new MetaStatistics();
            DailyMissions ??= new List<MissionProgress>();
            LastPlannedMissionIds ??= new List<string>();
            PreviousMissionIds ??= new List<string>();
        }

        /// <summary>Добавляет завершённую попытку, обновляет лучший результат и ранг: 1000 очков на ранг.</summary>
        public void AddSession(SessionRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            EnsureInitialized();
            record.Score = Math.Max(0, Math.Min(1000, record.Score));
            record.Stars = record.Completed ? Math.Max(0, Math.Min(3, record.Stars)) : 0;
            Sessions.Add(record);
            TotalScore = (int)Math.Min(int.MaxValue, (long)Math.Max(0, TotalScore) + record.Score);
            PlayerLevel = 1 + TotalScore / 1000;
            if (!record.Completed || string.IsNullOrWhiteSpace(record.LevelId)) return;
            var best = LevelStars.Find(x => x != null && x.LevelId == record.LevelId);
            if (best == null) LevelStars.Add(new LevelStarRecord { LevelId = record.LevelId, Stars = record.Stars });
            else best.Stars = Math.Max(best.Stars, record.Stars);
        }
    }

    internal static class MetaNumbers
    {
        internal static float Unit(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, Math.Min(1f, value));
        internal static float NonNegative(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, value);
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
