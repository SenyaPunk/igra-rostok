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
            ArrangeRoomRhythm(spec);
            FlattenCapsuleApproaches(spec);
            ConfigureStations(spec);
            return spec;
        }

        static void ConfigureStations(LevelSpec s)
        {
            float hold=s.Difficulty==DifficultyLevel.Gentle?.8f:s.Difficulty==DifficultyLevel.Precise?1.6f:1.2f;
            s.GripHoldSeconds=hold;s.FinaleHoldSeconds=hold;
            int n=0;
            foreach(var spot in s.GripSpots) {
                spot.Radius=1.05f;
                if(n>0)spot.Y=s.Route.CenterAt(spot.X)-LevelSimulation.GripHoverOffset+(n%2==0?1:-1)*Math.Max(1.25f,(s.Profile.CorridorHalfHeight-FlightModel.RobotRadius)*.9f);
                SetBand(s,n,out spot.Min,out spot.Max);n++;
            }
            for(int i=0;i<s.Flowers.Count;i++) {var v=s.Flowers[i];v.HoldSeconds=hold;if(i>0&&i!=s.FinalFlowerIndex)v.Y+=(i%2==0?1:-1)*Math.Max(1.25f,(s.Profile.CorridorHalfHeight-FlightModel.RobotRadius)*.9f);SetBand(s,i+1,out v.Min,out v.Max);}
            for(int i=0;i<s.Sluices.Count;i++){var v=s.Sluices[i];v.HoldSeconds=hold;SetBand(s,i+2,out v.Min,out v.Max);}
        }
        static void SetBand(LevelSpec s,int ordinal,out float min,out float max)
        {
            float midpoint=new[]{.43f,.66f,.32f,.54f}[ordinal%4];
            float width=s.Difficulty==DifficultyLevel.Gentle?.34f:s.Difficulty==DifficultyLevel.Precise?.17f:.25f;
            width*=new[]{1f,.85f,1.1f,.95f}[ordinal%4];
            min=midpoint-width*.5f;max=midpoint+width*.5f;
        }
        static void ArrangeRoomRhythm(LevelSpec s)
        {
            s.Route=Route(s,80f,8f,.62f);
            s.GripSpots.Clear();s.Flowers.Clear();s.Sluices.Clear();s.Seeds.Clear();s.Currents.Clear();s.Sprinklers.Clear();
            s.FinalFlowerIndex=-1;
            string[] items=s.Id=="seed-hall"?new[]{"seed","flower","gate","seed","flower","seed","gate","seed","seed"}:
                s.Id=="water-channels"?new[]{"seed","gate","flower","seed","gate","flower","seed","gate","flower"}:
                new[]{"seed","flower","gate","seed","flower","gate","seed","flower","final"};
            for(int i=0;i<items.Length;i++) {
                float x=8f+i*8f;
                var channel=i%2==0?ControlState.Down:ControlState.Up;
                if(items[i]=="seed")s.GripSpots.Add(new GripSpot(x,s.Route.CenterAt(x)-LevelSimulation.GripHoverOffset){Channel=channel});
                else if(items[i]=="gate")s.Sluices.Add(new Sluice(x,.3f,.6f,1.2f,channel));
                else {s.Flowers.Add(new Flower(x,s.Route.CenterAt(x),.3f,.6f,1.2f){Channel=channel});if(items[i]=="final")s.FinalFlowerIndex=s.Flowers.Count-1;}
            }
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
            for(int i=0;i<spec.GripSpots.Count;i++)
            {
                var spot=spec.GripSpots[i];
                if(i>0)continue;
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
            s.Objective = "Собери семена и полей цветы";
            s.Route = Route(s, 118f, 8f);
            foreach (float x in new[] { 12f, 32f, 52f, 72f, 92f })
                s.GripSpots.Add(new GripSpot(x, s.Route.CenterAt(x) - .8f));
            s.Sprinklers.Add(new Sprinkler(21f, 4.6f, 0f, 6.2f, 1f));
            s.Sprinklers.Add(new Sprinkler(61f, 4.2f, 1.3f, 6.2f, 1f));
        }

        static void WaterChannels(LevelSpec s)
        {
            s.Title = "Водяные каналы";
            s.Objective = "Собери семена, открой шлюзы и полей цветы";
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
            s.Objective = "Полей цветы и раскрой последний бутон";
            s.Route = Route(s, 112f, 11f);
            s.GripSpots.Add(new GripSpot(8f, s.Route.CenterAt(8f) - .8f));
            for (int i = 0; i < 4; i++)
            {
                float x = i == 3 ? 110.5f : 17f + 28f * i;
                s.Flowers.Add(new Flower(x, s.Route.CenterAt(x),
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
