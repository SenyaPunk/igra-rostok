using System;
using System.Collections.Generic;
using System.Globalization;

namespace Rostok.Core.Meta
{
    /// <summary>Итог занятия для интерфейса: качество управления, награды, миссии и совет об отдыхе.</summary>
    [Serializable]
    public sealed class SessionResult
    {
        public SessionRecord Record;
        public ScoreResult Score;
        public List<AchievementDefinition> NewAchievements = new List<AchievementDefinition>();
        public List<string> CompletedMissionIds = new List<string>();
        public FatigueLevel Fatigue;
        public string FatigueAdvice;
    }

    /// <summary>Фасад мета-систем; получает игровые события и обработанный сигнал без зависимости от Unity.</summary>
    public sealed class MetaService : IGameEventSink
    {
        readonly List<MissionLevelContext> _levels;
        readonly AchievementTracker _achievements;
        readonly List<AchievementDefinition> _newAchievements = new List<AchievementDefinition>();
        readonly List<string> _completedMissions = new List<string>();
        MissionTracker _missions;
        SessionRecord _current;
        TrainingMetrics _metrics;
        ScoreResult _calculatedScore;
        string _dateIso;
        float _levelStart;
        float _lastSignalTime;
        float _clock;
        int _actions;
        int _reactionCount;
        float _reactionTotal;
        bool _sessionActive, _anchorWasIntentionalBoth;
        FatigueLevel _worstFatigue;

        public ProgressData Progress { get; }
        public FatigueMonitor Fatigue { get; }
        public AdaptiveDifficulty Adaptive { get; }
        public IReadOnlyList<MissionProgress> ActiveMissions => _missions.ActiveMissions;
        public SessionResult LastResult { get; private set; }
        public bool IsSessionActive => _sessionActive;
        public bool HasActiveLevel => _current != null;
        public string CurrentLevelId => _current?.LevelId;
        public event Action<GameEvent> Warning;

        public MetaService(ProgressData progress = null, IEnumerable<MissionLevelContext> unlockedLevels = null,
            IEnumerable<string> requiredLevelIds = null)
        {
            Progress = progress ?? new ProgressData();
            Progress.EnsureInitialized();
            _levels = unlockedLevels == null ? new List<MissionLevelContext>() : new List<MissionLevelContext>(unlockedLevels);
            _achievements = new AchievementTracker(Progress, requiredLevelIds);
            _missions = new MissionTracker(Array.Empty<MissionDefinition>(), _levels);
            Fatigue = new FatigueMonitor(this);
            Adaptive = new AdaptiveDifficulty();
        }

