using System;

namespace Rostok.Core
{
    public sealed class HookAnchor
    {
        public const float HoldSeconds = .8f;
        public float Progress { get; private set; }
        public bool Anchored { get; private set; }
        bool _mustLeave;
        public void Reset() { Progress = 0; Anchored = _mustLeave = false; }
        // Returns true while docking or attached, so the flight model stops at the hook.
        public bool Step(bool nearby, ControlState state, bool hover, float dt)
        {
            if (!nearby) { Reset(); return false; }
            if (Anchored)
            {
                if (state == ControlState.Up || state == ControlState.Down)
                { Anchored = false; Progress = 0; _mustLeave = true; return false; }
                return true;
            }
            if (_mustLeave) return false;
            if (!hover)
            {
                Anchored = state == ControlState.Both; Progress = Anchored ? 1f : 0f; return Anchored;
            }
            if (state != ControlState.Rest) { Progress = 0; return false; }
            Progress = Math.Min(1f, Progress + Math.Max(0, dt) / HoldSeconds);
            Anchored = Progress >= 1f; return true;
        }
    }
    public sealed class FlightHook
    {
        public readonly float X, Y;
        public FlightHook(float x, float y) { X = x; Y = y; }
    }
}
