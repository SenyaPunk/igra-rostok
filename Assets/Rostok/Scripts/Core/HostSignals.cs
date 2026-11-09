using System;

namespace Rostok.Core
{
    // Sequence is transport-owned and changes only when a packet arrives.
    public interface IExternalSignalSource : ISignalSource
    {
        bool IsExternal { get; }
        float PacketAgeSeconds { get; }
        long PacketSequence { get; }
        double PacketTimeMs { get; }
    }

    public sealed class HostEmgSource : IExternalSignalSource
    {
        SignalFrame _last;
        public string DisplayName => "ЭМГ из приложения";
        public bool IsExternal => true;
        public float PacketAgeSeconds { get; private set; }
        public long PacketSequence { get; private set; }
        public double PacketTimeMs { get; private set; }
        public void Push(int a1, int a2, long sequence, double timeMs, float ageSeconds = 0f)
        {
            if (sequence <= PacketSequence) return;
            _last = new SignalFrame(Math.Max(0, Math.Min(255, a1)) / 255f, Math.Max(0, Math.Min(255, a2)) / 255f);
            PacketSequence = sequence; PacketTimeMs = timeMs; PacketAgeSeconds = ageSeconds;
        }
        public SignalFrame Read(float deltaTime) { PacketAgeSeconds += Math.Max(0, deltaTime); return _last; }
        // Focus/menu resets must not erase the latest host packet.
        public void ResetSignals() { }
    }

    public sealed class HostPatternSource : IExternalSignalSource
    {
        readonly PatternStreamDecoder _decoder = new PatternStreamDecoder { HoldLastWhenStale = true };
        public bool AllowAction3 { get => _decoder.AllowAction3; set => _decoder.AllowAction3 = value; }
        public string DisplayName => "СПППР из приложения";
        public bool IsExternal => true;
        public float PacketAgeSeconds { get; private set; }
        public long PacketSequence { get; private set; }
        public double PacketTimeMs { get; private set; }
        public void Push(int gesture, float confidence, long sequence, double timeMs, float ageSeconds = 0f)
        {
            if (sequence <= PacketSequence || gesture < 0 || gesture > 6 || float.IsNaN(confidence) || float.IsInfinity(confidence)) return;
            var packet = new GesturePacket { TimestampMs = sequence };
            confidence = Math.Max(0f, Math.Min(1f, confidence));
            packet[(Gesture)gesture] = confidence;
            if (gesture != 0) packet.Neutral = 1f - confidence;
            if (_decoder.Accept(packet)) { PacketSequence = sequence; PacketTimeMs = timeMs; PacketAgeSeconds = ageSeconds; }
        }
        public SignalFrame Read(float deltaTime) { PacketAgeSeconds += Math.Max(0, deltaTime); return _decoder.Update(deltaTime); }
        public void ResetSignals() { }
    }
}
