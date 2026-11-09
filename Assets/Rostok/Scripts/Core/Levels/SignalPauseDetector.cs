using System;

namespace Rostok.Core.Levels
{
    /// <summary>Совместимый детектор удержания для старых вызовов; комнаты используют Action3Gesture.</summary>
    public sealed class SignalPauseDetector
    {
        public const float HoldSeconds = 2f;
        public float HeldSeconds { get; private set; }
        bool _fired;
        public bool Step(ControlState state, float dt, bool atAnchor = false)
        {
            if (state != ControlState.Both || atAnchor) { Reset(); return false; }
            if (!(dt > 0f) || float.IsInfinity(dt)) return false;
            HeldSeconds += dt;
            if (_fired || HeldSeconds + 0.00001f < HoldSeconds) return false;
            _fired = true;
            return true;
        }
        public void Reset() { HeldSeconds = 0f; _fired = false; }
    }
}
