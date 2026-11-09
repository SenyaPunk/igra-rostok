using System;
using System.Collections.Generic;

namespace Rostok.Core.Levels
{
    /// <summary>Три маршрута на 2–4 минуты. adaptation: 0 — помощь, 1 — полный профиль выбранного режима.</summary>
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
            switch (id)
            {
                case "seed-hall": SeedHall(spec); break;
                case "water-channels": WaterChannels(spec); break;
                default: GreenhouseHeart(spec); break;
            }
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

        static void SeedHall(LevelSpec s)
        {
            s.Title = "Семенной зал";
            s.Objective = "Собери семена. Пройди струи и доставь их в приёмник.";
            s.Route = Route(s, 264f, 9f);
            for (int i = 0; i < 10; i++)
            {
                float x = 14f + i * 25f;
                s.Seeds.Add(new LevelSeed(x, s.Route.CenterAt(x)));
            }
            for (int i = 0; i < 4; i++)
                s.Sprinklers.Add(new Sprinkler(38f + 58f * i, 4.6f - i * 0.2f, 1.3f * i, 6.2f, 1.0f));
            s.Gusts.Add(new GustZone(73f, 88f, -1.0f, 5.5f));
            s.Gusts.Add(new GustZone(188f, 204f, 1.1f, 6f));
            s.Anchors.Add(new Anchor(75f, s.Route.CenterAt(75f), 1.25f));
            s.Anchors.Add(new Anchor(190f, s.Route.CenterAt(190f), 1.25f));
        }

        static void WaterChannels(LevelSpec s)
        {
            s.Title = "Водяные каналы";
            s.Objective = ControlTerms.Current.WaterObjective;
            s.Route = Route(s, 246f, 13f, 0.55f);
            for (int i = 0; i < 4; i++)
            {
                float x = 44f + i * 56f;
                float midpoint = (s.Profile.BandMin + s.Profile.BandMax) * 0.5f + (i % 2 == 0 ? -0.04f : 0.04f);
                float halfWidth = (s.Profile.BandMax - s.Profile.BandMin) * (0.5f - 0.06f * i);
                s.Sluices.Add(new Sluice(x, midpoint - halfWidth, midpoint + halfWidth,
                    1f + 0.5f * i, i % 2 == 0 ? ControlState.Up : ControlState.Down));
                s.Currents.Add(new Current(x - 34f, x - 5f, i % 2 == 0 ? 0.48f : -0.48f));
                s.Seeds.Add(new LevelSeed(x - 18f, s.Route.CenterAt(x - 18f) + (i % 2 == 0 ? 0.7f : -0.7f)));
                s.Seeds.Add(new LevelSeed(x - 10f, s.Route.CenterAt(x - 10f) - (i % 2 == 0 ? 0.7f : -0.7f)));
            }
            foreach (float x in new[] { 30f, 140f, 194f })
                s.Anchors.Add(new Anchor(x, s.Route.CenterAt(x), 1.3f));
        }

        static void GreenhouseHeart(LevelSpec s)
        {
            s.Title = "Сердце оранжереи";
            s.Objective = s.UsesAction3Commands ? ControlTerms.Current.HeartObjective : ControlTerms.Current.HeartObjectiveTwoActions;
            s.Route = Route(s, 226f, 14f);
            for (int i = 0; i < 6; i++)
            {
                float x = 25f + 31f * i;
                // Окна по 7–10 секунд учитывают накопленное время остановок на полив.
                float arrival = x / s.Profile.ForwardSpeed + i * 2.4f;
                float window = s.Difficulty == DifficultyLevel.Precise ? 7f : s.Difficulty == DifficultyLevel.Gentle ? 10f : 8f;
                s.Flowers.Add(new Flower(x, s.Route.CenterAt(x), arrival - 1.0f, arrival + window,
                    s.Profile.BandMin, s.Profile.BandMax, 0.8f + (i % 3) * 0.15f));
                s.Seeds.Add(new LevelSeed(x - 5f, s.Route.CenterAt(x - 5f)));
            }
            foreach (float x in new[] { 12f, 63f, 125f, 187f })
                s.Seeds.Add(new LevelSeed(x, s.Route.CenterAt(x)));
            s.Seeds.Sort((a, b) => a.X.CompareTo(b.X));
            s.Currents.Add(new Current(76f, 91f, -0.35f));
            s.Currents.Add(new Current(169f, 184f, 0.4f));
            s.Anchors.Add(new Anchor(78f, s.Route.CenterAt(78f), 1.2f));
            s.Anchors.Add(new Anchor(171f, s.Route.CenterAt(171f), 1.2f));
            // Финальное растение слушает восемь команд. Каждую нужно начать и выдержать в своём окне.
            foreach (ControlState channel in new[] { ControlState.Up, ControlState.Rest, ControlState.Down, ControlState.Both,
                ControlState.Up, ControlState.Down, ControlState.Rest, ControlState.Both })
                s.FinalCommands.Add(new TimedCommand(channel, s.Profile.BandMin, s.Profile.BandMax,
                    channel == ControlState.Both ? 0.3f : channel == ControlState.Rest ? 0.8f : 0.65f,
                    s.Difficulty == DifficultyLevel.Precise ? 2.4f : 3.4f));
        }
    }
}
