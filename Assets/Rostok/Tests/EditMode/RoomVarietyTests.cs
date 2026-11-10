using System;
using System.Collections;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    public sealed class RoomVarietyTests
    {
        static readonly float[,] Baseline = { { 83.80f, 84.30f, 77.06f }, { 76.28f, 76.78f, 71.40f }, { 73.38f, 73.92f, 69.84f } };
        public static IEnumerable Cases
        {
            get
            {
                foreach (DifficultyLevel mode in Enum.GetValues(typeof(DifficultyLevel)))
                    for (int room = 0; room < LevelCatalog.Ids.Count; room++)
                        yield return new object[] { mode, room };
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void EveryObjectCanBeReachedAndRoomTimingStaysWithinBudget(DifficultyLevel mode, int room)
        {
            string id = LevelCatalog.Ids[room];
            var sim = M5Signals.Play(LevelCatalog.Create(id, mode));
            TestContext.WriteLine($"VARIETY,{mode},{id},{sim.Time:F2},{sim.Result.WallBumps}");
            Assert.That(sim.Finished, Is.True, id + " " + mode);
            Assert.That(sim.Result.SeedsGripped, Is.EqualTo(sim.Spec.GripSpots.Count));
            Assert.That(sim.Result.FlowersWatered, Is.EqualTo(sim.Spec.Flowers.Count));
            Assert.That(sim.Result.GatesOpened, Is.EqualTo(sim.Spec.Sluices.Count));
            Assert.That(sim.Result.CapsulesMissed + sim.Result.FlowersMissed, Is.Zero);
            Assert.That(sim.Result.WallBumps, Is.Zero);
            Assert.That(sim.Time, Is.InRange(70f, 85f));
            Assert.That(Math.Abs(sim.Time - Baseline[(int)mode,room]), Is.LessThanOrEqualTo(5f));
        }

        [TestCaseSource(nameof(Cases))]
        public void PaceZonesStayClearAndCalmFlightLastsFourSeconds(DifficultyLevel mode, int room)
        {
            var s = LevelCatalog.Create(LevelCatalog.Ids[room], mode);
            foreach (var spot in s.GripSpots) AssertOutsidePaceZones(s, spot.X);
            foreach (var flower in s.Flowers) AssertOutsidePaceZones(s, flower.X);
            foreach (var gate in s.Sluices) AssertOutsidePaceZones(s, gate.X);
            var sim = new LevelSimulation(s); float calm = 0, fastest = 0;
            while (!sim.Finished && sim.Time < 150f)
            {
                if (s.IsCalmAt(sim.Flight.X) && sim.CurrentMode == RostokMode.Flight) calm += M5Signals.Dt;
                if (s.TailwindAt(sim.Flight.X) > .9f) fastest = Math.Max(fastest, sim.ForwardSpeedScale);
                sim.Step(M5Signals.Pilot(sim), M5Signals.Dt);
            }
            Assert.That(calm, Is.InRange(3.7f, 5f));
            Assert.That(fastest, Is.InRange(1.13f, 1.201f));
            Assert.That(s.CorridorHalfHeightAt((s.TailwindStartX+s.TailwindEndX)/2), Is.GreaterThan(s.Profile.CorridorHalfHeight+.3f));
        }
        static void AssertOutsidePaceZones(LevelSpec s, float x)
        {
            Assert.That(s.IsCalmAt(x), Is.False, "Object in calm flight");
            Assert.That(s.TailwindAt(x), Is.Zero, "Object in tailwind");
        }

        [Test]
        public void GoldenSeedHasANarrowerBandAndAwardsItsBonusOnlyOnce()
        {
            var s=LevelCatalog.Create("seed-hall");var last=s.GripSpots[s.GripSpots.Count-1];
            Assert.That(last.Golden,Is.True);
            Assert.That(last.Max-last.Min,Is.LessThan(s.GripSpots[0].Max-s.GripSpots[0].Min));
            var sim=M5Signals.Play(s);
            Assert.That(sim.Result.BonusScore,Is.EqualTo(LevelSimulation.GoldenSeedBonus));
            Assert.That(sim.Result.Score,Is.EqualTo(sim.Result.CleanHolds*100+LevelSimulation.GoldenSeedBonus));
            M5Signals.Feed(sim,ControlState.Down,3f);
            Assert.That(sim.Result.BonusScore,Is.EqualTo(LevelSimulation.GoldenSeedBonus));
        }

        [Test]
        public void HeartHasThreeQuickFlowersOnOneChannelBeforeTheFinale()
        {
            var s=LevelCatalog.Create("greenhouse-heart");Assert.That(s.FlowerBedCount,Is.EqualTo(3));
            Assert.That(s.Flowers.Count,Is.EqualTo(4));
            for(int i=0;i<3;i++) {
                var f=s.Flowers[i];Assert.That(f.Channel,Is.EqualTo(s.Flowers[0].Channel));
                Assert.That(f.HoldSeconds,Is.LessThan(s.FinaleHoldSeconds));
                Assert.That(f.Y,Is.EqualTo(s.Route.CenterAt(f.X)).Within(.001f));
                if(i>0)Assert.That(f.X-s.Flowers[i-1].X,Is.EqualTo(5f));
            }
            var sim=new LevelSimulation(s);bool combo=false;
            while(!sim.Finished&&sim.Time<150f){sim.Step(M5Signals.Pilot(sim),M5Signals.Dt);combo|=sim.LastStationCompletedBed;}
            Assert.That(combo,Is.True);Assert.That(sim.FinaleStagesCompleted,Is.EqualTo(3));
        }

        [Test]
        public void SeedHallHasAnUpperMiddleLowerSlalom()
        {
            var s = LevelCatalog.Create("seed-hall");
            for (int i = 1; i <= 3; i++)
            {
                var spot = s.GripSpots[i];
                float offset = spot.Y + LevelSimulation.GripHoverOffset - s.Route.CenterAt(spot.X);
                if (i == 1) Assert.That(offset, Is.GreaterThan(1f));
                if (i == 2) Assert.That(offset, Is.Zero.Within(.001f));
                if (i == 3) Assert.That(offset, Is.LessThan(-1f));
                if (i > 1) Assert.That(spot.X - s.GripSpots[i-1].X, Is.InRange(4f, 5f));
            }
        }

        [Test]
        public void SlalomHasTwoToThreeSecondsOfForwardFlightBetweenCapsules()
        {
            var sim = new LevelSimulation(LevelCatalog.Create("seed-hall"));
            float[] flight = new float[2];
            for (int step = 0; step < 15000 && !sim.Finished; step++)
            {
                float x = sim.Flight.X;
                int taken = sim.Result.SeedsGripped;
                sim.Step(M5Signals.Pilot(sim), M5Signals.Dt);
                if (taken >= 2 && taken <= 3 && sim.CurrentMode == RostokMode.Flight && sim.Flight.X > x)
                    flight[taken-2] += M5Signals.Dt;
            }
            foreach (float seconds in flight)
            {
                TestContext.WriteLine("SLALOM," + seconds);
                Assert.That(seconds, Is.InRange(2f,3f));
            }
        }

        [Test]
        public void WaterChannelsHaveStraightApproachesToEveryGate()
        {
            var s = LevelCatalog.Create("water-channels");
            foreach (var gate in s.Sluices)
                Assert.That(s.Route.CenterAt(gate.X-3f), Is.EqualTo(s.Route.CenterAt(gate.X+1f)).Within(.001f));
        }

        [Test]
        public void HeartEndsWithALongLevelApproach()
        {
            var s = LevelCatalog.Create("greenhouse-heart");
            float end = s.Flowers[s.FinalFlowerIndex].X;
            Assert.That(s.Route.CenterAt(end-10f), Is.EqualTo(s.Route.CenterAt(end)).Within(.001f));
        }
    }
}
