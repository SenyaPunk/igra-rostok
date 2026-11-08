using Rostok.Core;
using UnityEngine;

namespace Rostok.Runtime
{
    /// <summary>
    /// Каждый кадр читает активный источник сигналов, обрабатывает его и раздаёт результат.
    /// Источник меняется одной строкой (контракт ISignalSource) — так подключится драйвер реального устройства.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public sealed class SignalHub : MonoBehaviour
    {
        public ISignalSource Source { get; private set; }
        public ChannelEmulatorSource Emulator { get; private set; }
        public PatternStreamSource PatternStream { get; private set; }
        public SignalProcessor Processor { get; private set; }
        public SignalNavigator Navigator { get; private set; }

        public SignalFrame Raw { get; private set; }
        public ProcessedSignal Current { get; private set; }
        /// <summary>Событие навигации, вычисленное в этом кадре (для меню).</summary>
        public NavEvent NavThisFrame { get; private set; }
        /// <summary>Пока true, навигационные события не формируются (например, во время полёта).</summary>
        public bool NavigationSuspended { get; set; }

        public void Configure(GameSettings settings)
        {
            Emulator ??= new ChannelEmulatorSource();
            if (Processor == null) { Processor = new SignalProcessor(settings.Channels.Clone()); Processor.Reset(); }
            else Processor.Settings = settings.Channels.Clone();
            if (Navigator == null) Navigator = new SignalNavigator(settings.Channels.HoldToConfirmSeconds);
            else Navigator.HoldSeconds = settings.Channels.HoldToConfirmSeconds;

            // Поток 1 — эмулятор двух каналов; Поток 2 — JSON-поток СПППР (эмулятор с джиттером и потерями).
            var want = settings.Source == SignalSourceKind.PatternStreamEmulator ? (ISignalSource)(PatternStream ??= new PatternStreamSource(Emulator)) : Emulator;
            if (Source != want) { Source = want; ResetAll(); }
        }

        /// <summary>Подменить источник сигнала (например, драйвером реального микроконтроллера).</summary>
        public void UseSource(ISignalSource source)
        {
            Source = source ?? Emulator;
            ResetAll();
        }

        public void ResetAll()
        {
            Source?.ResetSignals();
            Processor?.Reset();
            Navigator?.Reset();
            Current = Processor != null ? Processor.Last : default;
        }

        void Update()
        {
            if (Source == null || Processor == null) return;
            float dt = Time.unscaledDeltaTime;
            Raw = Source.Read(dt);
            Current = Processor.Step(Raw, dt);
            NavThisFrame = NavigationSuspended ? NavEvent.None : Navigator.Step(Current.State, dt);
            if (NavigationSuspended) Navigator.Reset();
        }
    }
}
