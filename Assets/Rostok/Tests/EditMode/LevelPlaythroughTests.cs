using System;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    /// <summary>Реальные маршруты целиком: без Teleport и прямой записи состояния механик.</summary>
    public sealed class LevelPlaythroughTests
    {
        const float Dt = 0.02f;

        [TestCase("seed-hall")]
        [TestCase("water-channels")]
        [TestCase("greenhouse-heart")]
        public void NormalCatalogRoute_CanFinishFromSignals(string id)
        {
            var sim = Play(LevelCatalog.Create(id, DifficultyLevel.Normal, 0.5f));
            TestContext.Progress.WriteLine($"{id}: time={sim.Time:0.00}s seeds={sim.Result.SeedsCollected}/{sim.Result.SeedsTotal} gates={sim.Result.GatesOpened} flowers={sim.Result.FlowersWatered} commands={sim.Result.CommandsCompleted} accidental={sim.Result.AccidentalCoActivations} intentional={sim.Result.IntentionalCoActivations} walls={sim.Result.WallBumps} wet={sim.Result.WetHits}");
            Assert.That(sim.Finished, Is.True, $"{id}: stopped at {sim.Flight.X:0.00}, t={sim.Time:0.00}");
            Assert.That(sim.Time, Is.InRange(120f, 240f));
            Assert.That(sim.Result.GatesOpened, Is.EqualTo(sim.Spec.Sluices.Count));
            Assert.That(sim.Result.FlowersWatered, Is.EqualTo(sim.Spec.Flowers.Count));
            Assert.That(sim.Result.CommandsCompleted, Is.EqualTo(sim.Spec.FinalCommands.Count));
            Assert.That(sim.Result.AccidentalCoActivations, Is.Zero);
            Assert.That(sim.Result.IntentionalCoActivations, Is.GreaterThanOrEqualTo(sim.Spec.Anchors.Count));
            Assert.That(sim.IsPaused, Is.False);
        }

        [Test]
        public void Heart_PerfectWateringAndFinalCommands_AreRepeatable()
        {
            var first = Play(LevelCatalog.Create("greenhouse-heart", DifficultyLevel.Normal, 0.5f));
            var second = Play(LevelCatalog.Create("greenhouse-heart", DifficultyLevel.Normal, 0.5f));
            Assert.That(first.Result.FlowersWatered, Is.EqualTo(6));
            Assert.That(first.Result.WateringAccuracy, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(first.Result.CommandsCompleted, Is.EqualTo(8));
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
                Assert.That(sim.Finished, Is.True, id);
                Assert.That(result.Channel1Fraction, Is.InRange(.35f,.65f), id);
                Assert.That(result.FlowersWatered, Is.EqualTo(sim.Spec.Flowers.Count), id);
                Assert.That(result.GatesOpened, Is.EqualTo(sim.Spec.Sluices.Count), id);
                Assert.That(result.CommandsCompleted, Is.EqualTo(sim.Spec.FinalCommands.Count), id);
                Assert.That(result.AnchorsGrabbed, Is.GreaterThanOrEqualTo(sim.Spec.Anchors.Count), id);
                Assert.That(result.Channel1Seconds + result.Channel2Seconds + result.BothSeconds + result.RestSeconds, Is.EqualTo(result.Time).Within(.1f), id);
                if (!action3Available) Assert.That(result.BothSeconds, Is.Zero, id);
            }
        }

        public static LevelSimulation Play(LevelSpec spec)
        {
            var sim = new LevelSimulation(spec);
            var anchorsUsed = new bool[spec.Anchors.Count];
            int heldAnchor = -1, flower = 0, flowerStage = 0;
            float gestureTime = 0f, anchorTime = 0f;
            int frames = 0;
            while (!sim.Finished && !sim.IsPaused && sim.Time < 240f && frames++ < 12020)
            {
                if (!spec.Action3Available) while (flower < spec.Flowers.Count && sim.FlowerWatered[flower]) flower++;
                ProcessedSignal signal;
                if (heldAnchor >= 0)
                {
                    anchorTime += Dt;
                    if (anchorTime < (spec.Action3Available ? 0.72f : 1.2f)) signal = Signal(spec.Action3Available ? ControlState.Both : ControlState.Rest);
                    else { heldAnchor = -1; signal = Signal(spec.Action3Available ? ControlState.Rest : ControlState.Up); }
                }
                else if (TryAnchor(sim, anchorsUsed, out heldAnchor))
                {
                    anchorTime = Dt;
                    anchorsUsed[heldAnchor] = true;
                    signal = Signal(spec.Action3Available ? ControlState.Both : ControlState.Rest);
                }
                else if (sim.NearbySluiceIndex >= 0)
                {
                    var gate = spec.Sluices[sim.NearbySluiceIndex];
                    signal = Signal(gate.Channel, (gate.Min + gate.Max) * 0.5f);
                }
                else if (spec.FinalCommands.Count > 0 && sim.Flight.X >= spec.FinishX - 1.5f && sim.CurrentCommandIndex < spec.FinalCommands.Count)
                {
                    var command = spec.FinalCommands[sim.CurrentCommandIndex];
                    signal = Signal(sim.CurrentCommandChannel, (command.Min + command.Max) * 0.5f);
                }
                else if (!spec.Action3Available && sim.Mode == LevelMode.Watering && sim.NearbyFlowerIndex >= 0)
                { var target = spec.Flowers[sim.NearbyFlowerIndex]; signal = Signal(ControlState.Up, (target.Min + target.Max) * .5f); }
                else if (spec.Action3Available && flower < spec.Flowers.Count && (flowerStage > 0 ||
                    Math.Abs(sim.Flight.X - spec.Flowers[flower].X) <= 1f && Math.Abs(sim.Flight.Y - spec.Flowers[flower].Y) < 0.65f))
                {
                    var target = spec.Flowers[flower];
                    if (flowerStage == 0) { flowerStage = 1; gestureTime = 0f; }
                    if (flowerStage == 1 || flowerStage == 3)
                    {
                        gestureTime += Dt;
                        if (gestureTime < 0.26f) signal = Signal(ControlState.Both);
                        else
                        {
                            signal = Signal(ControlState.Rest);
                            if (flowerStage == 1) flowerStage = 2;
                            else { flowerStage = 0; flower++; }
                        }
                    }
                    else if (sim.FlowerWatered[flower])
                    {
                        flowerStage = 3; gestureTime = Dt;
                        signal = Signal(ControlState.Both);
                    }
                    else if (sim.Time < target.OpenFrom) signal = Signal(ControlState.Rest);
                    else signal = Signal(ControlState.Up, (target.Min + target.Max) * 0.5f);
                }
                else signal = TrackRoute(sim, flower);
                sim.Step(signal, Dt);
            }
            return sim;
        }

        static bool TryAnchor(LevelSimulation sim, bool[] used, out int index)
        {
            for (int i = 0; i < sim.Spec.Anchors.Count; i++)
            {
                var anchor = sim.Spec.Anchors[i];
                float dx = sim.Flight.X - anchor.X, dy = sim.Flight.Y - anchor.Y;
                if (!used[i] && dx * dx + dy * dy < anchor.Radius * anchor.Radius)
                { index = i; return true; }
            }
            index = -1;
            return false;
        }

        static ProcessedSignal TrackRoute(LevelSimulation sim, int nextFlower)
        {
            var spec = sim.Spec;
            float x = sim.Flight.X;
            float ahead = Math.Min(spec.FinishX, x + spec.Profile.ForwardSpeed * Dt);
            float desired = spec.Route.CenterAt(ahead);
            if (nextFlower < spec.Flowers.Count && spec.Flowers[nextFlower].X - x < 2.5f)
                desired = spec.Flowers[nextFlower].Y;
            float force = 0f;
            foreach (var gust in spec.Gusts)
                if (x >= gust.StartX && x <= gust.EndX) force += gust.VelocityAt(sim.Time + Dt);
            foreach (var current in spec.Currents)
                if (x >= current.StartX && x <= current.EndX) force += current.Drift;
            float velocity = (desired - sim.Flight.Y) / Dt - force;
            if (Math.Abs(velocity) < 0.001f) return Signal(ControlState.Rest);
            return Signal(velocity > 0f ? ControlState.Up : ControlState.Down,
                Math.Min(1f, Math.Abs(velocity) / spec.Profile.VerticalSpeed));
        }

        static ProcessedSignal Signal(ControlState state, float intensity = 0.5f)
        {
            bool up = state == ControlState.Up || state == ControlState.Both;
            bool down = state == ControlState.Down || state == ControlState.Both;
            return new ProcessedSignal(up ? intensity : 0f, down ? intensity : 0f, up, down, state,
                up ? intensity : 0f, down ? intensity : 0f);
        }
    }
}
