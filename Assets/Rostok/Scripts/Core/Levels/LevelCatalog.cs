using System;
using System.Collections.Generic;

namespace Rostok.Core.Levels
{
    /// <summary>Три плотных маршрута на 70–90 секунд в обычном режиме. adaptation: 0 — помощь, 1 — полный профиль выбранного режима.</summary>
    public static class LevelCatalog
    {
        public static readonly IReadOnlyList<string> Ids = new[] { "seed-hall", "water-channels", "greenhouse-heart" };

        public static LevelSpec Create(string id, DifficultyLevel difficulty = DifficultyLevel.Normal, float adaptation = 0.5f, bool action3Available = true, bool hoverHooks = false, CoContractionMode coContraction = CoContractionMode.Stand)
        {
            if (id != "seed-hall" && id != "water-channels" && id != "greenhouse-heart") throw new ArgumentException("Неизвестный уровень: " + id, nameof(id));
            adaptation = MathUtil.Clean(adaptation);
            var basis = DifficultyProfile.For(difficulty);
            float ease = 1f - adaptation;
            var profile = new DifficultyProfile(basis.Title, basis.Description,
                basis.CorridorHalfHeight + ease * 0.25f, basis.ForwardSpeed * (0.90f + adaptation * 0.10f),
                basis.VerticalSpeed, Math.Max(0.05f, basis.BandMin - ease * 0.04f),
                Math.Min(0.95f, basis.BandMax + ease * 0.04f), basis.DeliverRestSeconds);
            var spec = new LevelSpec { Id = id, Difficulty = difficulty, Adaptation = adaptation, Profile = profile, Action3Available = action3Available, HoverHooks = hoverHooks, CoContraction = coContraction };
            spec.GripBandMin = difficulty == DifficultyLevel.Gentle ? .35f : difficulty == DifficultyLevel.Precise ? .45f : .4f;
            spec.GripBandMax = difficulty == DifficultyLevel.Gentle ? .7f : difficulty == DifficultyLevel.Precise ? .6f : .65f;
            switch (id)
            {
                case "seed-hall": SeedHall(spec); break;
                case "water-channels": WaterChannels(spec); break;
                default: GreenhouseHeart(spec); break;
            }
            FlattenCapsuleApproaches(spec);
            return spec;
        }

        // Средняя линия меняется на большей части пути: изоляция, переключение и точность нужны непрерывно.
        static FlightRoute Route(LevelSpec spec, float length, float interval, float slopeFraction = 0.7f)
        {
            const float center = 3.9f;
            float amplitude = spec.Profile.CorridorHalfHeight + 0.10f;
            var points = new List<(float x, float y)> { (0f, center), (4f, center) };
            int i = 0;
            for (float x = 4f; x + interval < length - 8f; x += interval)
            {
                float y = center + (i++ % 2 == 0 ? amplitude : -amplitude);
                points.Add((x + interval * slopeFraction, y));
                points.Add((x + interval, y));
            }
            points.Add((length - 4f, center));
            points.Add((length, center));
            return new FlightRoute(points);
        }

        // Capsules have a level approach, with two seconds of clear travel before their entry zone.
        static void FlattenCapsuleApproaches(LevelSpec spec)
        {
            var points = new List<(float x, float y)>(spec.Route.Points);
            foreach (var spot in spec.GripSpots)
            {
                float start = Math.Max(0f, spot.X - spot.Radius - spec.Profile.ForwardSpeed * 2f);
                float end = Math.Min(spec.FinishX, spot.X + spot.Radius + .8f);
                float center = spec.Route.CenterAt(spot.X);
                points.RemoveAll(p => p.x > start && p.x < end);
                points.RemoveAll(p => Math.Abs(p.x - start) < .0001f || Math.Abs(p.x - end) < .0001f);
                points.Add((start, center)); points.Add((end, center));
                spot.Y = center - LevelSimulation.GripHoverOffset;
            }
            points.Sort((a, b) => a.x.CompareTo(b.x));
            spec.Route = new FlightRoute(points);
        }

        static void SeedHall(LevelSpec s)
        {
            s.Title = "Семенной зал";
            s.Objective = "Возьми семена мягким хватом и доставь их.";
            s.Route = Route(s, 118f, 8f);
            foreach (float x in new[] { 12f, 32f, 52f, 72f, 92f })
                s.GripSpots.Add(new GripSpot(x, s.Route.CenterAt(x) - .8f));
            s.Sprinklers.Add(new Sprinkler(21f, 4.6f, 0f, 6.2f, 1f));
            s.Sprinklers.Add(new Sprinkler(61f, 4.2f, 1.3f, 6.2f, 1f));
        }

        static void WaterChannels(LevelSpec s)
        {
            s.Title = "Водяные каналы";
            s.Objective = ControlTerms.Current.WaterObjective;
            s.Route = Route(s, 114f, 11f, 0.55f);
            s.GripSpots.Add(new GripSpot(10f, s.Route.CenterAt(10f) - .8f));
            for (int i = 0; i < 3; i++)
            {
                float x = 24f + i * 32f;
                float midpoint = (s.Profile.BandMin + s.Profile.BandMax) * 0.5f + (i % 2 == 0 ? -0.035f : 0.035f);
                float halfWidth = (s.Profile.BandMax - s.Profile.BandMin) * (0.5f - 0.05f * i);
                s.Sluices.Add(new Sluice(x, midpoint - halfWidth, midpoint + halfWidth,
                    1f + 0.25f * i, i % 2 == 0 ? ControlState.Up : ControlState.Down));
                s.Currents.Add(new Current(x - 13f, x - 4f, i % 2 == 0 ? 0.48f : -0.48f));
            }
            for (int i = 1; i < 8; i++)
            {
                float x = 9f + 12f * i;
                s.Seeds.Add(new LevelSeed(x, s.Route.CenterAt(x)));
            }
        }

        static void GreenhouseHeart(LevelSpec s)
        {
            s.Title = "Сердце оранжереи";
            s.Objective = "Полей цветы и раскрой последний бутон.";
            s.Route = Route(s, 112f, 11f);
            s.GripSpots.Add(new GripSpot(8f, s.Route.CenterAt(8f) - .8f));
            for (int i = 0; i < 4; i++)
            {
                float x = i == 3 ? 110.5f : 17f + 28f * i;
                // На поливе маршрут останавливается; окно учитывает предыдущие остановки.
                float arrival = x / s.Profile.ForwardSpeed + i * 1.8f + (i > 1 ? 1.5f : 0f);
                float window = s.Difficulty == DifficultyLevel.Precise ? 9f : 12f;
                s.Flowers.Add(new Flower(x, s.Route.CenterAt(x), arrival - 2f, arrival + window,
                    s.Profile.BandMin, s.Profile.BandMax, i == 3 ? 2.4f : 0.8f + i * 0.15f));
            }
            s.FinalFlowerIndex = s.Flowers.Count - 1;
            s.FinaleHoldSeconds = 2.4f;
            for (int i = 1; i < 10; i++)
            {
                float x = 7f + 9.6f * i;
                s.Seeds.Add(new LevelSeed(x, s.Route.CenterAt(x)));
            }
            // Короткое повторение шлюза между цветами.
            s.Sluices.Add(new Sluice(59f, s.Profile.BandMin, s.Profile.BandMax, 1.2f, ControlState.Up));
            s.Currents.Add(new Current(26f, 35f, -0.35f));
        }

    }
}