        /// <summary>Начинает занятие с явной датой; дата определяет миссии и не зависит от текущих часов в тестах.</summary>
        public void StartSession(string dateIso, int missionCount = 3)
        {
            if (_current != null) throw new InvalidOperationException("Сначала завершите текущую попытку уровня.");
            if (!DateTimeOffset.TryParse(dateIso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ArgumentException("Нужна дата ISO 8601.", nameof(dateIso));
            _dateIso = date.ToString("o", CultureInfo.InvariantCulture);
            var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var yesterday = date.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            bool sameDay = Progress.LastMissionDateIso == day;
            if (!sameDay)
            {
                Progress.PreviousMissionDateIso = Progress.LastMissionDateIso;
                Progress.PreviousMissionIds = new List<string>(Progress.LastPlannedMissionIds);
            }
            var exclude = Progress.PreviousMissionDateIso == yesterday ? Progress.PreviousMissionIds : null;
            var plan = new MissionPlanner().Plan(day, _levels, exclude, missionCount);
            Progress.LastMissionDateIso = day;
            Progress.LastPlannedMissionIds = plan.ConvertAll(x => x.Id);
            _missions = new MissionTracker(plan, _levels);
            if (sameDay) _missions.RestoreProgress(Progress.DailyMissions);
            SnapshotMissions();
            _newAchievements.Clear();
            _completedMissions.Clear();
            _worstFatigue = FatigueLevel.None;
            _clock = 0f;
            _anchorWasIntentionalBoth = false;
            _sessionActive = true;
            LastResult = null;
            Fatigue.Reset();
        }

        /// <summary>Обновляет метрики и утомление; время — монотонные секунды с начала занятия, без времени паузы.</summary>
        public void Step(ProcessedSignal signal, float sessionTime, bool intentionalCoActivation = false, float? bandMin = null, float? bandMax = null)
        {
            _anchorWasIntentionalBoth = false;
            if (!_sessionActive || !MetaNumbers.Finite(sessionTime) || sessionTime < _clock) return;
            _clock = sessionTime;
            if (_current != null)
            {
                var profile = Adaptive.Apply(DifficultyProfile.For(_current.Difficulty));
                // Запланированное сокращение двух мышц у крюка не ухудшает изоляцию и контроль силы.
                var measured = intentionalCoActivation && signal.State == ControlState.Both
                    ? new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0) : signal;
                bool actualBand = bandMin.HasValue && bandMax.HasValue && MetaNumbers.Finite(bandMin.Value)
                    && MetaNumbers.Finite(bandMax.Value) && bandMin.Value < bandMax.Value;
                float min = actualBand ? bandMin.Value : profile.BandMin;
                float max = actualBand ? bandMax.Value : profile.BandMax;
                // Levels judge force after threshold normalization. Use that same quantity for their score.
                if (actualBand) measured = new ProcessedSignal(measured.Intensity1, measured.Intensity2,
                    measured.Active1, measured.Active2, measured.State, measured.Intensity1, measured.Intensity2);
                float dt = sessionTime - _lastSignalTime;
                _anchorWasIntentionalBoth = dt > 0f && intentionalCoActivation && signal.State == ControlState.Both;
                _metrics.Step(measured, dt, min, max);
                bool isolated = measured.State == ControlState.Up || measured.State == ControlState.Down;
                bool inBand = isolated && measured.ActiveAmplitude >= min && measured.ActiveAmplitude <= max;
                _missions.RecordBandTime(inBand ? dt : 0);
                DrainMissions();
                _lastSignalTime = sessionTime;
            }
            Fatigue.Step(signal, sessionTime);
            ObserveFatigue();
        }

        public void Emit(GameEvent e)
        {
            if (!MetaNumbers.Finite(e.Time) || e.Time < 0f) return;
            if (e.Type == GameEventType.SessionStarted)
            {
                StartSession(_dateIso ?? DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                return;
            }
            if (e.Time < _clock) return;
            if (!_sessionActive) return;
            if (e.Type == GameEventType.LevelStarted)
            {
                if (_current != null) return;
                if (string.IsNullOrWhiteSpace(e.LevelId)) throw new ArgumentException("Нужен идентификатор уровня.");
                _anchorWasIntentionalBoth = false;
                _current = new SessionRecord { DateIso = _dateIso, LevelId = e.LevelId, Difficulty = e.Difficulty };
                _metrics = new TrainingMetrics();
                _levelStart = _lastSignalTime = e.Time;
                _actions = 0;
                _reactionCount = 0;
                _reactionTotal = 0;
            }
            else if (e.Type == GameEventType.FatigueWarning)
            {
                ObserveFatigue();
                Warning?.Invoke(e);
                return;
            }
            else if (_current == null) return;

            // События другого уровня и повторные итоги не засчитываются.
            if (!string.IsNullOrEmpty(e.LevelId) && e.LevelId != _current.LevelId) return;
            _clock = e.Time;
            Fatigue.Emit(e);
            ObserveFatigue();
            _achievements.Emit(e);
            _missions.Emit(e);
            DrainMissions();
            SnapshotMissions();
            switch (e.Type)
            {
                case GameEventType.SeedCollected: _current.SeedsCollected++; _actions++; break;
                case GameEventType.AnchorGrab:
                    _current.AnchorGrabs++;
                    if (_anchorWasIntentionalBoth && e.Time == _lastSignalTime) _current.IntentionalCoActivations++;
                    _anchorWasIntentionalBoth = false;
                    _actions++;
                    break;
                case GameEventType.GateOpened: _current.GatesOpened++; _actions++; break;
                case GameEventType.FlowerWatered: _current.FlowersWatered++; _actions++; break;
                case GameEventType.ModeSwitched: _current.SuccessfulModeSwitches++; _actions++; break;
                case GameEventType.BandHoldCompleted:
                case GameEventType.RestHoldCompleted: _actions++; break;
                case GameEventType.CoActivationAccidental: _current.AccidentalCoActivations++; break;
                case GameEventType.WallBump: _current.WallBumps++; break;
                case GameEventType.Reaction:
                    if (MetaNumbers.Finite(e.Value) && e.Value >= 0f && e.Value <= 30f)
                    { _reactionTotal += e.Value; _reactionCount++; _actions++; }
                    break;
            }
            if (e.Type == GameEventType.LevelCompleted || e.Type == GameEventType.LevelFailed) FinishRecord(e);
            else _newAchievements.AddRange(_achievements.Evaluate());
        }

        /// <summary>Считает очки перед отправкой общего события LevelCompleted; возвращает готовый итог.</summary>
        public SessionResult CompleteLevel(ScoreMetrics metrics, float sessionTime, bool completed = true)
        {
            if (_current == null) throw new InvalidOperationException("Нет активной попытки уровня.");
            if (!MetaNumbers.Finite(sessionTime) || sessionTime < _clock) throw new ArgumentOutOfRangeException(nameof(sessionTime));
            _calculatedScore = ScoreCalculator.Calculate(metrics, _current.Difficulty, completed);
            Emit(GameEvent.Of(completed ? GameEventType.LevelCompleted : GameEventType.LevelFailed,
                sessionTime, _calculatedScore.Score, _current.LevelId, _calculatedScore.Stars, _current.Difficulty));
            return LastResult;
        }

        /// <summary>Собирает вход для формулы из доступных событий и сигнала; число предметов задаёт уровень.</summary>
        public ScoreMetrics CurrentScoreMetrics(int availableCollectibles)
        {
            if (_current == null) throw new InvalidOperationException("Нет активной попытки уровня.");
            return new ScoreMetrics
            {
                Accuracy = ((_metrics.IsolationPercent ?? 0) + (_metrics.ForceControlPercent ?? 0)) / 200f,
                ActionCount = _actions + _current.AccidentalCoActivations,
                AccidentalCoActivations = _current.AccidentalCoActivations,
                AverageReactionSeconds = _reactionCount > 0 ? _reactionTotal / _reactionCount : -1f,
                CollectedCount = _current.SeedsCollected,
                AvailableCollectibles = availableCollectibles
            };
        }

        /// <summary>Записывает опрос в последнюю сохранённую попытку, в том числе после перезапуска приложения.</summary>
        public void SubmitSurvey(FeedbackSurvey survey)
        {
            if (survey == null) throw new ArgumentNullException(nameof(survey));
            if (Progress.Sessions.Count == 0) throw new InvalidOperationException("Нет завершённого занятия для опроса.");
            survey.ApplyTo(Progress.Sessions[Progress.Sessions.Count - 1]);
        }

        /// <summary>Передаёт исход каждой попытки шлюза, которого нет в общем контракте событий.</summary>
        public void RecordGateAttempt(string levelId, bool succeeded) => _missions.RecordGateAttempt(levelId, succeeded);

        /// <summary>Завершает занятие после итога; на экранах меню монитор больше не обновляется.</summary>
        public void EndSession()
        {
            if (_current != null) throw new InvalidOperationException("Сначала завершите текущую попытку уровня.");
            _sessionActive = false;
            _anchorWasIntentionalBoth = false;
        }

        void DrainMissions()
        {
            foreach (var id in _missions.DrainCompleted())
            {
                if (!_completedMissions.Contains(id)) _completedMissions.Add(id);
                if (!Progress.CompletedMissionIds.Contains(id)) Progress.CompletedMissionIds.Add(id);
            }
        }

        public void SnapshotMissions()
        {
            Progress.DailyMissions.Clear();
            foreach (var item in _missions.ActiveMissions)
                Progress.DailyMissions.Add(new MissionProgress { Mission = item.Mission.Copy(), Value = item.Value, Completed = item.Completed });
        }

        void ObserveFatigue()
        {
            if (Fatigue.Current > _worstFatigue) _worstFatigue = Fatigue.Current;
            if (_current != null && Fatigue.Current != FatigueLevel.None) _current.Fatigued = true;
        }

        void FinishRecord(GameEvent e)
        {
            _current.Completed = e.Type == GameEventType.LevelCompleted;
            _current.DurationSeconds = MetaNumbers.NonNegative(e.Time - _levelStart);
            _current.IsolationPercent = _metrics.IsolationPercent ?? 0;
            _current.ForceControlPercent = _metrics.ForceControlPercent ?? 0;
            _current.AverageReactionSeconds = _reactionCount > 0 ? _reactionTotal / _reactionCount : -1f;
            // Прямой LevelCompleted уже содержит очки и звёзды по общему контракту.
            var score = _calculatedScore ?? new ScoreResult
            {
                Score = (int)Math.Min(1000f, MetaNumbers.NonNegative(e.Value)),
                Stars = _current.Completed ? Math.Max(0, Math.Min(3, e.Stars)) : 0,
                Performance = MetaNumbers.Unit(e.Value / 1000f)
            };
            _current.Score = score.Score;
            _current.Stars = score.Stars;
            Progress.AddSession(_current);
            _newAchievements.AddRange(_achievements.Evaluate());
            Adaptive.Adjust(score.Performance, _worstFatigue);
            LastResult = new SessionResult
            {
                Record = _current, Score = score,
                NewAchievements = new List<AchievementDefinition>(_newAchievements),
                CompletedMissionIds = new List<string>(_completedMissions),
                Fatigue = _worstFatigue,
                FatigueAdvice = _worstFatigue == FatigueLevel.Rest ? "Сделай перерыв 2–3 минуты."
                    : _worstFatigue == FatigueLevel.Mild ? "Можно отдохнуть." : ""
            };
            _current = null;
            _anchorWasIntentionalBoth = false;
            _calculatedScore = null;
            _newAchievements.Clear();
            _completedMissions.Clear();
        }
    }
}
