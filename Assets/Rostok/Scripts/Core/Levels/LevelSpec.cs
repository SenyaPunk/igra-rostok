using System;
using System.Collections.Generic;

namespace Rostok.Core.Levels
{
    public enum LevelMode { Flight, Watering }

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
        public float X, Y, OpenFrom, OpenUntil, Min, Max, HoldSeconds;
        public Flower(float x, float y, float openFrom, float openUntil, float min, float max, float holdSeconds)
        { X = x; Y = y; OpenFrom = openFrom; OpenUntil = openUntil; Min = min; Max = max; HoldSeconds = holdSeconds; }
        public bool IsOpen(float time) => time >= OpenFrom && time <= OpenUntil;
    }

    public sealed class TimedCommand
    {
        public ControlState Channel;
        public float Min, Max, HoldSeconds, WindowSeconds;
        public TimedCommand(ControlState channel, float min, float max, float holdSeconds, float windowSeconds = 3f)
        { Channel = channel; Min = min; Max = max; HoldSeconds = holdSeconds; WindowSeconds = windowSeconds; }
    }

    /// <summary>Чистые данные трассы. Время окон цветов отсчитывается от начала уровня, в секундах.</summary>
    public sealed class LevelSpec
    {
        public string Id, Title, Objective;
        public FlightRoute Route;
        public DifficultyProfile Profile;
        public DifficultyLevel Difficulty;
        public float Adaptation;
        /// <summary>Доступность третьего сигнала, в том числе для вызова паузы.</summary>
        public bool Action3Available = true;
        public bool HoverHooks;
        public CoContractionMode CoContraction = CoContractionMode.Stand;
        public bool UsesHoverHooks => HoverHooks || !Action3Available;
        public bool UsesAction3Commands => Action3Available && !UsesHoverHooks;
        public readonly List<LevelSeed> Seeds = new List<LevelSeed>();
        public readonly List<Sprinkler> Sprinklers = new List<Sprinkler>();
        public readonly List<GustZone> Gusts = new List<GustZone>();
        public readonly List<Anchor> Anchors = new List<Anchor>();
        public readonly List<Sluice> Sluices = new List<Sluice>();
        public readonly List<Current> Currents = new List<Current>();
        public readonly List<Flower> Flowers = new List<Flower>();
        public readonly List<TimedCommand> FinalCommands = new List<TimedCommand>();
        public float FinishX => Route.Length;
        public float FinishY => Route.CenterAt(Route.Length);
        /// <summary>Доля расчётного времени, требующая изменения высоты или точного удержания команды.</summary>
        public float TimingCriticalFraction
        {
            get
            {
                // Объединение интервалов: ветер на наклоне не считается дважды.
                var intervals = new List<(float start, float end)>();
                var points = Route.Points;
                for (int i = 1; i < points.Count; i++)
                    if (Math.Abs(points[i].y - points[i - 1].y) > 0.01f) intervals.Add((points[i - 1].x, points[i].x));
                foreach (var gust in Gusts) intervals.Add((gust.StartX, gust.EndX));
                foreach (var current in Currents) intervals.Add((current.StartX, current.EndX));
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
                foreach (var gate in Sluices) holds += gate.HoldSeconds;
                foreach (var flower in Flowers) holds += flower.HoldSeconds + 0.6f;
                foreach (var command in FinalCommands) holds += command.HoldSeconds;
                return (criticalDistance / Profile.ForwardSpeed + holds) / (Route.Length / Profile.ForwardSpeed + holds);
            }
        }
        public float EstimatedSeconds => Route.Length / Profile.ForwardSpeed + Sluices.Count * 3f + Flowers.Count * 3f + FinalCommands.Count;
    }
}
