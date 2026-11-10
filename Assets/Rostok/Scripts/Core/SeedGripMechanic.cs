using System;

namespace Rostok.Core
{
    /// <summary>Grip force uses exactly the processed intensity shown by the second room gauge.</summary>
    public sealed class SeedGripMechanic
    {
        public const float HoldSeconds = .8f;
        public const float CrackSeconds = .25f;
        public const float DecaySeconds = 2f;
        public const float ExitHoldSeconds = .4f;
        public float BandMin { get; }
        public float BandMax { get; }
        public float Progress { get; private set; }
        public float Force { get; private set; }
        public bool IsComplete { get; private set; }
        public bool IsCracked { get; private set; }
        public bool ExitRequested { get; private set; }
        float _aboveSeconds, _exitSeconds;

        public SeedGripMechanic(float min = .4f, float max = .65f)
        {
            ForceBand.Widen(ref min,ref max);
            BandMin = MathUtil.Clamp01(min); BandMax = Math.Max(BandMin, MathUtil.Clamp01(max));
        }
        public void Reset()
        {
            Progress = Force = _aboveSeconds = _exitSeconds = 0f;
            IsComplete = IsCracked = ExitRequested = false;
        }
        public void InterruptContinuousHolds() { _aboveSeconds = _exitSeconds = 0f; }
        public void Step(ProcessedSignal signal, float dt)
        {
            if (!(dt > 0f) || float.IsInfinity(dt) || IsComplete || IsCracked || ExitRequested) return;
            Force = MathUtil.Clamp01(signal.Intensity2);
            _exitSeconds = signal.State == ControlState.Up ? _exitSeconds + dt : 0f;
            if (_exitSeconds + .00001f >= ExitHoldSeconds) { ExitRequested = true; return; }
            if (Force > BandMax)
            {
                _aboveSeconds += dt;
                if (_aboveSeconds > CrackSeconds + .00001f) IsCracked = true;
                return;
            }
            _aboveSeconds = 0f;
            Progress = Force >= BandMin ? Math.Min(1f, Progress + dt / HoldSeconds) : Math.Max(0f, Progress - dt / DecaySeconds);
            if (Progress + .00001f >= 1f) { Progress = 1f; IsComplete = true; }
        }
    }
}
