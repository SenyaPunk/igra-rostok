using System;

namespace Rostok.Core
{
    public enum Action3Event { None, Short, Long }

    /// <summary>One physical command: a released short tap changes mode; a long hold opens pause.</summary>
    public sealed class Action3Gesture
    {
        public const float ShortMinSeconds = .15f;
        public const float ShortMaxSeconds = 1f;
        public const float PauseSeconds = 2f;
        public float HeldSeconds { get; private set; }
        public float VisiblePauseProgress => HeldSeconds <= ShortMaxSeconds ? 0f : MathUtil.Clamp01((HeldSeconds - ShortMaxSeconds) / (PauseSeconds - ShortMaxSeconds));
        bool _longSent;

        public void Reset() { HeldSeconds = 0f; _longSent = false; }
        public Action3Event Step(ControlState state, float dt)
        {
            if (!(dt > 0f) || float.IsInfinity(dt)) return Action3Event.None;
            if (state == ControlState.Both)
            {
                HeldSeconds += dt;
                if (!_longSent && HeldSeconds + .00001f >= PauseSeconds)
                { _longSent = true; return Action3Event.Long; }
                return Action3Event.None;
            }
            bool shortTap = !_longSent && HeldSeconds + .00001f >= ShortMinSeconds && HeldSeconds <= ShortMaxSeconds + .00001f;
            Reset();
            return shortTap ? Action3Event.Short : Action3Event.None;
        }
    }
}
