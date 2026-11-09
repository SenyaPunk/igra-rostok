using System;

namespace Rostok.Core
{
    public sealed class SignalConnection
    {
        public const float HoldAfter = 0.3f, PauseAfter = 1.5f, ResumeSeconds = 1f;
        long _sequence;
        float _age, _resume;
        public float Age => _age;
        public bool Holding => _age > HoldAfter;
        public bool Paused { get; private set; }
        public float ResumeRemaining => _resume;
        public void Reset() { _sequence = 0; _age = _resume = 0; Paused = false; }
        public void Step(bool external, long sequence, float dt, float packetAge = 0f)
        {
            if (!external) { Reset(); return; }
            dt = Math.Max(0f, dt);
            bool wasHolding = _age > HoldAfter;
            bool received = sequence > 0 && sequence != _sequence;
            _age = received ? Math.Max(0f, packetAge) : Math.Max(packetAge, _age + dt);
            _sequence = sequence;
            if (_age > PauseAfter) { Paused = true; _resume = ResumeSeconds; }
            if (!Paused) return;
            if (_age > HoldAfter) { _resume = ResumeSeconds; return; }
            if (received && wasHolding) { _resume = ResumeSeconds; return; }
            _resume = Math.Max(0f, _resume - dt);
            if (_resume <= 0f) Paused = false;
        }
    }
}
