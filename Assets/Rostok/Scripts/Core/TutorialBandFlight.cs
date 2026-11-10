using System;
namespace Rostok.Core
{
    /// <summary>Force controls the actual hover height; four rings trace a gentle zigzag.</summary>
    public sealed class TutorialBandFlight
    {
        public const int RingCount = 4;
        public const float RingSpacing = 2.3f, RingSeconds = 1.7f;
        readonly ControlState _channel;
        public static float RingHeight(int ring) => ring == 1 ? 1.1f : ring == 3 ? -1.1f : 0f;
        public int RingsPassed { get; private set; }
        public int RingIndex => Math.Min(RingCount - 1, RingsPassed);
        public ControlState Channel => _channel;
        public float BandCenter => .5f + RingHeight(RingIndex)/4.4f;
        public float BandMin => BandCenter - .065f;
        public float BandMax => BandCenter + .065f;
        public float Height { get; private set; }
        public float RingProgress { get; private set; }
        public float Distance => (RingsPassed + RingProgress) * RingSpacing;
        public float Progress => (RingsPassed + RingProgress) / RingCount;
        public bool Finished => RingsPassed == RingCount;
        public TutorialBandFlight(ControlState channel) { _channel = channel; }
        public bool Step(ProcessedSignal signal, float dt)
        {
            if (Finished || !(dt > 0f) || float.IsInfinity(dt)) return false;
            float force = Channel == ControlState.Up ? signal.Intensity1 : signal.Intensity2;
            if (signal.State == Channel)
                Height += ((force-.5f)*4.4f-Height)*(1f-(float)Math.Exp(-dt/.25f));
            bool valid = signal.State == Channel && force >= BandMin && force <= BandMax;
            if (!valid) return false;
            RingProgress = Math.Min(1f, RingProgress + dt / RingSeconds);
            if (RingProgress >= 1f - .00001f) { RingsPassed++; RingProgress = 0f; }
            return true;
        }
    }
}
