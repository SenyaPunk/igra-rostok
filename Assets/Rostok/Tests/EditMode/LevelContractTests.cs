using System;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    public sealed class LevelContractTests
    {
        static ProcessedSignal Signal(ControlState state) => new ProcessedSignal(
            .4f, .4f, state == ControlState.Up || state == ControlState.Both,
            state == ControlState.Down || state == ControlState.Both, state, .4f, .4f);
        static LevelSpec Spec(CoContractionMode mode = CoContractionMode.Stand, bool action3 = true)
            => new LevelSpec {
                Id = "probe", Title = "Проверка", Action3Available = action3, CoContraction = mode,
                Route = new FlightRoute(new[] { (0f, 3f), (50f, 3f) }),
                Profile = new DifficultyProfile("Проверка", "", 4f, 1f, 2f, .2f, .6f, .4f)
            };
        static void Feed(LevelSimulation simulation, ControlState state, float seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds / .02f); i++) simulation.Step(Signal(state), .02f);
        }

        [TestCase(CoContractionMode.First, ControlState.Rest, true)]
        [TestCase(CoContractionMode.Latest, ControlState.Up, false)]
        [TestCase(CoContractionMode.Latest, ControlState.Down, true)]
        public void MovementPolicyKeepsBothAsPhysicalMetric(CoContractionMode mode, ControlState preceding, bool rises)
        {
            var simulation = new LevelSimulation(Spec(mode));
            Feed(simulation, preceding, .1f);
            float before = simulation.Flight.Y;
            Feed(simulation, ControlState.Both, .3f);
            Assert.That(simulation.Flight.X, Is.GreaterThan(.2f));
            Assert.That(simulation.Flight.Y, rises ? Is.GreaterThan(before) : Is.LessThan(before));
            Assert.That(simulation.Result.BothSeconds, Is.EqualTo(.3f).Within(.001f));
            Assert.That(simulation.Result.Channel1Seconds, Is.EqualTo(preceding == ControlState.Up ? .1f : 0f).Within(.001f));
            Assert.That(simulation.Result.AccidentalCoActivations, Is.Zero);
        }

        [TestCase(CoContractionMode.First)]
        [TestCase(CoContractionMode.Latest)]
        public void MovingModesKeepBothPauseOutsidePrecisionStations(CoContractionMode mode)
        {
            var simulation = new LevelSimulation(Spec(mode));
            Feed(simulation, ControlState.Both, 2.2f);
            Assert.That(simulation.IsPaused, Is.True);
            Assert.That(simulation.Flight.X, Is.GreaterThan(0f));
        }

        [TestCase(false, CoContractionMode.Stand)]
        [TestCase(true, CoContractionMode.First)]
        [TestCase(true, CoContractionMode.Latest)]
        public void HoverModesUseAutomaticWateringAndNeutralFinalCommand(bool action3, CoContractionMode mode)
        {
            var spec = Spec(mode, action3);
            spec.Flowers.Add(new Flower(0f, 3f, 0f, 10f, .2f, .6f, .4f));
            spec.FinalCommands.Add(new TimedCommand(ControlState.Both, .2f, .6f, .3f));
            var simulation = new LevelSimulation(spec);
            Feed(simulation, ControlState.Rest, .8f);
            Feed(simulation, ControlState.Up, .4f);
            Assert.That(simulation.FlowerWatered[0], Is.True);
            Assert.That(simulation.CurrentCommandChannel, Is.EqualTo(ControlState.Rest));
            Assert.That(simulation.CurrentCommandHoldSeconds, Is.EqualTo(.8f));
        }
    }
}
