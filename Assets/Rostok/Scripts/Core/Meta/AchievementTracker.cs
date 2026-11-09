using System;
using System.Collections.Generic;
using System.Globalization;

namespace Rostok.Core.Meta
{
    /// <summary>Накапливает события и возвращает только впервые открытые достижения.</summary>
    public sealed class AchievementTracker : IGameEventSink
    {
        readonly ProgressData _progress;
        readonly HashSet<string> _requiredLevels;

        public AchievementTracker(ProgressData progress, IEnumerable<string> requiredLevelIds = null)
        {
            _progress = progress ?? throw new ArgumentNullException(nameof(progress));
            _requiredLevels = new HashSet<string>(StringComparer.Ordinal);
            if (requiredLevelIds != null)
                foreach (var id in requiredLevelIds)
                    if (!string.IsNullOrWhiteSpace(id)) _requiredLevels.Add(id);
            EnsureLists();
            ReconcileStatistics();
        }

        /// <summary>Каждый вызов считается одним событием; фасад должен направлять событие сюда ровно один раз.</summary>
        public void Emit(GameEvent e)
        {
            if (float.IsNaN(e.Time) || float.IsInfinity(e.Time) || e.Time < 0f) return;
            var s = _progress.Statistics;
            switch (e.Type)
            {
                case GameEventType.SeedCollected: s.SeedsCollected = Increment(s.SeedsCollected); break;
                case GameEventType.AnchorGrab: s.AnchorGrabs = Increment(s.AnchorGrabs); break;
                case GameEventType.GateOpened: s.GatesOpened = Increment(s.GatesOpened); break;
                case GameEventType.FlowerWatered: s.FlowersWatered = Increment(s.FlowersWatered); break;
                case GameEventType.ModeSwitched: s.ModeSwitches = Increment(s.ModeSwitches); break;
                case GameEventType.CoActivationAccidental: s.AccidentalCoActivations = Increment(s.AccidentalCoActivations); break;
                case GameEventType.WallBump: s.WallBumps = Increment(s.WallBumps); break;
            }
        }

        public List<AchievementDefinition> Evaluate()
        {
            EnsureLists();
            ReconcileStatistics();
            var unlocked = new HashSet<string>(_progress.UnlockedAchievementIds, StringComparer.Ordinal);
            var result = new List<AchievementDefinition>();
            foreach (var achievement in AchievementCatalog.All)
            {
                if (unlocked.Contains(achievement.Id) || !Satisfied(achievement.Id)) continue;
                _progress.UnlockedAchievementIds.Add(achievement.Id);
                unlocked.Add(achievement.Id);
                result.Add(achievement);
            }
            return result;
        }

        bool Satisfied(string id)
        {
            switch (id)
            {
                case "first_seed": return _progress.Statistics.SeedsCollected >= 1;
                case "first_session": return CountCompleted() >= 1;
                case "sessions_10": return CountCompleted() >= 10;
                case "week_streak": return HasWeekStreak();
                case "isolation_95": return Any(s => s.Completed && s.DurationSeconds > 0f && s.IsolationPercent >= 95f);
                case "force_80": return Any(s => s.Completed && s.DurationSeconds > 0f && s.ForceControlPercent >= 80f);
                case "quick_reaction": return Any(s => s.Completed && s.AverageReactionSeconds > 0f && s.AverageReactionSeconds <= 0.6f);
                case "anchors_50": return _progress.Statistics.AnchorGrabs >= 50;
                case "seeds_100": return _progress.Statistics.SeedsCollected >= 100;
                case "gates_10": return _progress.Statistics.GatesOpened >= 10;
                case "flowers_20": return _progress.Statistics.FlowersWatered >= 20;
                case "precise_level": return Any(s => s.Completed && s.Difficulty == DifficultyLevel.Precise);
                case "clean_level": return Any(s => s.Completed && s.DurationSeconds > 0f && s.AccidentalCoActivations == 0);
                case "three_stars": return Any(s => s.Completed && s.Stars >= 3) || HasThreeStarLevel();
                case "all_stars": return HasAllStars();
                default: return false;
            }
        }

