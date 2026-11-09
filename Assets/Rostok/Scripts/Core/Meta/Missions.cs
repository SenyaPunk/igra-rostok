using System;
using System.Collections.Generic;
using System.Globalization;

namespace Rostok.Core.Meta
{
    /// <summary>Условия локальных целей на одно занятие.</summary>
    public enum MissionKind
    {
        CleanLevel, BandHold, FastReactions, AnchorStreak, NoWalls, AllSeeds,
        AllGatesFirstAttempt, AccurateFlowers, ThreeStars, PreciseLevel,
        RestBeforeGates, CleanModeSwitches, CollectSeeds, OpenGates
    }

    /// <summary>Описание миссии; пустой LevelId разрешает любой открытый уровень.</summary>
    [Serializable]
    public sealed class MissionDefinition
    {
        public string Id;
        public MissionKind Kind;
        public string Text;
        public float Target;
        public float Threshold;
        public string LevelId;

        public MissionDefinition Copy()
        {
            return new MissionDefinition { Id = Id, Kind = Kind, Text = Text, Target = Target, Threshold = Threshold, LevelId = LevelId };
        }
    }

    /// <summary>Доступные механики и точное число объектов уровня для проверки целей.</summary>
    [Serializable]
    public sealed class MissionLevelContext
    {
        public string LevelId;
        public int TotalSeeds;
        public int TotalGates;
        public bool HasAnchors;
        public bool HasGates;
        public bool HasFlowers;
        public bool HasModeSwitches;
        /// <summary>На уровне доступен режим «Точный»; обучение может явно запретить его.</summary>
        public bool AllowsPrecise = true;
        /// <summary>Контроллер вызывает RecordGateAttempt для каждой попытки открыть шлюз.</summary>
        public bool TrackGateAttempts;
    }

    /// <summary>Сохранённый прогресс одной миссии; завершение не отменяется последующими ошибками.</summary>
    [Serializable]
    public sealed class MissionProgress
    {
        public MissionDefinition Mission;
        public float Value;
        public bool Completed;
    }

    /// <summary>Пул из четырнадцати коротких локальных целей.</summary>
    public static class MissionCatalog
    {
        /// <summary>Каждый вызов возвращает отдельные DTO, которые можно безопасно изменять.</summary>
        public static IReadOnlyList<MissionDefinition> All => new List<MissionDefinition>
        {
            Make("clean-level", MissionKind.CleanLevel, ControlTerms.Current.CleanMissionText, 1),
            Make("band-hold", MissionKind.BandHold, ControlTerms.Current.BandMissionText, 10),
            Make("fast-reactions", MissionKind.FastReactions, "Среагируй быстрее 0,6 с три раза подряд", 3, 0.6f),
            Make("anchor-streak", MissionKind.AnchorStreak, "Зацепись за крюк 3 раза подряд без срыва", 3),
            Make("no-walls", MissionKind.NoWalls, "Пройди уровень без касаний стен", 1),
            Make("all-seeds", MissionKind.AllSeeds, "Собери все семена на уровне", 1),
            Make("first-try-gates", MissionKind.AllGatesFirstAttempt, "Открой все шлюзы с первой попытки", 1),
            Make("accurate-flowers", MissionKind.AccurateFlowers, "Полей 3 цветка с точностью от 80%", 3, 0.8f),
            Make("three-stars", MissionKind.ThreeStars, "Получи 3 звезды на любом уровне", 1),
            Make("precise-level", MissionKind.PreciseLevel, "Пройди уровень в режиме «Точный»", 1),
            Make("rest-before-gates", MissionKind.RestBeforeGates, ControlTerms.Current.RestBeforeGateMissionText, 1, 3),
            Make("clean-mode-switches", MissionKind.CleanModeSwitches, "Смени режим 4 раза без ошибок", 4),
            Make("collect-seeds", MissionKind.CollectSeeds, "Собери 5 семян за занятие", 5),
            Make("open-gates", MissionKind.OpenGates, "Открой 3 шлюза за занятие", 3)
        };

        static MissionDefinition Make(string id, MissionKind kind, string text, float target, float threshold = 0)
        {
            return new MissionDefinition { Id = id, Kind = kind, Text = text, Target = target, Threshold = threshold };
        }
    }

