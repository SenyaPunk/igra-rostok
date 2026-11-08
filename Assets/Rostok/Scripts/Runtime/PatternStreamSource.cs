using Rostok.Core;

namespace Rostok.Runtime
{
    /// <summary>
    /// Поток 2 (СПППР) как источник сигналов игры. Транспорт отдаёт JSON-пакеты по контракту ТЗ,
    /// декодер превращает вероятности жестов в два канала. Для реального устройства достаточно
    /// передать сюда другой IPatternTransport (например, BLE-драйвер МК) — одна строка в SignalHub.
    /// По умолчанию транспорт — эмулятор, «намерение» для него берётся с клавиатуры/площадок.
    /// </summary>
    public sealed class PatternStreamSource : ISignalSource
    {
        readonly IPatternTransport _transport;
        readonly PatternStreamEmulator _emulator;
        readonly ChannelEmulatorSource _intent;
        public PatternStreamDecoder Decoder { get; } = new PatternStreamDecoder();

        public string DisplayName => _emulator != null ? "Эмулятор потока СПППР" : "Поток СПППР";

        /// <summary>Эмулятор СПППР, управляемый тем же вводом, что и эмулятор каналов.</summary>
        public PatternStreamSource(ChannelEmulatorSource intent, int seed = 12345)
        {
            _intent = intent;
            _emulator = new PatternStreamEmulator(seed);
            _transport = _emulator;
        }

        /// <summary>Реальный транспорт (драйвер устройства).</summary>
        public PatternStreamSource(IPatternTransport transport)
        {
            _transport = transport;
        }

        public SignalFrame Read(float deltaTime)
        {
            if (_emulator != null && _intent != null)
            {
                var want = _intent.Read(deltaTime);
                _emulator.SetIntent(want.Channel1, want.Channel2);
                _emulator.Tick(deltaTime);
            }
            while (_transport.TryDequeue(out var json))
                if (GesturePacket.TryParse(json, out var p)) Decoder.Accept(p);
            return Decoder.Update(deltaTime);
        }

        public void ResetSignals()
        {
            _intent?.ResetSignals();
            _transport.Reset();
            Decoder.Reset();
        }
    }
}
