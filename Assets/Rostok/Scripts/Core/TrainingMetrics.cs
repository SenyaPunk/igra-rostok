using System;

namespace Rostok.Core
{
    /// <summary>
    /// Показатели качества управления за сессию. Считаются детерминированно, отображаются игроку
    /// и сохраняются для адаптации сложности.
    /// </summary>
    public sealed class TrainingMetrics
    {
        public float Seconds;
        public float ActiveSeconds;
        public float BothSeconds;
        public float InBandSeconds;
        public int CoActivations;
        public int Switches;
        public int WallBumps;
        public int ReactionSamples;
        public float ReactionTotal;

        ControlState _prevIsolated = ControlState.Rest;
        ControlState _prevState = ControlState.Rest;

        public void Step(ProcessedSignal s, float dt, float bandMin, float bandMax)
        {
            if (!(dt > 0f)) return;
            Seconds += dt;
            if (s.State != ControlState.Rest) ActiveSeconds += dt;
            if (s.State == ControlState.Both)
            {
                BothSeconds += dt;
                if (_prevState != ControlState.Both) CoActivations++;
            }
            float amp = s.ActiveAmplitude;
            if ((s.State == ControlState.Up || s.State == ControlState.Down) && amp >= bandMin && amp <= bandMax) InBandSeconds += dt;
            if (s.State == ControlState.Up || s.State == ControlState.Down)
            {
                if (_prevIsolated != ControlState.Rest && _prevIsolated != s.State) Switches++;
                _prevIsolated = s.State;
            }
            _prevState = s.State;
        }

        public void AddReaction(float seconds)
        {
            if (seconds <= 0f || seconds > 30f) return;
            ReactionSamples++;
            ReactionTotal += seconds;
        }

        /// <summary>Доля активного времени без совместной активации, 0..100. null — данных мало.</summary>
        public int? IsolationPercent => ActiveSeconds > 0.1f ? (int?)Math.Round(100f * (1f - BothSeconds / ActiveSeconds)) : null;
        /// <summary>Доля активного времени в целевом диапазоне силы, 0..100.</summary>
        public int? ForceControlPercent => ActiveSeconds > 0.1f ? (int?)Math.Round(100f * InBandSeconds / ActiveSeconds) : null;
        public float? AverageReaction => ReactionSamples > 0 ? (float?)(ReactionTotal / ReactionSamples) : null;

        /// <summary>Рекомендация уровня сложности по итогам тренировки.</summary>
        public DifficultyLevel Recommend()
        {
            int iso = IsolationPercent ?? 0;
            int force = ForceControlPercent ?? 0;
            float react = AverageReaction ?? 9f;
            if (iso >= 95 && force >= 45 && react <= 1.5f && WallBumps <= 1) return DifficultyLevel.Precise;
            if (iso >= 85 && react <= 3f && WallBumps <= 3) return DifficultyLevel.Normal;
            return DifficultyLevel.Gentle;
        }
    }
}
