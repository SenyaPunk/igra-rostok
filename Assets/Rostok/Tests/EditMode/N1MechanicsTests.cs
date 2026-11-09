using System;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    /// <summary>Regression coverage for the phone playtest: precision and the final flower.</summary>
    public sealed class N1MechanicsTests
    {
        const float Dt = .01f;
        static LevelSpec Spec(float speed = .1f, float halfHeight = 2f) => new LevelSpec
        {
            Id = "n1-probe", Title = "Проверка", Difficulty = DifficultyLevel.Normal,
            Route = new FlightRoute(new[] { (0f, 3f), (40f, 3f) }),
            Profile = new DifficultyProfile("Проверка", "", halfHeight, speed, 2f, .3f, .6f, .4f)
        };
        static ProcessedSignal Signal(ControlState state, float force = .45f)
        {
            bool up = state == ControlState.Up || state == ControlState.Both;
            bool down = state == ControlState.Down || state == ControlState.Both;
            return new ProcessedSignal(up ? force : 0f, down ? force : 0f, up, down, state,
                up ? force : 0f, down ? force : 0f);
        }
        static void Feed(LevelSimulation sim, ControlState state, float seconds, float force = .45f)
            => Feed(sim, Signal(state, force), seconds);
        static void Feed(LevelSimulation sim, ProcessedSignal signal, float seconds)
        {
            int count = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < count; i++) sim.Step(signal, Dt);
        }
        static LevelSimulation Gate(float hold = 1f)
        {
            var spec = Spec(); spec.Sluices.Add(new Sluice(.55f, .42f, .48f, hold, ControlState.Up));
            return new LevelSimulation(spec);
        }
        static LevelSimulation Finale(bool action3 = true, CoContractionMode mode = CoContractionMode.Stand)
        {
            var spec = Spec(); spec.Action3Available = action3; spec.CoContraction = mode;
            spec.Flowers.Add(new Flower(0f, 3f, 0f, .1f, .3f, .6f, 2.4f));
            spec.FinalFlowerIndex = 0; spec.FinaleHoldSeconds = 2.4f;
            return new LevelSimulation(spec);
        }

        [TestCase(.5f)]
        [TestCase(2f)]
        public void GateUsesTheNormalizedPrecisionValueAfterCalibrationAndSensitivity(float sensitivity)
        {
            var settings = new ChannelSettings {
                Threshold1 = .4f, Threshold2 = .23f, Hysteresis = .04f,
                DeadZone1 = .08f, DeadZone2 = .02f, Sensitivity = sensitivity,
                SmoothingSeconds = 0f, MinActivationSeconds = 0f
            };
            var processor = new SignalProcessor(settings);
            float off = settings.Threshold1 - settings.Hysteresis;
            float amplitude = off + .45f / sensitivity * (1f - off);
            var signal = processor.Step(new SignalFrame(amplitude, 0f), Dt);
            Assert.That(signal.Intensity1, Is.EqualTo(.45f).Within(.0001f));
            Assert.That(signal.Smoothed1, Is.Not.InRange(.42f, .48f), "This reproduces the old amplitude/force mismatch.");
            var sim = Gate(.4f);
            Feed(sim, signal, .2f);
            Assert.That(sim.ActiveGateIndex, Is.EqualTo(0));
            Assert.That(sim.GateBandMin, Is.EqualTo(.42f));
            Assert.That(sim.GateBandMax, Is.EqualTo(.48f));
            Assert.That(sim.GateHoldProgress, Is.EqualTo(.5f).Within(.001f));
            Feed(sim, signal, .2f);
            Assert.That(sim.SluiceOpen[0], Is.True);
        }

        [Test]
        public void GateShortExcursionPreservesProgressWithoutCountingTimeOutsideTheBand()
        {
            var sim = Gate();
            Feed(sim, ControlState.Up, .6f);
            Feed(sim, ControlState.Up, .14f, .9f);
            Assert.That(sim.GateHoldProgress, Is.EqualTo(.6f).Within(.001f));
            Assert.That(sim.GateFirstTry(0), Is.True);
            Feed(sim, ControlState.Up, .39f);
            Assert.That(sim.SluiceOpen[0], Is.False);
            Feed(sim, ControlState.Up, .01f);
            Assert.That(sim.SluiceOpen[0], Is.True);
            Assert.That(sim.Result.GatesFirstTry, Is.EqualTo(1));
        }

        [Test]
        public void GateExcursionAtTheGraceBoundaryResetsProgressAndFirstTry()
        {
            var sim = Gate();
            Feed(sim, ControlState.Up, .6f);
            Feed(sim, ControlState.Up, .15f, .9f);
            Assert.That(sim.GateHoldProgress, Is.Zero);
            Assert.That(sim.GateFirstTry(0), Is.False);
            Feed(sim, ControlState.Up, 1f);
            Assert.That(sim.SluiceOpen[0], Is.True);
            Assert.That(sim.Result.GatesFirstTry, Is.Zero);
        }

        [Test]
        public void GateGraceMeasuresConsecutiveExcursionsAndCannotOpenOnTheWrongChannel()
        {
            var sim = Gate();
            Feed(sim, ControlState.Up, .4f);
            Feed(sim, ControlState.Down, .1f);
            Feed(sim, ControlState.Up, .1f);
            Feed(sim, ControlState.Down, .1f);
            Assert.That(sim.GateHoldProgress, Is.EqualTo(.5f).Within(.001f));
            Feed(sim, ControlState.Down, .05f);
            Assert.That(sim.GateHoldProgress, Is.Zero);
            Assert.That(sim.SluiceOpen[0], Is.False);
        }

        [Test]
        public void GateGraceAlsoResetsWhenAFrameIsSplitIntoPhysicsSlices()
        {
            var sim = Gate(); Feed(sim, ControlState.Up, .4f);
            sim.Step(Signal(ControlState.Up, .9f), .2f);
            Assert.That(sim.GateHoldProgress, Is.Zero);
            Assert.That(sim.GateFirstTry(0), Is.False);
        }

        [Test]
        public void DifficultyRecreatesBandsInTheSamePrecisionUnits()
        {
            var gentle = LevelCatalog.Create("water-channels", DifficultyLevel.Gentle, .5f);
            var precise = LevelCatalog.Create("water-channels", DifficultyLevel.Precise, .5f);
            Assert.That(gentle.Sluices[0].Max - gentle.Sluices[0].Min,
                Is.GreaterThan(precise.Sluices[0].Max - precise.Sluices[0].Min));
            foreach (var spec in new[] { gentle, precise })
            {
                var sim = new LevelSimulation(spec);
                sim.Flight.Teleport(spec.Sluices[0].X - .55f, spec.Route.CenterAt(spec.Sluices[0].X));
                Feed(sim, spec.Sluices[0].Channel, .01f, (spec.Sluices[0].Min + spec.Sluices[0].Max) * .5f);
                Assert.That(sim.GateBandMin, Is.EqualTo(spec.Sluices[0].Min));
                Assert.That(sim.GateBandMax, Is.EqualTo(spec.Sluices[0].Max));
            }
        }

        [Test]
        public void FinalFlowerCannotBePassedAboveItsWateringReach()
        {
            var sim = Finale();
            sim.Flight.Teleport(0f, 4.3f);
            Feed(sim, ControlState.Rest, .02f);
            Assert.That(sim.FinaleStarted, Is.False);
            Feed(sim, ControlState.Both, .2f); Feed(sim, ControlState.Rest, .01f);
            Assert.That(sim.FinaleStarted, Is.True);
            Assert.That(sim.Flight.Y - sim.Spec.Flowers[0].Y, Is.InRange(.5f, .85f));
            Feed(sim, ControlState.Up, 2.4f);
            Assert.That(sim.Finished, Is.True);
        }

        [TestCase(true, CoContractionMode.Stand)]
        [TestCase(false, CoContractionMode.Stand)]
        [TestCase(true, CoContractionMode.First)]
        [TestCase(true, CoContractionMode.Latest)]
        public void FinalFlowerWaitsForSharedModeEntryThenFirstChannelWatering(bool action3, CoContractionMode mode)
        {
            var sim = Finale(action3, mode); int completions = 0;
            sim.FinaleCompleted += () => completions++;
            Feed(sim, ControlState.Rest, .2f);
            Assert.That(sim.FinaleStarted, Is.False);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            float waitingX = sim.Flight.X, waitingY = sim.Flight.Y;
            Feed(sim, ControlState.Up, 1f);
            Assert.That(sim.FinaleStarted, Is.False, "Force cannot start the final watering before the mode command.");
            Assert.That(sim.FinaleProgress, Is.Zero);
            Assert.That(sim.Flight.X, Is.EqualTo(waitingX)); Assert.That(sim.Flight.Y, Is.EqualTo(waitingY));
            if (sim.UsesHoverGrip) Feed(sim, ControlState.Rest, .8f);
            else { Feed(sim, ControlState.Both, .2f); Feed(sim, ControlState.Rest, .01f); }
            Assert.That(sim.FinaleStarted, Is.True);
            Assert.That(sim.Mode, Is.EqualTo(LevelMode.Watering));
            Assert.That(sim.Flight.X, Is.Zero);
            Feed(sim, ControlState.Down, .5f);
            Assert.That(sim.FinaleProgress, Is.Zero);
            Feed(sim, ControlState.Up, .5f, .9f);
            Assert.That(sim.FinaleProgress, Is.Zero);
            Feed(sim, ControlState.Up, 1.2f);
            Assert.That(sim.FinaleProgress, Is.EqualTo(.5f).Within(.01f));
            Assert.That(sim.Flight.X, Is.Zero);
            Assert.That(sim.Flight.Y, Is.EqualTo(3.8f).Within(.001f));
            Assert.That(sim.Finished, Is.False);
            Assert.That(completions, Is.Zero);
            Feed(sim, ControlState.Up, 1.2f);
            Assert.That(sim.FinaleProgress, Is.EqualTo(1f).Within(.0001f));
            Assert.That(sim.Finished, Is.True);
            Assert.That(sim.FlowerWatered[0], Is.True);
            Assert.That(completions, Is.EqualTo(1));
            Feed(sim, ControlState.Rest, 1f);
            Assert.That(completions, Is.EqualTo(1));
            Assert.That(sim.Result.FlowersMissed, Is.Zero, "The final flower cannot expire before the player finishes watering.");
        }
    }
}
