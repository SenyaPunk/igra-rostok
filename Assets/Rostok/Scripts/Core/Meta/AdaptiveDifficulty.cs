using System;

namespace Rostok.Core.Meta
{
    /// <summary>Меняет сложность внутри выбранного режима плавным коэффициентом и шагами по итогам уровня.</summary>
    public sealed class AdaptiveDifficulty
    {
        readonly float _step;

        public AdaptiveDifficulty(float coefficient = 0.5f, float step = 0.1f)
        {
            Coefficient = Finite(coefficient) ? MathUtil.Clamp01(coefficient) : 0.5f;
            _step = Finite(step) && step > 0f ? Math.Min(1f, step) : 0.1f;
        }

        public float Coefficient { get; private set; }

        /// <summary>Успешность 0..1: строго выше 85% даёт шаг вверх, строго ниже 65% шаг вниз; утомление даёт один шаг вниз.</summary>
        public void Adjust(float successRate, FatigueLevel fatigue = FatigueLevel.None)
        {
            if (fatigue != FatigueLevel.None) Coefficient = Math.Max(0f, Coefficient - _step);
            else if (!Finite(successRate)) return;
            else if (successRate > 0.85f) Coefficient = Math.Min(1f, Coefficient + _step);
            else if (successRate < 0.65f) Coefficient = Math.Max(0f, Coefficient - _step);
        }

        /// <summary>
        /// Создаёт профиль: при коэффициенте 0.5 параметры исходные, на краях коридор и полоса силы меняются на 15%, скорость на 10%.
        /// Название режима, вертикальная скорость и время покоя сохраняются.
        /// </summary>
        public DifficultyProfile Apply(DifficultyProfile profile)
        {
            float offset = (Coefficient - 0.5f) * 2f;
            float center = (profile.BandMin + profile.BandMax) * 0.5f;
            float halfWidth = (profile.BandMax - profile.BandMin) * 0.5f * (1f - 0.15f * offset);
            return new DifficultyProfile(profile.Title, profile.Description,
                profile.CorridorHalfHeight * (1f - 0.15f * offset),
                profile.ForwardSpeed * (1f + 0.10f * offset), profile.VerticalSpeed,
                MathUtil.Clamp01(center - halfWidth), MathUtil.Clamp01(center + halfWidth), profile.DeliverRestSeconds);
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
