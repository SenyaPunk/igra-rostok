using System;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    /// <summary>Маршруты целиком: автопилот подаёт сигналы, не меняя состояние симуляции.</summary>
    public sealed class LevelPlaythroughTests
    {
        const float Dt = .02f;

        [TestCase("seed-hall")]
        [TestCase("water-channels")]
        [TestCase("greenhouse-heart")]
        public void NormalCatalogRoute_CanFinishFromSignals(string id)
        {
            var sim = Play(LevelCatalog.Create(id, DifficultyLevel.Normal, .5f));
            TestContext.Progress.WriteLine($"{id}: time={sim.Time:0.00}s seeds={sim.Result.SeedsCollected}/{sim.Result.SeedsTotal} gripped={sim.Result.SeedsGripped} gates={sim.Result.GatesOpened} flowers={sim.Result.FlowersWatered} accidental={sim.Result.AccidentalCoActivations} walls={sim.Result.WallBumps} wet={sim.Result.WetHits}");
            Assert.That(sim.Finished, Is.True, $"{id}: stopped at {sim.Flight.X:0.00}, t={sim.Time:0.00}, mode={sim.CurrentMode}");
            Assert.That(sim.Time, Is.InRange(70f, 90f));
            Assert.That(sim.Result.GatesOpened, Is.EqualTo(sim.Spec.Sluices.Count));
            Assert.That(sim.Result.FlowersWatered, Is.EqualTo(sim.Spec.Flowers.Count));
            Assert.That(sim.Result.CommandsCompleted, Is.EqualTo(sim.Spec.FinalCommands.Count));
            Assert.That(sim.Result.SeedsGripped, Is.EqualTo(sim.Spec.GripSpots.Count));
            Assert.That(sim.Result.CapsuleCracks, Is.Zero);
            Assert.That(sim.Result.AccidentalCoActivations, Is.Zero);
            Assert.That(sim.IsPaused, Is.False);
        }

        [Test]
        public void Heart_PerfectWateringAndFinale_AreRepeatable()
        {
            var first = Play(LevelCatalog.Create("greenhouse-heart", DifficultyLevel.Normal, .5f));
            var second = Play(LevelCatalog.Create("greenhouse-heart", DifficultyLevel.Normal, .5f));
            Assert.That(first.Result.FlowersWatered, Is.EqualTo(4));
            Assert.That(first.Result.WateringAccuracy, Is.EqualTo(1f).Within(.0001f));
            Assert.That(first.FinaleProgress, Is.EqualTo(1f).Within(.00001f));
            Assert.That(first.FinaleStarted, Is.True);
            Assert.That(first.Result.CommandsCompleted, Is.Zero);
            Assert.That(first.Time, Is.EqualTo(second.Time));
            Assert.That(first.Flight.X, Is.EqualTo(second.Flight.X));
            Assert.That(first.Result.Stars, Is.EqualTo(second.Result.Stars));
        }

        [TestCase(DifficultyLevel.Gentle, true)]
        [TestCase(DifficultyLevel.Normal, true)]
        [TestCase(DifficultyLevel.Precise, true)]
        [TestCase(DifficultyLevel.Gentle, false)]
        [TestCase(DifficultyLevel.Normal, false)]
        [TestCase(DifficultyLevel.Precise, false)]
        public void AllRoutes_FinishAndBalanceBothChannels(DifficultyLevel difficulty, bool action3Available)
        {
            foreach (string id in LevelCatalog.Ids)
            {
                var sim = Play(LevelCatalog.Create(id, difficulty, .5f, action3Available));
                var result = sim.Result;
                TestContext.Progress.WriteLine($"BALANCE,{difficulty},{action3Available},{id},time={result.Time:0.00},channel1={result.Channel1Seconds:0.00},channel2={result.Channel2Seconds:0.00},both={result.BothSeconds:0.00},rest={result.RestSeconds:0.00},fraction1={result.Channel1Fraction:0.0000}");
                Assert.That(sim.Finished, Is.True, $"{id}: x={sim.Flight.X:0.00}, mode={sim.CurrentMode}");
                Assert.That(result.Channel1Fraction, Is.InRange(.35f, .65f), id);
                Assert.That(result.FlowersWatered, Is.EqualTo(sim.Spec.Flowers.Count), id);
                Assert.That(result.GatesOpened, Is.EqualTo(sim.Spec.Sluices.Count), id);
                Assert.That(result.CommandsCompleted, Is.EqualTo(sim.Spec.FinalCommands.Count), id);
                Assert.That(result.SeedsGripped, Is.EqualTo(sim.Spec.GripSpots.Count), id);
                Assert.That(result.Channel1Seconds + result.Channel2Seconds + result.BothSeconds + result.RestSeconds, Is.EqualTo(result.Time).Within(.1f), id);
                if (!action3Available) Assert.That(result.BothSeconds, Is.Zero, id);
            }
        }

        [TestCase(CoContractionMode.First)]
        [TestCase(CoContractionMode.Latest)]
        public void MovingCoContractionModes_FinishWithHoverEntry(CoContractionMode mode)
        {
            foreach (string id in LevelCatalog.Ids)
            {
                var spec = LevelCatalog.Create(id, DifficultyLevel.Normal, .5f, true, coContraction: mode);
                var sim = Play(spec);
                TestContext.Progress.WriteLine($"HOVER,{mode},{id},time={sim.Time:0.00}");
                Assert.That(sim.Finished, Is.True, id);
                Assert.That(sim.Time, Is.InRange(70f, 90f), id);
                Assert.That(sim.Result.SeedsGripped, Is.EqualTo(spec.GripSpots.Count), id);
                Assert.That(sim.Result.FlowersWatered, Is.EqualTo(spec.Flowers.Count), id);
                Assert.That(sim.Result.GatesOpened, Is.EqualTo(spec.Sluices.Count), id);
                Assert.That(sim.Result.BothSeconds, Is.Zero, id);
                Assert.That(sim.IsPaused, Is.False, id);
            }
        }

        [TestCase(.5f, true)]
        [TestCase(.8f, true)]
        [TestCase(.5f, false)]
        [TestCase(.8f, false)]
        public void SeedHallAllowsHumanReactionBeforeEveryGrip(float reactionSeconds, bool action3Available)
        {
            var sim = Play(LevelCatalog.Create("seed-hall", DifficultyLevel.Normal, .5f, action3Available), reactionSeconds);
            TestContext.Progress.WriteLine($"REACTION,{reactionSeconds:0.0},{action3Available},time={sim.Time:0.00},taken={sim.Result.SeedsGripped},missed={sim.Result.CapsulesMissed}");
            Assert.That(sim.Finished, Is.True);
            Assert.That(sim.Time, Is.InRange(70f, 90f));
            Assert.That(sim.Result.SeedsGripped, Is.EqualTo(5));
            Assert.That(sim.Result.CapsulesMissed, Is.Zero);
            Assert.That(sim.Result.WallBumps, Is.Zero);
        }

        public static LevelSimulation Play(LevelSpec spec, float reactionDelay = 0f)
        {
            var sim = new LevelSimulation(spec);
            int bothFrames = 0, watering = -1, frames = 0;
            bool releasePending = false;
            float reactionSeconds = 0f; int reactionGrip = -1;
            while (!sim.Finished && !sim.IsPaused && sim.Time < 180f && frames++ < 9020)
            {
                int nextFlower = 0;
                while (nextFlower < spec.Flowers.Count && sim.FlowerWatered[nextFlower]) nextFlower++;
                ProcessedSignal signal;
                if (bothFrames > 0) { bothFrames--; signal = Signal(ControlState.Both); }
                else if (releasePending) { releasePending = false; signal = Signal(ControlState.Rest); }
                else if (sim.FinaleStarted && !sim.FlowerWatered[spec.FinalFlowerIndex])
                {
                    var target = spec.Flowers[spec.FinalFlowerIndex];
                    signal = Signal(ControlState.Up, (target.Min + target.Max) * .5f);
                }
                else if (sim.CurrentMode == RostokMode.Grip)
                    signal = Signal(ControlState.Down, (sim.GripBandMin + sim.GripBandMax) * .5f);
                else if (sim.CurrentMode == RostokMode.Water)
                {
                    if (sim.NearbyFlowerIndex >= 0) watering = sim.NearbyFlowerIndex;
                    if (watering >= 0 && sim.FlowerWatered[watering])
                    {
                        if (spec.UsesHoverGrip) signal = Signal(ControlState.Rest);
                        else { bothFrames = 12; releasePending = true; signal = Signal(ControlState.Both); }
                    }
                    else if (watering >= 0)
                    {
                        var target = spec.Flowers[watering];
                        signal = sim.Time < target.OpenFrom ? Signal(ControlState.Rest) :
                            Signal(ControlState.Up, (target.Min + target.Max) * .5f);
                    }
                    else signal = Signal(ControlState.Rest);
                }
                else if (sim.NearGripIndex >= 0)
                {
                    if (reactionGrip != sim.NearGripIndex) { reactionGrip = sim.NearGripIndex; reactionSeconds = 0f; }
                    if (reactionSeconds + .00001f < reactionDelay)
                    {
                        reactionSeconds += Dt;
                        // Keep flying as before seeing the capsule; do not begin hover entry during the reaction delay.
                        signal = Signal(ControlState.Down, 0f);
                    }
                    else if (spec.UsesHoverGrip) signal = Signal(ControlState.Rest);
                    else { bothFrames = 12; releasePending = true; signal = Signal(ControlState.Both); }
                }
                else if (nextFlower < spec.Flowers.Count &&
                    Math.Abs(sim.Flight.X - spec.Flowers[nextFlower].X) <= 1f && Math.Abs(sim.Flight.Y - spec.Flowers[nextFlower].Y) < .65f)
                {
                    watering = nextFlower;
                    if (spec.UsesHoverGrip) signal = Signal(ControlState.Rest);
                    else { bothFrames = 12; releasePending = true; signal = Signal(ControlState.Both); }
                }
                else if (sim.NearbySluiceIndex >= 0)
                {
                    var gate = spec.Sluices[sim.NearbySluiceIndex];
                    signal = Signal(gate.Channel, (gate.Min + gate.Max) * .5f);
                }
                else if (spec.FinalCommands.Count > 0 && sim.Flight.X >= spec.FinishX - 1.5f && sim.CurrentCommandIndex < spec.FinalCommands.Count)
                {
                    var command = spec.FinalCommands[sim.CurrentCommandIndex];
                    signal = Signal(sim.CurrentCommandChannel, (command.Min + command.Max) * .5f);
                }
                else signal = TrackRoute(sim, nextFlower);
                sim.Step(signal, Dt);
            }
            return sim;
        }

        static ProcessedSignal TrackRoute(LevelSimulation sim, int nextFlower)
        {
            var spec = sim.Spec;
            float x = sim.Flight.X;
            float ahead = Math.Min(spec.FinishX, x + spec.Profile.ForwardSpeed * Dt);
            float desired = spec.Route.CenterAt(ahead);
            for (int i = 0; i < spec.GripSpots.Count; i++)
                if (!sim.GripTaken[i] && spec.GripSpots[i].X >= x && spec.GripSpots[i].X - x < 2.5f)
                { desired = spec.GripSpots[i].Y + .8f; break; }
            if (nextFlower < spec.Flowers.Count && spec.Flowers[nextFlower].X - x < 2.5f)
                desired = spec.Flowers[nextFlower].Y;
            float allowed = spec.Profile.CorridorHalfHeight - FlightModel.RobotRadius;
            float center = spec.Route.CenterAt(ahead);
            desired = Math.Max(center - allowed * .9f, Math.Min(center + allowed * .9f, desired));
            float force = 0f;
            foreach (var current in spec.Currents)
                if (x >= current.StartX && x <= current.EndX) force += current.Drift;
            float velocity = (desired - sim.Flight.Y) / Dt - force;
            if (Math.Abs(velocity) < .001f) return Signal(ControlState.Rest);
            return Signal(velocity > 0f ? ControlState.Up : ControlState.Down,
                Math.Min(1f, Math.Abs(velocity) / spec.Profile.VerticalSpeed));
        }

        static ProcessedSignal Signal(ControlState state, float intensity = .5f)
        {
            bool up = state == ControlState.Up || state == ControlState.Both;
            bool down = state == ControlState.Down || state == ControlState.Both;
            return new ProcessedSignal(up ? intensity : 0f, down ? intensity : 0f, up, down, state,
                up ? intensity : 0f, down ? intensity : 0f);
        }
    }
}
