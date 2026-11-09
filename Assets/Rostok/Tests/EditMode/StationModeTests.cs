using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Core.Meta;

namespace Rostok.Tests
{
    public sealed class StationModeTests
    {
        const float Dt = .01f;
        static ProcessedSignal Signal(ControlState state, float force = .5f)
        {
            bool up = state == ControlState.Up || state == ControlState.Both;
            bool down = state == ControlState.Down || state == ControlState.Both;
            return new ProcessedSignal(up ? force : 0f, down ? force : 0f, up, down, state, up ? force : 0f, down ? force : 0f);
        }
        static LevelSpec Spec() => new LevelSpec {
            Id = "station-probe", Difficulty = DifficultyLevel.Normal,
            Route = new FlightRoute(new[] { (0f, 3f), (30f, 3f) }),
            Profile = new DifficultyProfile("", "", 2f, 1.8f, 2.6f, .3f, .6f, .5f)
        };
        static void Feed(LevelSimulation sim, ControlState state, float seconds, float force = .5f)
        { for (int i = 0; i < (int)Math.Round(seconds / Dt); i++) sim.Step(Signal(state, force), Dt); }
        sealed class Sink : IGameEventSink
        {
            public readonly List<GameEvent> Events = new List<GameEvent>();
            public void Emit(GameEvent e) => Events.Add(e);
        }

