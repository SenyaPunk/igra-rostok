using System;
using System.Collections.Generic;

namespace Rostok.Core.Levels
{
    public enum LevelMode { Flight, Watering, Grip, Gate }
    public enum RostokMode { Flight, Grip, Water, Gate }

    public sealed class GripSpot
    {
        public float X, Y, Radius;
        public bool Golden;
        public ControlState Channel=ControlState.Down;
        public float Min=float.NaN, Max=float.NaN;
        public GripSpot(float x, float y, float radius = 1.3f) { X = x; Y = y; Radius = radius; }
    }

    public sealed class LevelSeed
    {
        public float X, Y;
        public LevelSeed(float x, float y) { X = x; Y = y; }
    }

    public sealed class Sprinkler
    {
        public float X, Period, Phase, JetHeight, Width;
        public Sprinkler(float x, float period, float phase, float jetHeight, float width)
        { X = x; Period = period; Phase = phase; JetHeight = jetHeight; Width = width; }
        public bool IsOn(float time) => Period > 0f && PositiveMod(time + Phase, Period) < Period * 0.48f;
        static float PositiveMod(float value, float divisor) => (value % divisor + divisor) % divisor;
    }

    public sealed class GustZone
    {
        public float StartX, EndX, Strength, Period;
        public float WarningSeconds = 1.5f;
        public float ActiveSeconds = 2f;
        public GustZone(float startX, float endX, float strength, float period)
        { StartX = startX; EndX = endX; Strength = strength; Period = period; }
        public float VelocityAt(float time) => Period <= 0f || time % Period < Period * 0.65f ? Strength : 0f;
    }

    public sealed class Anchor
    {
        public float X, Y, Radius;
        public Anchor(float x, float y, float radius = 1.2f) { X = x; Y = y; Radius = radius; }
    }

    public sealed class Sluice
    {
        public float X, Min, Max, HoldSeconds;
        public ControlState Channel;
        public Sluice(float x, float min, float max, float holdSeconds, ControlState channel)
        { X = x; Min = min; Max = max; HoldSeconds = holdSeconds; Channel = channel; }
    }

    public sealed class Current
    {
        public float StartX, EndX, Drift;
        public Current(float startX, float endX, float drift) { StartX = startX; EndX = endX; Drift = drift; }
    }

    public sealed class Flower
    {
        public float X, Y, Min, Max, HoldSeconds;
        public ControlState Channel=ControlState.Up;
        public Flower(float x, float y, float min, float max, float holdSeconds)
        { X = x; Y = y; Min = min; Max = max; HoldSeconds = holdSeconds; }
    }

    public sealed class TimedCommand
    {
        public ControlState Channel;
        public float Min, Max, HoldSeconds, WindowSeconds;
        public TimedCommand(ControlState channel, float min, float max, float holdSeconds, float windowSeconds = 3f)
        { Channel = channel; Min = min; Max = max; HoldSeconds = holdSeconds; WindowSeconds = windowSeconds; }
    }