    /// <summary>Детерминированный планировщик с учётом доступных механик и вчерашнего плана.</summary>
    public sealed class MissionPlanner
    {
        /// <summary>Дата задаёт стабильный сид; из вчерашних ID не возвращается ни одного.</summary>
        public List<MissionDefinition> Plan(string dateIso, IEnumerable<MissionLevelContext> unlockedLevels,
            IEnumerable<string> yesterdayMissionIds = null, int count = 3)
        {
            if (string.IsNullOrEmpty(dateIso) || dateIso.Length < 10 ||
                !DateTime.TryParseExact(dateIso.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
                (dateIso.Length > 10 && dateIso[10] != 'T') ||
                !DateTimeOffset.TryParse(dateIso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ArgumentException("Нужна дата в формате ISO.", nameof(dateIso));
            var levels = new List<MissionLevelContext>();
            if (unlockedLevels != null)
                foreach (var level in unlockedLevels)
                    if (level != null && !string.IsNullOrEmpty(level.LevelId)) levels.Add(level);
            levels.Sort((a, b) => StringComparer.Ordinal.Compare(a.LevelId, b.LevelId));
            var yesterday = new HashSet<string>(yesterdayMissionIds ?? Array.Empty<string>(), StringComparer.Ordinal);
            var candidates = new List<MissionDefinition>();
            foreach (var mission in MissionCatalog.All)
            {
                if (yesterday.Contains(mission.Id)) continue;
                foreach (var level in levels)
                {
                    if (!Supports(mission.Kind, level)) continue;
                    var copy = mission.Copy();
                    // Цели на конкретные объекты привязаны к уровню с известным числом объектов.
                    if (mission.Kind == MissionKind.AllSeeds || mission.Kind == MissionKind.AllGatesFirstAttempt || mission.Kind == MissionKind.RestBeforeGates)
                        copy.LevelId = level.LevelId;
                    candidates.Add(copy);
                    break;
                }
            }
            uint state = 2166136261;
            foreach (char ch in date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) state = unchecked((state ^ ch) * 16777619);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                int j = (int)(state % (uint)(i + 1));
                var swap = candidates[i]; candidates[i] = candidates[j]; candidates[j] = swap;
            }
            int take = Math.Min(candidates.Count, Math.Max(1, Math.Min(3, count)));
            return candidates.GetRange(0, take);
        }

        internal static bool Supports(MissionKind kind, MissionLevelContext level)
        {
            switch (kind)
            {
                case MissionKind.PreciseLevel: return level.AllowsPrecise;
                case MissionKind.AnchorStreak: return level.HasAnchors;
                case MissionKind.AllSeeds: return level.TotalSeeds > 0;
                case MissionKind.CollectSeeds: return level.TotalSeeds > 0;
                case MissionKind.AllGatesFirstAttempt: return level.HasGates && level.TotalGates > 0 && level.TrackGateAttempts;
                case MissionKind.RestBeforeGates: return level.HasGates && level.TotalGates > 0;
                case MissionKind.OpenGates: return level.HasGates;
                case MissionKind.AccurateFlowers: return level.HasFlowers;
                case MissionKind.CleanModeSwitches: return level.HasModeSwitches;
                default: return true;
            }
        }
    }

    /// <summary>Получатель событий и прогресса активных миссий; создаётся на каждое занятие.</summary>
    public sealed class MissionTracker : IGameEventSink
    {
        readonly List<MissionProgress> _missions = new List<MissionProgress>();
        readonly Dictionary<string, MissionLevelContext> _contexts = new Dictionary<string, MissionLevelContext>(StringComparer.Ordinal);
        readonly List<string> _completed = new List<string>();
        readonly HashSet<int> _seeds = new HashSet<int>();
        string _levelId;
        bool _running, _gateFailure, _restReady, _bandMeasuredFromSignals;
        int _accidental, _walls, _gates, _gateAttempts, _restedGates, _anchors, _fastReactions, _switches;
        float _lastRestTime;
        int _lastMode = -1;

        public IReadOnlyList<MissionProgress> ActiveMissions => _missions;

        public MissionTracker(IEnumerable<MissionDefinition> missions, IEnumerable<MissionLevelContext> contexts = null)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (missions != null)
                foreach (var mission in missions)
                    if (mission != null && !string.IsNullOrEmpty(mission.Id) && ids.Add(mission.Id))
                        _missions.Add(new MissionProgress { Mission = mission.Copy() });
            if (contexts != null)
                foreach (var context in contexts)
                    if (context != null && !string.IsNullOrEmpty(context.LevelId)) _contexts[context.LevelId] = context;
        }

        /// <summary>Контракт событий не сообщает попытки шлюза: контроллер вызывает метод ровно раз на попытку.</summary>
        public void RecordGateAttempt(string levelId, bool succeeded)
        {
            if (!_running || !StringComparer.Ordinal.Equals(levelId, _levelId)) return;
            _gateAttempts++;
            if (!succeeded) { _gateFailure = true; _restReady = false; }
        }

        public void Emit(GameEvent e)
        {
            if (e.Type == GameEventType.SessionStarted) { _running = false; return; }
            if (e.Type == GameEventType.LevelStarted)
            {
                _levelId = e.LevelId; _running = !string.IsNullOrEmpty(_levelId);
                _seeds.Clear(); _accidental = _walls = _gates = _gateAttempts = _restedGates = _anchors = _fastReactions = _switches = 0;
                _gateFailure = _restReady = false; _lastMode = -1;
                foreach (var progress in _missions)
                    if (!progress.Completed && IsPerLevel(progress.Mission.Kind)) progress.Value = 0;
                return;
            }
            if (!_running || (!string.IsNullOrEmpty(e.LevelId) && !StringComparer.Ordinal.Equals(e.LevelId, _levelId))) return;
            bool finite = !float.IsNaN(e.Value) && !float.IsInfinity(e.Value);
            bool newSeed = false, validSwitch = false, restedGate = false;
            switch (e.Type)
            {
                case GameEventType.CoActivationAccidental: _accidental++; _switches = 0; _restReady = false; break;
                case GameEventType.WallBump: _walls++; _switches = 0; _restReady = false; break;
                case GameEventType.AnchorGrab: _anchors++; _restReady = false; break;
                case GameEventType.AnchorSlip: _anchors = 0; _switches = 0; _restReady = false; break;
                case GameEventType.Reaction: _fastReactions = finite && e.Value >= 0 && e.Value < 0.6f ? _fastReactions + 1 : 0; _restReady = false; break;
                case GameEventType.SeedCollected:
                    newSeed = finite && e.Value >= 0 && e.Value < int.MaxValue && e.Value == (int)e.Value && _seeds.Add((int)e.Value);
                    _restReady = false; break;
                case GameEventType.RestHoldCompleted:
                    _restReady = finite && e.Value >= 3 && !float.IsNaN(e.Time) && !float.IsInfinity(e.Time);
                    _lastRestTime = e.Time; break;
                case GameEventType.GateOpened:
                    _gates++;
                    restedGate = _restReady && e.Time >= _lastRestTime && e.Time - _lastRestTime <= 10f;
                    if (restedGate) _restedGates++;
                    _restReady = false; break;
                case GameEventType.ModeSwitched:
                    if (finite && (e.Value == 0 || e.Value == 1))
                    {
                        int mode = (int)e.Value;
                        validSwitch = _lastMode != mode;
                        if (validSwitch) _switches++;
                        _lastMode = mode;
                    }
                    _restReady = false; break;
                case GameEventType.FlowerMissed: _switches = 0; _restReady = false; break;
                case GameEventType.FlowerWatered: _restReady = false; break;
                case GameEventType.BandHoldCompleted: break;
                case GameEventType.AnchorRelease:
                case GameEventType.PauseOpened: _restReady = false; break;
            }
            _contexts.TryGetValue(_levelId, out var context);
            foreach (var progress in _missions)
            {
                var mission = progress.Mission;
                if (progress.Completed || (!string.IsNullOrEmpty(mission.LevelId) && !StringComparer.Ordinal.Equals(mission.LevelId, _levelId))) continue;
                if (context != null && !MissionPlanner.Supports(mission.Kind, context)) continue;
                switch (mission.Kind)
                {
                    case MissionKind.CleanLevel:
                        if (e.Type == GameEventType.LevelCompleted && _accidental == 0) progress.Value = 1;
                        break;
                    case MissionKind.NoWalls:
                        if (e.Type == GameEventType.LevelCompleted && _walls == 0) progress.Value = 1;
                        break;
                    case MissionKind.BandHold:
                        if (!_bandMeasuredFromSignals && e.Type == GameEventType.BandHoldCompleted && finite && e.Value > 0) progress.Value += e.Value;
                        break;
                    case MissionKind.FastReactions: progress.Value = _fastReactions; break;
                    case MissionKind.AnchorStreak: progress.Value = _anchors; break;
                    case MissionKind.CollectSeeds: if (newSeed) progress.Value++; break;
                    case MissionKind.OpenGates: if (e.Type == GameEventType.GateOpened) progress.Value++; break;
                    case MissionKind.AllSeeds:
                        if (e.Type == GameEventType.LevelCompleted && context != null && context.TotalSeeds > 0 && _seeds.Count >= context.TotalSeeds) progress.Value = 1;
                        break;
                    case MissionKind.AllGatesFirstAttempt:
                        if (e.Type == GameEventType.LevelCompleted && context != null && context.TrackGateAttempts && context.TotalGates > 0 && !_gateFailure && _gates == context.TotalGates && _gateAttempts == context.TotalGates) progress.Value = 1;
                        break;
                    case MissionKind.RestBeforeGates:
                        if (e.Type == GameEventType.LevelCompleted && context != null && context.TotalGates > 0 && _gates == context.TotalGates && _restedGates == _gates) progress.Value = 1;
                        break;
                    case MissionKind.AccurateFlowers:
                        if (e.Type == GameEventType.FlowerWatered && finite && e.Value >= mission.Threshold && e.Value <= 1) progress.Value++;
                        break;
                    case MissionKind.ThreeStars:
                        if (e.Type == GameEventType.LevelCompleted && e.Stars == 3) progress.Value = 1;
                        break;
                    case MissionKind.PreciseLevel:
                        if (e.Type == GameEventType.LevelCompleted && e.Difficulty == DifficultyLevel.Precise) progress.Value = 1;
                        break;
                    case MissionKind.CleanModeSwitches: progress.Value = _switches; break;
                }
                if (progress.Value >= Math.Max(1, mission.Target))
                {
                    progress.Completed = true;
                    _completed.Add(mission.Id);
                }
            }
            if (e.Type == GameEventType.LevelCompleted || e.Type == GameEventType.LevelFailed) _running = false;
        }

        /// <summary>Runtime measures the band continuously; discrete hold events then describe the same time.</summary>
        public void RecordBandTime(float seconds)
        {
            _bandMeasuredFromSignals = true;
            if (!_running || !(seconds > 0) || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            foreach (var progress in _missions)
            {
                if (progress.Completed || progress.Mission.Kind != MissionKind.BandHold) continue;
                progress.Value += seconds;
                if (progress.Value + .0001f >= progress.Mission.Target)
                { progress.Completed = true; _completed.Add(progress.Mission.Id); }
            }
        }

        public void RestoreProgress(IEnumerable<MissionProgress> saved)
        {
            if (saved == null) return;
            foreach (var item in saved)
            {
                if (item?.Mission == null) continue;
                var current = _missions.Find(x => x.Mission.Id == item.Mission.Id);
                if (current == null) continue;
                current.Completed = item.Completed;
                current.Value = MetaNumbers.NonNegative(item.Value);
            }
        }

        /// <summary>Возвращает ID новых завершений один раз, сохраняя флаги Completed.</summary>
        public List<string> DrainCompleted()
        {
            var result = new List<string>(_completed);
            _completed.Clear();
            return result;
        }

        static bool IsPerLevel(MissionKind kind)
        {
            return kind != MissionKind.BandHold && kind != MissionKind.AccurateFlowers && kind != MissionKind.CollectSeeds && kind != MissionKind.OpenGates;
        }
    }
}