        int CountCompleted()
        {
            int count = 0;
            foreach (var session in _progress.Sessions)
                if (session != null && session.Completed) count++;
            return count;
        }

        bool Any(Func<SessionRecord, bool> predicate)
        {
            foreach (var session in _progress.Sessions)
                if (session != null && predicate(session)) return true;
            return false;
        }

        bool HasWeekStreak()
        {
            var days = new SortedSet<DateTime>();
            foreach (var session in _progress.Sessions)
            {
                if (session == null || !session.Completed || string.IsNullOrEmpty(session.DateIso)) continue;
                // День берётся в сохранённом часовом поясе занятия, а не после перевода в UTC.
                if (DateTimeOffset.TryParse(session.DateIso, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date)) days.Add(date.Date);
            }
            int streak = 0;
            DateTime previous = DateTime.MinValue;
            foreach (var day in days)
            {
                streak = previous != DateTime.MinValue && (day - previous).Days == 1 ? streak + 1 : 1;
                if (streak >= 7) return true;
                previous = day;
            }
            return false;
        }

        bool HasThreeStarLevel()
        {
            foreach (var level in _progress.LevelStars)
                if (level != null && !string.IsNullOrEmpty(level.LevelId) && level.Stars >= 3) return true;
            return false;
        }

        bool HasAllStars()
        {
            if (_requiredLevels.Count == 0) return false;
            var completed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var level in _progress.LevelStars)
                if (level != null && level.Stars >= 3 && level.LevelId != null) completed.Add(level.LevelId);
            foreach (var session in _progress.Sessions)
                if (session != null && session.Completed && session.Stars >= 3 && session.LevelId != null)
                    completed.Add(session.LevelId);
            return _requiredLevels.IsSubsetOf(completed);
        }

        void EnsureLists()
        {
            _progress.Sessions ??= new List<SessionRecord>();
            _progress.UnlockedAchievementIds ??= new List<string>();
            _progress.LevelStars ??= new List<LevelStarRecord>();
            _progress.Statistics ??= new MetaStatistics();
        }

        void ReconcileStatistics()
        {
            long seeds = 0, anchors = 0, gates = 0, flowers = 0, modes = 0, accidental = 0, walls = 0;
            foreach (var s in _progress.Sessions)
            {
                if (s == null) continue;
                seeds += Math.Max(0, s.SeedsCollected);
                anchors += Math.Max(0, s.AnchorGrabs);
                gates += Math.Max(0, s.GatesOpened);
                flowers += Math.Max(0, s.FlowersWatered);
                modes += Math.Max(0, s.SuccessfulModeSwitches);
                accidental += Math.Max(0, s.AccidentalCoActivations);
                walls += Math.Max(0, s.WallBumps);
            }
            // История и накопленные события описывают одни действия: берём максимум, не сумму.
            var totals = _progress.Statistics;
            totals.SeedsCollected = Reconcile(totals.SeedsCollected, seeds);
            totals.AnchorGrabs = Reconcile(totals.AnchorGrabs, anchors);
            totals.GatesOpened = Reconcile(totals.GatesOpened, gates);
            totals.FlowersWatered = Reconcile(totals.FlowersWatered, flowers);
            totals.ModeSwitches = Reconcile(totals.ModeSwitches, modes);
            totals.AccidentalCoActivations = Reconcile(totals.AccidentalCoActivations, accidental);
            totals.WallBumps = Reconcile(totals.WallBumps, walls);
        }

        static int Reconcile(int value, long history) => (int)Math.Min(int.MaxValue, Math.Max(Math.Max(0L, value), history));
        static int Increment(int value) => value >= int.MaxValue ? int.MaxValue : Math.Max(0, value) + 1;
    }
}
