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
        SignalSourceKind _configuredSource;
        public ISignalSource Source { get; private set; }
        public ChannelEmulatorSource Emulator { get; private set; }
        public PatternStreamSource PatternStream { get; private set; }
        public SignalProcessor Processor { get; private set; }
        public SignalNavigator Navigator { get; private set; }

        public SignalConnection Connection { get; } = new SignalConnection();
        float _timeScaleBeforeLoss = 1f;
        bool _pausedForLoss;
        public SignalFrame Raw { get; private set; }
        public ProcessedSignal Current { get; private set; }
        /// <summary>Событие навигации, вычисленное в этом кадре (для меню).</summary>
        public NavEvent NavThisFrame { get; private set; }
        /// <summary>Когда и что сказать о совместном сокращении (см. CoActivationCoach).</summary>
        public CoActivationCoach Coach { get; } = new CoActivationCoach();
        public CoachCue CoachThisFrame { get; private set; }
        /// <summary>Пока true, навигационные события не формируются (например, во время полёта).</summary>
        public bool NavigationSuspended { get; set; }
        /// <summary>Intentional short mode commands must not trigger co-contraction coaching.</summary>
        public System.Func<bool> SuppressCoActivationCoach { get; set; }

        public void Configure(GameSettings settings)
        {
            ControlTerms.GaugeMirrored = settings.HealthyHand == HealthyHand.Left;
            ControlTerms.Current = ControlTerms.For(settings.Source, settings.PatternGestures, settings.CoContraction);
            bool externalSource = Source != null && Source != Emulator && Source != PatternStream && settings.Source == _configuredSource;
            _configuredSource = settings.Source;
            Emulator ??= new ChannelEmulatorSource();
            if (Processor == null) { Processor = new SignalProcessor(settings.Channels.Clone()); Processor.Reset(); }
            else Processor.Settings = settings.Channels.Clone();
            Coach.Action3Available = settings.HasAction3 && (settings.IsPattern || settings.CoContraction == CoContractionMode.Stand);
            Processor.AllowAction3 = settings.HasAction3;
            Processor.PreserveExclusiveChannels = settings.Source == SignalSourceKind.PatternStreamEmulator || settings.Source == SignalSourceKind.HostPattern;
            if (Navigator == null) Navigator = new SignalNavigator(settings.Channels.HoldToConfirmSeconds);
            else Navigator.HoldSeconds = settings.Channels.HoldToConfirmSeconds;

            if (PatternStream != null) PatternStream.Decoder.AllowAction3 = settings.HasAction3;

            // Applying calibration/settings must not disconnect a real device installed with UseSource.
            if (externalSource)
            {
                Processor.Reset(); Navigator.Reset();
                return;
            }

            // Поток 1 — эмулятор двух каналов; Поток 2 — JSON-поток СПППР (эмулятор с джиттером и потерями).
            var want = settings.Source == SignalSourceKind.PatternStreamEmulator ? (ISignalSource)(PatternStream ??= new PatternStreamSource(Emulator)) : Emulator;
            if (PatternStream != null) PatternStream.Decoder.AllowAction3 = settings.HasAction3;
            if (Source != want) UseSource(want);
        }

        /// <summary>Подменить источник сигнала (например, драйвером реального микроконтроллера).</summary>
        public void UseSource(ISignalSource source)
        {
            if (Source == source) return;
            Connection.Reset();
            RestoreTimeScale();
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

        void RestoreTimeScale()
        {
            if (!_pausedForLoss) return;
            Time.timeScale = _timeScaleBeforeLoss; _pausedForLoss = false;
        }
        void OnDestroy() => RestoreTimeScale();

        void Update()
        {
            if (Source == null || Processor == null) return;
            float dt = Time.unscaledDeltaTime;
            Raw = Source.Read(dt);
            var external = Source as IExternalSignalSource;
            bool wasPaused = Connection.Paused;
            Connection.Step(external != null && external.IsExternal, external?.PacketSequence ?? 0, dt, external?.PacketAgeSeconds ?? 0f);
            if (Connection.Paused && !_pausedForLoss) { _timeScaleBeforeLoss = Time.timeScale; Time.timeScale = 0f; _pausedForLoss = true; }
            if (!Connection.Paused) RestoreTimeScale();
            if (wasPaused != Connection.Paused) { Navigator.WaitForRelease(); Coach.Reset(); }
            Current = Processor.Step(Raw, dt);
            NavThisFrame = NavigationSuspended || Connection.Paused ? NavEvent.None : Navigator.Step(Current.State, dt);
            CoachThisFrame = Connection.Paused ? CoachCue.None : Coach.Step(SuppressCoActivationCoach?.Invoke() == true ? ControlState.Rest : Current.State, dt);
            if (NavigationSuspended) Navigator.Reset();
        }
    }
}