    /// <summary>Чистые данные трассы. Цветы раскрываются только после полива.</summary>
    public sealed class LevelSpec
    {
        public string Id, Title, Objective;
        public FlightRoute Route;
        public DifficultyProfile Profile;
        public DifficultyLevel Difficulty;
        public float Adaptation;
        /// <summary>Индекс финального цветка; −1 у комнат без финальной сцены.</summary>
        public int FinalFlowerIndex = -1;
        public float FinaleHoldSeconds = 2.4f;
        public int FlowerBedCount;
        public ControlState FinaleFirstChannel = ControlState.Down;
        /// <summary>Доступность третьего сигнала, в том числе для вызова паузы.</summary>
        public bool Action3Available = true;
        public bool HoverHooks;
        public CoContractionMode CoContraction = CoContractionMode.Stand;
        public bool UsesHoverGrip => HoverHooks || !Action3Available || CoContraction != CoContractionMode.Stand;
        // Compatibility for the pre-grip art branch; no level contains hooks.
        public bool UsesHoverHooks => false;
        public bool UsesAction3Commands => Action3Available && !UsesHoverGrip;
        public float GripBandMin = .4f, GripBandMax = .65f, GripHoldSeconds = .8f;
        public readonly List<GripSpot> GripSpots = new List<GripSpot>();
        public readonly List<LevelSeed> Seeds = new List<LevelSeed>();
        public readonly List<Sprinkler> Sprinklers = new List<Sprinkler>();
        public readonly List<GustZone> Gusts = new List<GustZone>();
        public readonly List<Anchor> Anchors = new List<Anchor>();
        public readonly List<Sluice> Sluices = new List<Sluice>();
        public readonly List<Current> Currents = new List<Current>();
        public readonly List<Flower> Flowers = new List<Flower>();
        public readonly List<TimedCommand> FinalCommands = new List<TimedCommand>();
        public float CorridorHalfHeightAt(float x)
        {
            float extra=0f;
            for(int i=1;i<GripSpots.Count;i++)extra=Math.Max(extra,Pocket(x,GripSpots[i].X));
            for(int i=1;i<Flowers.Count;i++)if(i!=FinalFlowerIndex)extra=Math.Max(extra,Pocket(x,Flowers[i].X));
            return Profile.CorridorHalfHeight+extra+.4f*TailwindAt(x);
        }
        static float Pocket(float x,float center) {float t=MathUtil.Clamp01((4f-Math.Abs(x-center))/2f);return .65f*t*t*(3f-2f*t);}
        // Short, empty stretches vary the pace without changing controls or station rules.
        public float CalmStartX, CalmEndX, TailwindStartX, TailwindEndX;
        public bool IsCalmAt(float x) => CalmEndX > CalmStartX && x >= CalmStartX && x <= CalmEndX;
        public float TailwindAt(float x)
        {
            if (TailwindEndX <= TailwindStartX) return 0f;
            float t = MathUtil.Clamp01(Math.Min(x - TailwindStartX, TailwindEndX - x) / .6f);
            return t*t*(3f-2f*t);
        }
        public float SpeedScaleAt(float x) => IsCalmAt(x) ? .8f : 1f + .2f*TailwindAt(x);
        public float FinishX => Route.Length;
        public float FinishY => Route.CenterAt(Route.Length);
        /// <summary>Доля расчётного времени, требующая изменения высоты или точного удержания команды.</summary>
        public float TimingCriticalFraction
        {
            get
            {
                // Объединение интервалов: механика на наклоне не считается дважды.
                var intervals = new List<(float start, float end)>();
                var points = Route.Points;
                for (int i = 1; i < points.Count; i++)
                    if (Math.Abs(points[i].y - points[i - 1].y) > 0.01f) intervals.Add((points[i - 1].x, points[i].x));
                foreach (var current in Currents) intervals.Add((current.StartX, current.EndX));
                foreach (var spot in GripSpots) intervals.Add((spot.X - spot.Radius - Profile.ForwardSpeed * 2f, spot.X + spot.Radius));
                foreach (var jet in Sprinklers) intervals.Add((jet.X - jet.Width * 0.5f, jet.X + jet.Width * 0.5f));
                intervals.Sort((a, b) => a.start.CompareTo(b.start));
                float criticalDistance = 0f, end = 0f;
                foreach (var interval in intervals)
                {
                    float start = Math.Max(0f, interval.start), stop = Math.Min(Route.Length, interval.end);
                    if (stop > Math.Max(start, end)) criticalDistance += stop - Math.Max(start, end);
                    end = Math.Max(end, stop);
                }
                float holds = 0f;
                holds += GripSpots.Count * (GripHoldSeconds + (UsesHoverGrip ? .8f : .3f));
                foreach (var gate in Sluices) holds += gate.HoldSeconds;
                foreach (var flower in Flowers) holds += flower.HoldSeconds + 0.6f;
                foreach (var command in FinalCommands) holds += command.HoldSeconds;
                return (criticalDistance / Profile.ForwardSpeed + holds) / (Route.Length / Profile.ForwardSpeed + holds);
            }
        }
        /// <summary>Полёт и удержания с небольшим запасом на смену режима.</summary>
        public float EstimatedSeconds
        {
            get
            {
                float seconds = Route.Length / Profile.ForwardSpeed + Profile.DeliverRestSeconds;
                foreach (var gate in Sluices) seconds += gate.HoldSeconds + 0.2f;
                foreach (var flower in Flowers) seconds += flower.HoldSeconds + (UsesAction3Commands ? 0.6f : 0.1f);
                seconds += GripSpots.Count * (GripHoldSeconds + (UsesHoverGrip ? .8f : .3f));
                foreach (var command in FinalCommands) seconds += command.HoldSeconds;
                return seconds;
            }
        }
    }
}
