using System;

namespace Rostok.Core
{
    /// <summary>Presentation only: never changes the route or the flight collision tolerance.</summary>
    public static class CorridorReveal
    {
        public const float QuietAlpha = .05f;
        public const float VisibleAlpha = .8f;
        public const float SmoothingSeconds = .15f;

        public static float TrailSeconds(DifficultyLevel mode) => mode == DifficultyLevel.Precise ? 3f : 4.5f;

        public static float ProximityAlpha(float normalizedDistance, DifficultyLevel mode)
        {
            float start = mode == DifficultyLevel.Precise ? .7f : .55f;
            float end = mode == DifficultyLevel.Precise ? .97f : .95f;
            return QuietAlpha + (VisibleAlpha - QuietAlpha) * SmoothStep(start, end, Math.Abs(normalizedDistance));
        }

        public static float EdgeTarget(FlightRoute route, float sampleX, float robotX, float robotY,
            float tolerance, float forwardSpeed, DifficultyLevel mode, bool alwaysVisible)
        {
            float alpha=alwaysVisible?.55f:mode==DifficultyLevel.Gentle?.44f:.38f;
            if(!(tolerance>0))return alpha;
            float distance=sampleX-robotX;
            if(Math.Abs(distance)<Math.Max(.5f,forwardSpeed))alpha=Math.Max(alpha,ProximityAlpha((robotY-route.CenterAt(robotX))/tolerance,mode));
            if(distance>=0&&distance<=forwardSpeed*2f && Math.Abs(route.CenterAt(sampleX)-route.CenterAt(robotX))>.25f)alpha=Math.Max(alpha,.78f);
            return alpha;
        }

        public static float TrailAlpha(float sampleX, float robotX, float speed, DifficultyLevel mode)
        {
            float distance = sampleX - robotX;
            float horizon = Math.Max(.01f, speed) * TrailSeconds(mode);
            return .25f * SmoothStep(-.55f, .05f, distance) * (1f - SmoothStep(horizon - .6f, horizon, distance));
        }

        public static float SmoothStep(float from, float to, float value)
        {
            float t = Math.Max(0f, Math.Min(1f, (value - from) / (to - from)));
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>Small target deadband plus exponential response, independent of frame rate.</summary>
    public struct CorridorAlpha
    {
        public float Value { get; private set; }
        float _target;
        public CorridorAlpha(float value) { Value = _target = value; }
        public float Step(float target, float dt)
        {
            if (Math.Abs(target - _target) >= .015f) _target = target;
            if (dt > 0f) Value += (_target - Value) * (1f - (float)Math.Exp(-dt / CorridorReveal.SmoothingSeconds));
            return Value;
        }
    }
}
