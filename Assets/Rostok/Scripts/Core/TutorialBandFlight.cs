using System;
namespace Rostok.Core
{
    /// <summary>Alternating force-driven velocities form four straight diagonal flights.</summary>
    public sealed class TutorialBandFlight
    {
        public const int RingCount = 4;
        public const float RingSpacing = 2.3f, RingSeconds = 1.7f;
        public const float StartHeight = -1.1f, TargetTolerance = FlightModel.RobotRadius;
        readonly ControlState _riseChannel;
        float _retryElapsed, _retryDuration, _missHeight;
        public static float RingHeight(int ring) => ring % 2 == 0 ? 1.1f : -1.1f;
        public int RingsPassed { get; private set; }
        public int RingIndex => Math.Min(RingCount - 1, RingsPassed);
        public bool Rising => RingIndex % 2 == 0;
        public ControlState Channel => Rising ? _riseChannel : Opposite(_riseChannel);
        public float BandCenter => .55f;
        public float BandMin => BandCenter - ForceBand.MinimumWidth*.5f;
        public float BandMax => BandCenter + ForceBand.MinimumWidth*.5f;
        public float Height { get; private set; } = StartHeight;
        public float VerticalVelocity { get; private set; }
        public float RingProgress { get; private set; }
        public int Misses { get; private set; }
        public bool Retrying { get; private set; }
        public float Distance => (RingsPassed + RingProgress) * RingSpacing;
        public float Progress => (RingsPassed + RingProgress) / RingCount;
        public bool Finished => RingsPassed == RingCount;
        public TutorialBandFlight(ControlState riseChannel) { _riseChannel = riseChannel; }
        static ControlState Opposite(ControlState channel) => channel == ControlState.Up ? ControlState.Down : ControlState.Up;

        // The curve maps force to speed, never to an absolute height or an eased target.
        public float SpeedAt(float force) => (2.2f / RingSeconds) * (float)Math.Pow(MathUtil.Clamp01(force) / BandCenter, 1.35f);

        public bool Step(ProcessedSignal signal, float dt)
        {
            VerticalVelocity = 0f;
            if (Finished || !(dt > 0f) || float.IsInfinity(dt)) return false;
            if (Retrying)
            {
                // A gentle local turn approaches this ring again; never reset to the leg start.
                _retryElapsed += dt;
                float t = MathUtil.Clamp01(_retryElapsed / _retryDuration);
                float eased = t * t * (3f - 2f * t);
                float target = RingHeight(RingIndex);
                float arc = (float)Math.Sin(Math.PI * t);
                RingProgress = 1f + .20f / RingSpacing * arc * arc;
                Height = _missHeight + (target - _missHeight) * eased;
                VerticalVelocity = (target - _missHeight) * 6f * t * (1f - t) / _retryDuration;
                float held = Channel == ControlState.Up ? signal.Intensity1 : signal.Intensity2;
                if (t >= 1f && signal.State == Channel && held >= BandMin && held <= BandMax)
                {
                    RingsPassed++;
                    RingProgress = 0f;
                    Retrying = false;
                }
                return true;
            }
            if (signal.State != Channel) return false;
            float force = Channel == ControlState.Up ? signal.Intensity1 : signal.Intensity2;
            if (!(force > 0f) || float.IsInfinity(force)) return false;
            float step = Math.Min(dt, (1f - RingProgress) * RingSeconds);
            VerticalVelocity = (Rising ? 1f : -1f) * SpeedAt(force);
            Height += VerticalVelocity * step;
            RingProgress = Math.Min(1f, RingProgress + step / RingSeconds);
            if (RingProgress >= 1f - .00001f)
            {
                bool inBand = force >= BandMin && force <= BandMax;
                if (inBand && Math.Abs(Height - RingHeight(RingIndex)) <= TargetTolerance)
                {
                    RingsPassed++;
                    RingProgress = 0f;
                }
                else
                {
                    Misses++;
                    Retrying = true;
                    _retryElapsed = 0f;
                    _missHeight = Height;
                    _retryDuration = Math.Max(1.8f, Math.Abs(RingHeight(RingIndex) - Height) * 1.5f / 1.2f);
                }
            }
            return true;
        }
    }
}