        [TestCase(ControlState.Up, 1)]
        [TestCase(ControlState.Down, 2)]
        public void GateDocksSmoothlyBlocksBothAxesAndReturnsToFlight(ControlState channel, int forceChannel)
        {
            var spec = Spec(); spec.Sluices.Add(new Sluice(4f, .4f, .6f, .8f, channel));
            spec.Currents.Add(new Current(0f, 10f, 1f));
            var sim = new LevelSimulation(spec);
            sim.Flight.Teleport(2.4f, 3.8f);
            sim.Step(Signal(channel), Dt);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Gate));
            Assert.That(sim.Flight.X, Is.InRange(2.4f, 4f - LevelSimulation.GateDockOffset));
            Assert.That(sim.Flight.Y, Is.InRange(3f, 3.8f));
            Assert.That(sim.GateDocked, Is.False);
            Assert.That(sim.ForceProgress, Is.Zero, "No hold is required during automatic approach.");
            Feed(sim, channel, .29f);
            Assert.That(sim.GateDocked, Is.True);
            Assert.That(sim.Flight.X, Is.EqualTo(4f - LevelSimulation.GateDockOffset).Within(.001f));
            Assert.That(sim.Flight.Y, Is.EqualTo(3f).Within(.001f));
            Assert.That(sim.ActiveForceChannel, Is.EqualTo(forceChannel));
            Assert.That(sim.ForceBandMin, Is.EqualTo(.4f)); Assert.That(sim.ForceBandMax, Is.EqualTo(.6f));
            Feed(sim, channel, .4f);
            Assert.That(sim.Flight.X, Is.EqualTo(4f - LevelSimulation.GateDockOffset).Within(.001f));
            Assert.That(sim.Flight.Y, Is.EqualTo(3f).Within(.001f));
            Assert.That(sim.ForceProgress, Is.InRange(.49f, .54f));
            Assert.That(sim.Result.WallBumps, Is.Zero);
            Feed(sim, channel, .4f);
            Assert.That(sim.SluiceOpen[0], Is.True);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.ActiveForceChannel, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WaterUsesFirstForceChannelAndAutomaticallyResumesAfterSuccess(bool action3)
        {
            var spec = Spec(); spec.Action3Available = action3;
            spec.Flowers.Add(new Flower(0f, 3f, 0f, 30f, .4f, .6f, .8f));
            var sim = new LevelSimulation(spec);
            if (action3) { Feed(sim, ControlState.Both, .2f); Feed(sim, ControlState.Rest, Dt); }
            else Feed(sim, ControlState.Rest, .8f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Water));
            Assert.That(sim.ActiveForceChannel, Is.EqualTo(1));
            float x = sim.Flight.X, y = sim.Flight.Y;
            Feed(sim, ControlState.Up, .4f);
            Assert.That(sim.Flight.X, Is.EqualTo(x)); Assert.That(sim.Flight.Y, Is.EqualTo(y));
            Assert.That(sim.ForceProgress, Is.EqualTo(.5f).Within(.001f));
            Feed(sim, ControlState.Up, .4f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.FlowerWatered[0], Is.True);
            Assert.That(sim.ActiveForceChannel, Is.Zero);
        }

        [TestCase(DifficultyLevel.Normal, .35f)]
        [TestCase(DifficultyLevel.Gentle, .25f)]
        public void CapsuleSlowingIsSmoothAndItsMinimumDependsOnProfile(DifficultyLevel mode, float scale)
        {
            var spec = Spec(); spec.Difficulty = mode; spec.Profile = new DifficultyProfile("", "", 2f, .1f, 2f, .3f, .6f, .5f);
            spec.GripSpots.Add(new GripSpot(0f, 2.2f));
            var sim = new LevelSimulation(spec);
            sim.Step(Signal(ControlState.Rest), Dt);
            Assert.That(sim.ForwardSpeedScale, Is.LessThan(1f).And.GreaterThan(scale));
            Feed(sim, ControlState.Rest, 2f);
            Assert.That(sim.ForwardSpeedScale, Is.EqualTo(scale).Within(.001f));
        }

        [Test]
        public void PassingCapsuleCountsMissOnceWithoutWallCrackOrSeedPenalty()
        {
            var spec = Spec(); spec.GripSpots.Add(new GripSpot(4f, 2.2f)); var sink = new Sink();
            var sim = new LevelSimulation(spec, sink);
            while (sim.Flight.X < 7f) sim.Step(Signal(ControlState.Rest), Dt);
            Assert.That(sim.Result.CapsulesMissed, Is.EqualTo(1)); Assert.That(sim.GripMissed[0], Is.True);
            Assert.That(sim.IsCapsuleAvailable(0), Is.False); Assert.That(sim.NearGripIndex, Is.EqualTo(-1));
            Assert.That(sim.Result.CapsuleCracks, Is.Zero); Assert.That(sim.Result.WallBumps, Is.Zero);
            Assert.That(sim.Result.SeedsLost, Is.Zero); Assert.That(sim.Result.SeedsCollected, Is.Zero);
            Assert.That(sink.Events.FindAll(e => e.Type == GameEventType.CapsuleMissed).Count, Is.EqualTo(1));
        }

        [Test]
        public void MissedCapsulesAreStoredAndExportedWithoutCountingAsFatigueErrors()
        {
            var meta = new MetaService(); meta.StartSession("2026-11-09");
            meta.Emit(GameEvent.Of(GameEventType.LevelStarted, 0f, levelId: "station-probe"));
            meta.Emit(GameEvent.Of(GameEventType.CapsuleMissed, 1f, 0f, "station-probe"));
            meta.Emit(GameEvent.Of(GameEventType.LevelCompleted, 2f, levelId: "station-probe"));
            Assert.That(meta.LastResult.Record.CapsulesMissed, Is.EqualTo(1));
            Assert.That(meta.LastResult.Record.WallBumps, Is.Zero);
            Assert.That(meta.Fatigue.Current, Is.EqualTo(FatigueLevel.None));
            Assert.That(SessionExport.Create(meta.Progress, "2026-11-09").Sessions[0].CapsulesMissed, Is.EqualTo(1));
        }

        [Test]
        public void CatalogCapsulesHaveTwoSecondsOfFlatApproachAndClearanceFromOtherStations()
        {
            foreach (string id in LevelCatalog.Ids)
            {
                var spec = LevelCatalog.Create(id);
                foreach (var spot in spec.GripSpots)
                {
                    float start = spot.X - spot.Radius - spec.Profile.ForwardSpeed * 2f;
                    for (float x = start; x <= spot.X + spot.Radius + .79f; x += .1f)
                        Assert.That(spec.Route.CenterAt(x), Is.EqualTo(spot.Y + LevelSimulation.GripHoverOffset).Within(.001f), id);
                    foreach (var gate in spec.Sluices) Assert.That(Math.Abs(gate.X - spot.X), Is.GreaterThan(6f), id);
                }
            }
            var seed = LevelCatalog.Create("seed-hall");
            Assert.That(seed.Seeds, Is.Empty); Assert.That(seed.GripSpots.Count, Is.InRange(5, 6));
            var water = LevelCatalog.Create("water-channels");
            Assert.That(water.Sluices[0].Channel, Is.EqualTo(ControlState.Up));
            Assert.That(water.Sluices[1].Channel, Is.EqualTo(ControlState.Down));
            Assert.That(water.Sluices[2].Channel, Is.EqualTo(ControlState.Up));
        }
    }
}
