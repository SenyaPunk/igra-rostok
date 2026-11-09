using System;
using System.Collections.Generic;

namespace Rostok.Core.Meta
{
    /// <summary>Степень утомления по сигналу, ошибкам и длительности занятия.</summary>
    public enum FatigueLevel
    {
        None,
        Mild,
        Rest
    }

    /// <summary>
    /// Следит за пиками активаций и долей ошибочных событий на окне 60 секунд.
    /// Это игровая подсказка для отдыха, а не медицинская оценка.
    /// </summary>
    public sealed class FatigueMonitor : IGameEventSink
    {
        const float WindowSeconds = 60f;
        const float WarningIntervalSeconds = 180f;
        const int MinimumPeaks = 3;
        const int MinimumOutcomes = 5;

        sealed class Peak
        {
            public float Time;
            public float Amplitude;
        }

        sealed class Outcome
        {
            public float Time;
            public bool Error;
        }

        readonly IGameEventSink _warningSink;
        readonly List<float> _baselinePeaks = new List<float>();
        readonly List<Peak> _peaks = new List<Peak>();
        readonly List<Outcome> _outcomes = new List<Outcome>();
        readonly List<float> _medianBuffer = new List<float>();
        bool _peaksDirty = true;
        float _recentMedian;
        int _recentErrors;
        int _baselineOutcomes;
        int _baselineErrors;
        bool _baselineClosed;
        bool _active;
        float _peak;
        float _peakTime;
        float _clock;
        float _lastSignalTime = -1f;
        float _lastWarning = float.NegativeInfinity;

        public FatigueMonitor(IGameEventSink warningSink = null)
        {
            _warningSink = warningSink;
        }

        public FatigueLevel Current { get; private set; }
        public float BaselinePeak { get; private set; }
        public string Advice => Current == FatigueLevel.Rest ? "Сделай перерыв 2–3 минуты"
            : Current == FatigueLevel.Mild ? "Можно отдохнуть" : string.Empty;

        /// <summary>Предупреждение с Value = числовое значение FatigueLevel; не чаще раза в три минуты.</summary>
        public event Action<GameEvent> Warning;

        /// <summary>Очищает окна наблюдения перед новым занятием.</summary>
        public void Reset()
        {
            _baselinePeaks.Clear();
            _peaks.Clear();
            _outcomes.Clear();
            _medianBuffer.Clear();
            _peaksDirty = true;
            _recentMedian = 0f;
            _recentErrors = 0;
            _baselineOutcomes = _baselineErrors = 0;
            _baselineClosed = _active = false;
            _peak = _peakTime = _clock = 0f;
            _lastSignalTime = -1f;
            _lastWarning = float.NegativeInfinity;
            BaselinePeak = 0f;
            Current = FatigueLevel.None;
        }

        /// <summary>Принимает обработанный сигнал и секунды от начала занятия; старые и некорректные данные пропускает.</summary>
        public FatigueLevel Step(ProcessedSignal signal, float sessionTime)
        {
            if (!ValidTime(sessionTime) || sessionTime < _lastSignalTime
                || !Finite(signal.Smoothed1) || !Finite(signal.Smoothed2)) return Current;
            Advance(sessionTime);
            _lastSignalTime = sessionTime;
            bool active = signal.State != ControlState.Rest;
            float amplitude = MathUtil.Clean(Math.Max(signal.Smoothed1, signal.Smoothed2));
            if (active)
            {
                if (!_active || amplitude > _peak)
                {
                    _peak = amplitude;
                    _peakTime = sessionTime;
                    _peaksDirty = true;
                }
                _active = true;
            }
            else if (_active)
            {
                AddPeak(_peak, sessionTime);
                _active = false;
            }
            return Evaluate(sessionTime);
        }

        /// <summary>Принимает события действий; намеренный захват крюка считается успехом, а не ошибкой.</summary>
        public void Emit(GameEvent e)
        {
            if (e.Type == GameEventType.SessionStarted) { Reset(); return; }
            // Собственное предупреждение может вернуться через общий фасад. Его повторно не обрабатываем.
            if (e.Type == GameEventType.FatigueWarning || !ValidTime(e.Time)) return;
            Advance(e.Time);
            bool error = false;
            bool outcome = true;
            switch (e.Type)
            {
                case GameEventType.WallBump:
                case GameEventType.CoActivationAccidental:
                case GameEventType.AnchorSlip:
                case GameEventType.FlowerMissed:
                    error = true;
                    break;
                case GameEventType.SeedCollected:
                case GameEventType.AnchorGrab:
                case GameEventType.GateOpened:
                case GameEventType.FlowerWatered:
                case GameEventType.BandHoldCompleted:
                case GameEventType.RestHoldCompleted:
                case GameEventType.ModeSwitched:
                case GameEventType.Reaction:
                    break;
                default:
                    outcome = false;
                    break;
            }
            if (outcome)
            {
                _outcomes.Add(new Outcome { Time = e.Time, Error = error });
                if (error) _recentErrors++;
                if (!_baselineClosed)
                {
                    _baselineOutcomes++;
                    if (error) _baselineErrors++;
                }
            }
            Evaluate(e.Time);
        }

