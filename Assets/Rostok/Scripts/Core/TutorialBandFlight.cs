namespace Rostok.Core
{
    /// <summary>Three visible rings: dose the first channel twice, then the other. Wrong force stops forward travel.</summary>
    public sealed class TutorialBandFlight
    {
        public const int RingCount = 3;
        public const float RingSpacing = 2f;
        public const float RingSeconds = 2f;
        readonly ControlState _first;
        public int RingsPassed { get; private set; }
        public int RingIndex => System.Math.Min(RingCount - 1, RingsPassed);
        public ControlState Channel => RingIndex < 2 ? _first : _first == ControlState.Up ? ControlState.Down : ControlState.Up;
        public float BandCenter => RingIndex == 0 ? .45f : RingIndex == 1 ? .62f : .50f;
        public float BandMin => BandCenter - .16f;
        public float BandMax => BandCenter + .16f;
        public float RingProgress { get; private set; }
        public float Distance => (RingsPassed + RingProgress) * RingSpacing;
        public float Progress => (RingsPassed + RingProgress) / RingCount;
        public bool Finished => RingsPassed == RingCount;
        public TutorialBandFlight(ControlState first) { _first = first; }
        public bool Step(ProcessedSignal signal, float dt)
        {
            if (Finished || !(dt > 0f)) return false;
            float force = Channel == ControlState.Up ? signal.Intensity1 : signal.Intensity2;
            bool valid = signal.State == Channel && force >= BandMin && force <= BandMax;
            if (!valid) return false;
            RingProgress = System.Math.Min(1f, RingProgress + dt / RingSeconds);
            if (RingProgress >= 1f - .00001f) { RingsPassed++; RingProgress = 0f; }
            return true;
        }
    }
}
