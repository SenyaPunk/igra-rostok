using System;

namespace Rostok.Core
{
    /// <summary>
    /// Показатели качества управления за сессию. Считаются детерминированно, отображаются игроку
    /// и сохраняются для адаптации сложности.
    /// </summary>
    [Serializable]
    public sealed class TrainingMetrics
    {
        public float Seconds;
        public float ActiveSeconds;
        public float BothSeconds;
        public float Channel1Seconds;
        public float Channel2Seconds;
        public int Channel1Percent => Seconds > .1f ? (int)Math.Round(100f * Channel1Seconds / Seconds) : 0;
        public int Channel2Percent => Seconds > .1f ? (int)Math.Round(100f * Channel2Seconds / Seconds) : 0;
        public float InBandSeconds;
        public int CoActivations;
        public int Switches;
        public int WallBumps;
        public int ReactionSamples;
        public float ReactionTotal;
        public float CorridorSeconds;
        public float CorridorMiddleSeconds;
        public int? CorridorMiddlePercent => CorridorSeconds > .1f
            ? (int?)Math.Round(100f * CorridorMiddleSeconds / CorridorSeconds) : null;

        public void StepCorridor(float height, float center, float tolerance, float dt)
        {
            if (!(dt > 0f) || !(tolerance > 0f)) return;
            CorridorSeconds += dt;
            if (Math.Abs(height - center) <= .8f * tolerance) CorridorMiddleSeconds += dt;
        }

        ControlState _prevIsolated = ControlState.Rest;
        ControlState _prevState = ControlState.Rest;

        public void Reset()
        {
            Seconds = ActiveSeconds = BothSeconds = InBandSeconds = Channel1Seconds = Channel2Seconds = ReactionTotal = 0;
            CorridorSeconds = CorridorMiddleSeconds = 0f;
            CoActivations = Switches = WallBumps = ReactionSamples = 0;
            _prevIsolated = _prevState = ControlState.Rest;
        }

        public void Step(ProcessedSignal s, float dt, float bandMin, float bandMax)
        {
            if (!(dt > 0f)) return;
            Seconds += dt;
            if (s.Active1) Channel1Seconds += dt;
            if (s.Active2) Channel2Seconds += dt;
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

        /// <summary>Facts from the same gates as Recommend; missing measurements are never invented.</summary>
        public string RecommendationEvidence(ControlTerms terms)
        {
            if (!IsolationPercent.HasValue || !AverageReaction.HasValue)
                return "пока мало данных о раздельных командах и реакции";
            string isolated = string.Format(terms.RecommendationIsolation, IsolationPercent.Value);
            string reaction = "реакция " + AverageReaction.Value.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " с";
            if (Recommend() == DifficultyLevel.Precise)
                return isolated + ", " + string.Format(terms.RecommendationForce, ForceControlPercent.Value) + ", " + reaction + ", касаний стен: " + WallBumps;
            if (Recommend() == DifficultyLevel.Normal)
                return isolated + ", " + reaction + ", касаний стен: " + WallBumps;
            if (IsolationPercent.Value < 85) return isolated;
            if (AverageReaction.Value > 3f) return reaction;
            return "касания стен за тренировку: " + WallBumps;
        }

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