        /// <summary>
        /// Падение медианы пиков на 25% или удвоение доли ошибок даёт Mild.
        /// Падение на 40%, оба признака вместе или время строго больше 15 минут даёт Rest.
        /// Для сравнения нужны три пика либо пять исходов в каждом окне; при нулевой базе нужны новые ошибки.
        /// </summary>
        public FatigueLevel Evaluate(float sessionTime)
        {
            if (!ValidTime(sessionTime)) return Current;
            Advance(sessionTime);
            int recentCount = _peaks.Count + (_active ? 1 : 0);
            float ratio = 1f;
            bool peakDrop = _baselineClosed && _baselinePeaks.Count >= MinimumPeaks
                && recentCount >= MinimumPeaks && BaselinePeak > 0f;
            if (peakDrop)
            {
                ratio = RecentMedian() / BaselinePeak;
                peakDrop = ratio <= 0.75f;
            }
            bool errorRise = _baselineClosed && _baselineOutcomes >= MinimumOutcomes
                && _outcomes.Count >= MinimumOutcomes && _recentErrors > 0
                && (double)_recentErrors / _outcomes.Count >= 2d * _baselineErrors / _baselineOutcomes;
            Current = sessionTime > 900f || (peakDrop && (ratio <= 0.60f || errorRise))
                ? FatigueLevel.Rest : peakDrop || errorRise ? FatigueLevel.Mild : FatigueLevel.None;
            if (Current != FatigueLevel.None && sessionTime - _lastWarning >= WarningIntervalSeconds)
            {
                _lastWarning = sessionTime;
                var warning = GameEvent.Of(GameEventType.FatigueWarning, sessionTime, (float)Current);
                _warningSink?.Emit(warning);
                Warning?.Invoke(warning);
            }
            return Current;
        }

        bool ValidTime(float time) => Finite(time) && time >= 0f && time >= _clock;
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        void Advance(float time)
        {
            if (!_baselineClosed && time >= WindowSeconds)
            {
                // Активацию, пересекающую границу окна, разделяем, чтобы база больше не менялась.
                if (_active)
                {
                    AddPeak(_peak, _peakTime);
                    _active = false;
                }
                _baselineClosed = true;
                BaselinePeak = MedianInPlace(_baselinePeaks);
            }
            _clock = time;
            // События приходят по времени, поэтому удаляем только истёкший префикс без делегатов на каждом кадре.
            float cutoff = time - WindowSeconds;
            int expiredPeaks = 0;
            while (expiredPeaks < _peaks.Count && _peaks[expiredPeaks].Time <= cutoff) expiredPeaks++;
            if (expiredPeaks > 0)
            {
                _peaks.RemoveRange(0, expiredPeaks);
                _peaksDirty = true;
            }
            int expiredOutcomes = 0;
            while (expiredOutcomes < _outcomes.Count && _outcomes[expiredOutcomes].Time <= cutoff)
            {
                if (_outcomes[expiredOutcomes].Error) _recentErrors--;
                expiredOutcomes++;
            }
            if (expiredOutcomes > 0) _outcomes.RemoveRange(0, expiredOutcomes);
        }

        void AddPeak(float amplitude, float time)
        {
            if (amplitude <= 0f) return;
            _peaks.Add(new Peak { Time = time, Amplitude = amplitude });
            _peaksDirty = true;
            if (!_baselineClosed) _baselinePeaks.Add(amplitude);
        }

        float RecentMedian()
        {
            if (!_peaksDirty) return _recentMedian;
            _medianBuffer.Clear();
            foreach (var peak in _peaks) _medianBuffer.Add(peak.Amplitude);
            if (_active) _medianBuffer.Add(_peak);
            _recentMedian = MedianInPlace(_medianBuffer);
            _peaksDirty = false;
            return _recentMedian;
        }

        static float MedianInPlace(List<float> values)
        {
            if (values.Count == 0) return 0f;
            values.Sort();
            int middle = values.Count / 2;
            return values.Count % 2 == 0 ? (values[middle - 1] + values[middle]) * 0.5f : values[middle];
        }
    }
}
