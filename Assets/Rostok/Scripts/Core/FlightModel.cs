using System;
using System.Collections.Generic;

namespace Rostok.Core
{
    /// <summary>Маршрут полёта: ломаная средней линии коридора (x — вперёд, y — высота), в метрах.</summary>
    public sealed class FlightRoute
    {
        readonly List<(float x, float y)> _points = new List<(float, float)>();
        public float Length => _points.Count == 0 ? 0f : _points[_points.Count - 1].x;
        public IReadOnlyList<(float x, float y)> Points => _points;

        public FlightRoute(IEnumerable<(float x, float y)> points)
        {
            _points.AddRange(points);
            if (_points.Count < 2) throw new ArgumentException("Маршрут должен содержать минимум две точки");
            for (int i = 1; i < _points.Count; i++)
                if (_points[i].x <= _points[i - 1].x) throw new ArgumentException("Точки маршрута должны идти по возрастанию x");
        }

        public float CenterAt(float x)
        {
            if (x <= _points[0].x) return _points[0].y;
            for (int i = 1; i < _points.Count; i++)
            {
                if (x <= _points[i].x)
                {
                    var a = _points[i - 1]; var b = _points[i];
                    float t = (x - a.x) / (b.x - a.x);
                    return a.y + (b.y - a.y) * t;
                }
            }
            return _points[_points.Count - 1].y;
        }
    }

    public enum FlightEvent { None, WallBump, SeedCollected, CoActivationStarted, Delivered }

    public sealed class FlightSeed
    {
        public float X, Y;
        public bool Collected;
        public FlightSeed(float x, float y) { X = x; Y = y; }
    }

    /// <summary>
    /// Модель полёта робота (порт dist/game.mjs). Канал 1 поднимает, канал 2 опускает,
    /// покой удерживает высоту, совместная активация останавливает полёт.
    /// Скорость подъёма/спуска пропорциональна силе сокращения (пропорциональный режим ТЗ).
    /// </summary>
    public sealed class FlightModel
    {
        public const float RobotRadius = 0.35f;
        public const float SeedPickRadiusX = 0.6f;
        public const float SeedPickRadiusY = 0.7f;
        public const float BumpCooldown = 1.5f;

        public FlightRoute Route { get; }
        public DifficultyProfile Profile { get; set; }
        public float X { get; private set; }
        public float Y { get; private set; }
        public float VerticalVelocity { get; private set; }
        /// <summary>Внешний снос среды (м/с). Покой сохраняет тягу нулевой, но не отменяет течение.</summary>
        public float ExternalVerticalVelocity { get; set; }
        public bool Blocked { get; private set; }
        /// <summary>Если false, робот висит на месте по x (станции обучения) и может только подниматься/опускаться.</summary>
        public bool ForwardEnabled { get; set; } = true;
        /// <summary>Station approach speed; separate from vertical force control.</summary>
        public Func<float,float> CorridorHalfHeightAt { get; set; }
        public float ForwardSpeedScale { get; set; } = 1f;
        /// <summary>Вертикальные ограничения вне коридора (для станций обучения), абсолютные высоты.</summary>
        public float MinY { get; set; } = float.NegativeInfinity;
        public float MaxY { get; set; } = float.PositiveInfinity;
        public bool HoverHooks { get; set; }
        public HookAnchor Anchor { get; } = new HookAnchor();
        public readonly List<FlightHook> Hooks = new List<FlightHook>();
        public readonly List<FlightSeed> Seeds = new List<FlightSeed>();
        public float FinishRest { get; private set; }
        public bool Finished { get; private set; }
        /// <summary>Допуск по высоте у финиша.</summary>
        public float FinishTolerance { get; set; } = 0.6f;

        float _bumpCooldown;
        ControlState _prevState = ControlState.Rest;
        readonly List<FlightEvent> _events = new List<FlightEvent>();
        public IReadOnlyList<FlightEvent> Events => _events;

        public FlightModel(FlightRoute route, DifficultyProfile profile)
        {
            Route = route; Profile = profile;
            X = 0f; Y = route.CenterAt(0f);
        }

        public void Teleport(float x, float y) { X = x; Y = y; VerticalVelocity = 0f; }

        public void Step(ProcessedSignal s, float dt)
        {
            _events.Clear();
            if (!(dt > 0f) || Finished) return;
            if (dt > 0.05f) dt = 0.05f;
            _bumpCooldown = Math.Max(0f, _bumpCooldown - dt);

            bool nearby = false;
            foreach (var hook in Hooks)
                if (Math.Abs(hook.X - X) < .8f && Math.Abs(hook.Y - Y) < .65f) { nearby = true; break; }
            if (Anchor.Step(nearby, s.State, HoverHooks, dt)) { VerticalVelocity = 0; Blocked = false; return; }
            if (s.State == ControlState.Both)
            {
                if (_prevState != ControlState.Both) _events.Add(FlightEvent.CoActivationStarted);
                _prevState = s.State;
                VerticalVelocity = 0f;
                Blocked = false;
                return;
            }
            _prevState = s.State;

            float v = 0f;
            if (s.State == ControlState.Up) v = Profile.VerticalSpeed * s.Intensity1;
            else if (s.State == ControlState.Down) v = -Profile.VerticalSpeed * s.Intensity2;
            v += ExternalVerticalVelocity;
            VerticalVelocity = v;

            float proposedY = Y + v * dt;
            float allowed = (CorridorHalfHeightAt?.Invoke(X)??Profile.CorridorHalfHeight) - RobotRadius;
            float lo = MinY, hi = MaxY;
            if (ForwardEnabled)
            {
                float c = Route.CenterAt(X);
                lo = Math.Max(lo, c - allowed);
                hi = Math.Min(hi, c + allowed);
            }
            float newY = Clamp(proposedY, lo, hi);
            bool pressingWall = Math.Abs(proposedY - newY) > 0.0005f;
            Y = newY;

            float newX = X;
            bool beyondWall = false;
            if (ForwardEnabled)
            {
                newX = Math.Min(Route.Length, X + Profile.ForwardSpeed * Math.Min(1.2f, Math.Max(0f, ForwardSpeedScale)) * dt);
                beyondWall = Math.Abs(Y - Route.CenterAt(newX)) > (CorridorHalfHeightAt?.Invoke(newX)??Profile.CorridorHalfHeight)-RobotRadius + 0.001f;
            }
            Blocked = pressingWall || ForwardEnabled && beyondWall;
            if (Blocked)
            {
                newX = X;
                if (_bumpCooldown <= 0f) { _events.Add(FlightEvent.WallBump); _bumpCooldown = BumpCooldown; }
            }
            X = newX;

            foreach (var seed in Seeds)
            {
                if (!seed.Collected && Math.Abs(seed.X - X) < SeedPickRadiusX && Math.Abs(seed.Y - Y) < SeedPickRadiusY)
                {
                    seed.Collected = true;
                    _events.Add(FlightEvent.SeedCollected);
                }
            }

            if (ForwardEnabled && X >= Route.Length - 0.0001f)
            {
                bool aligned = Math.Abs(Y - Route.CenterAt(Route.Length)) < FinishTolerance;
                FinishRest = aligned && s.State == ControlState.Rest ? FinishRest + dt : 0f;
                if (FinishRest >= Profile.DeliverRestSeconds)
                {
                    Finished = true;
                    _events.Add(FlightEvent.Delivered);
                }
            }
        }

        static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
    }
}
