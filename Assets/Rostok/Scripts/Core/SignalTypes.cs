using System;

namespace Rostok.Core
{
    /// <summary>Сырые значения двух ЭМГ-каналов в момент времени. 0 = покой, 1 = максимальное сокращение.</summary>
    public readonly struct SignalFrame
    {
        public readonly float Channel1;
        public readonly float Channel2;

        public SignalFrame(float channel1, float channel2)
        {
            Channel1 = channel1;
            Channel2 = channel2;
        }

        public static readonly SignalFrame Rest = new SignalFrame(0f, 0f);
    }

    /// <summary>Дискретное состояние управления (Поток 1, пороговый режим из ТЗ).</summary>
    public enum ControlState
    {
        /// <summary>Нет сигнала — действие 4: удержание.</summary>
        Rest,
        /// <summary>Канал 1 изолированно — действие 1: вверх.</summary>
        Up,
        /// <summary>Канал 2 изолированно — действие 2: вниз.</summary>
        Down,
        /// <summary>Канал 1 + 2 — действие 3: короткая команда меняет режим у предмета, удержание открывает паузу.</summary>
        Both
    }

    /// <summary>Источник управляющих сигналов. Эмулятор и будущий драйвер реального устройства реализуют один контракт.</summary>
    public interface ISignalSource
    {
        string DisplayName { get; }
        /// <summary>Возвращает последние известные значения каналов. Вызывается один раз за кадр.</summary>
        SignalFrame Read(float deltaTime);
        /// <summary>Сброс в покой (пауза, потеря фокуса).</summary>
        void ResetSignals();
    }

    /// <summary>Результат обработки одного кадра.</summary>
    public readonly struct ProcessedSignal
    {
        public readonly float Smoothed1;
        public readonly float Smoothed2;
        public readonly bool Active1;
        public readonly bool Active2;
        public readonly ControlState State;
        /// <summary>Сила активного канала, нормированная от порога до максимума (0..1).</summary>
        public readonly float Intensity1;
        public readonly float Intensity2;

        public ProcessedSignal(float s1, float s2, bool a1, bool a2, ControlState state, float i1, float i2)
        {
            Smoothed1 = s1; Smoothed2 = s2; Active1 = a1; Active2 = a2; State = state; Intensity1 = i1; Intensity2 = i2;
        }

        public float ActiveIntensity => State == ControlState.Up ? Intensity1 : State == ControlState.Down ? Intensity2 : 0f;
        public float ActiveAmplitude => State == ControlState.Up ? Smoothed1 : State == ControlState.Down ? Smoothed2 : 0f;
    }

    public static class MathUtil
    {
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Clean(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : Clamp01(v);
        public static float ExpAlpha(float dt, float tauSeconds) => tauSeconds <= 0f ? 1f : 1f - (float)Math.Exp(-dt / tauSeconds);
    }
}
