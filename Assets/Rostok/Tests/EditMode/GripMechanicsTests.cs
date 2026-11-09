using System;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    /// <summary>Seed capsule grip is evaluated by the same processed channel force as the room gauges.</summary>
    public sealed class GripMechanicsTests
    {
        const float Dt = .01f;

        static LevelSpec Spec(bool action3 = true, CoContractionMode co = CoContractionMode.Stand)
        {
            var spec = new LevelSpec {
                Id = "grip-probe", Title = "Проверка", Difficulty = DifficultyLevel.Normal,
                Route = new FlightRoute(new[] { (0f, 3f), (30f, 3f) }),
                Profile = new DifficultyProfile("Проверка", "", 2f, .1f, 2f, .3f, .6f, .4f),
                Action3Available = action3, CoContraction = co,
                GripBandMin = .4f, GripBandMax = .65f, GripHoldSeconds = .8f
            };
            spec.GripSpots.Add(new GripSpot(0f, 3f));
            return spec;
        }

        static ProcessedSignal Signal(ControlState state, float force = .5f)
        {
            bool up = state == ControlState.Up || state == ControlState.Both;
            bool down = state == ControlState.Down || state == ControlState.Both;
            return new ProcessedSignal(up ? force : 0f, down ? force : 0f, up, down, state,
                up ? force : 0f, down ? force : 0f);
        }

        static void Feed(LevelSimulation sim, ProcessedSignal signal, float seconds)
        {
            int count = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < count; i++) sim.Step(signal, Dt);
        }
        static void Feed(LevelSimulation sim, ControlState state, float seconds, float force = .5f)
            => Feed(sim, Signal(state, force), seconds);
        static void Toggle(LevelSimulation sim, float seconds = .2f)
        { Feed(sim, ControlState.Both, seconds, .9f); Feed(sim, ControlState.Rest, Dt); }
        static LevelSimulation Enter()
        {
            var sim = new LevelSimulation(Spec());
            Toggle(sim);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            return sim;
        }

        [Test]
        public void CapsuleCannotBeCollectedByFlyingThroughIt()
        {
            var sim = new LevelSimulation(Spec());
            Feed(sim, ControlState.Rest, .5f);
            Assert.That(sim.NearGripIndex, Is.EqualTo(0));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
            Assert.That(sim.Result.SeedsTotal, Is.EqualTo(1));
        }

        [TestCase(.15f)]
        [TestCase(1f)]
        public void ShortAction3EntersGripOnlyOnRelease(float seconds)
        {
            var sim = new LevelSimulation(Spec());
            Feed(sim, ControlState.Both, seconds, .9f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.PauseProgress, Is.Zero);
            Feed(sim, ControlState.Rest, Dt);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Assert.That(sim.IsPaused, Is.False);
        }

        [TestCase(.14f)]
        [TestCase(1.01f)]
        [TestCase(1.99f)]
        public void Action3OutsideShortWindowDoesNotSwitchMode(float seconds)
        {
            var sim = new LevelSimulation(Spec());
            Toggle(sim, seconds);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
            Assert.That(sim.IsPaused, Is.False);
        }

        [Test]
        public void PauseRingStartsAfterOneSecondAndLongHoldNeverBecomesGrip()
        {
            var sim = new LevelSimulation(Spec());
            Feed(sim, ControlState.Both, 1f, .9f);
            Assert.That(sim.PauseProgress, Is.Zero);
            Feed(sim, ControlState.Both, .5f, .9f);
            Assert.That(sim.PauseProgress, Is.EqualTo(.5f).Within(.015f));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Feed(sim, ControlState.Both, .5f, .9f);
            Assert.That(sim.IsPaused, Is.True);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            sim.Resume();
            Feed(sim, ControlState.Rest, Dt);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
        }

        [TestCase(.4f)]
        [TestCase(.525f)]
        [TestCase(.65f)]
        public void SecondChannelInBandTakesSeedAndReturnsToFlightExactlyOnce(float force)
        {
            var sim = Enter(); int successes = 0, index = -1;
            sim.SeedGripped += i => { successes++; index = i; };
            Feed(sim, ControlState.Down, .79f, force);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
            Feed(sim, ControlState.Down, .01f, force);
            Assert.That(successes, Is.EqualTo(1));
            Assert.That(index, Is.Zero);
            Assert.That(sim.GripTaken[0], Is.True);
            Assert.That(sim.IsCapsuleAvailable(0), Is.False);
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Toggle(sim);
            Feed(sim, ControlState.Down, 1f, force);
            Assert.That(successes, Is.EqualTo(1));
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
        }

        [Test]
        public void GripBandAndForceExposeTheSameNormalizedSecondChannelUnits()
        {
            var sim = Enter();
            Feed(sim, ControlState.Down, .2f, .57f);
            Assert.That(sim.GripBandMin, Is.EqualTo(.4f));
            Assert.That(sim.GripBandMax, Is.EqualTo(.65f));
            Assert.That(sim.GripForce, Is.EqualTo(.57f).Within(.0001f));
            Assert.That(sim.GripProgress, Is.EqualTo(.25f).Within(.001f));
        }

        [TestCase(.5f)]
        [TestCase(2f)]
        public void GripUsesProcessedForceAfterCalibrationAndSensitivity(float sensitivity)
        {
            var settings = new ChannelSettings {
                Threshold1 = .23f, Threshold2 = .4f, Hysteresis = .04f,
                DeadZone1 = .02f, DeadZone2 = .08f, Sensitivity = sensitivity,
                SmoothingSeconds = 0f, MinActivationSeconds = 0f
            };
            var processor = new SignalProcessor(settings);
            float off = settings.Threshold2 - settings.Hysteresis;
            float raw = off + .45f / sensitivity * (1f - off);
            var signal = processor.Step(new SignalFrame(0f, raw), Dt);
            Assert.That(signal.Intensity2, Is.EqualTo(.45f).Within(.0001f));
            Assert.That(signal.Smoothed2, Is.Not.InRange(.42f, .48f));
            var spec = Spec(); spec.GripBandMin = .42f; spec.GripBandMax = .48f;
            var sim = new LevelSimulation(spec); Toggle(sim);
            Feed(sim, signal, .4f);
            Assert.That(sim.GripForce, Is.EqualTo(signal.Intensity2).Within(.0001f));
            Assert.That(sim.GripProgress, Is.EqualTo(.5f).Within(.001f));
        }

        [Test]
        public void GripStopsFlightAndIgnoresFirstChannelForceUntilExitHold()
        {
            var sim = Enter();
            float x = sim.Flight.X, y = sim.Flight.Y;
            Feed(sim, ControlState.Down, .2f);
            Feed(sim, ControlState.Up, .39f, .9f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Assert.That(sim.Flight.X, Is.EqualTo(x));
            Assert.That(sim.Flight.Y, Is.EqualTo(y));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
            Feed(sim, ControlState.Up, .01f, .9f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
        }

        [Test]
        public void FirstChannelExitRequiresOneContinuousSingleCommand()
        {
            var sim = Enter();
            Feed(sim, ControlState.Up, .3f);
            Feed(sim, ControlState.Both, .1f);
            Feed(sim, ControlState.Up, .11f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Feed(sim, ControlState.Up, .29f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
        }

        [Test]
        public void BelowBandPausesAndProgressDrainsOverTwoSeconds()
        {
            var sim = Enter();
            Feed(sim, ControlState.Down, .6f);
            Assert.That(sim.GripProgress, Is.EqualTo(.75f).Within(.001f));
            Feed(sim, ControlState.Down, .5f, .1f);
            Assert.That(sim.GripProgress, Is.EqualTo(.5f).Within(.015f));
            Feed(sim, ControlState.Down, 1f, .1f);
            Assert.That(sim.GripProgress, Is.Zero.Within(.001f));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
        }

        [Test]
        public void BriefOverforcePreservesAccumulatedHoldAndDoesNotCrack()
        {
            var sim = Enter(); int cracks = 0;
            sim.CapsuleCracked += _ => cracks++;
            Feed(sim, ControlState.Down, .4f);
            float progress = sim.GripProgress;
            Feed(sim, ControlState.Down, .2f, .9f);
            Assert.That(cracks, Is.Zero);
            Assert.That(sim.GripProgress, Is.EqualTo(progress).Within(.001f));
            Feed(sim, ControlState.Down, .4f);
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
        }

        [Test]
        public void SustainedOverforceCracksOnlyAfterQuarterSecondAndRegrowsAfterOneAndAHalf()
        {
            var sim = Enter(); int cracks = 0, regrows = 0, crackIndex = -1, regrowIndex = -1;
            sim.CapsuleCracked += i => { cracks++; crackIndex = i; };
            sim.CapsuleRegrown += i => { regrows++; regrowIndex = i; };
            Feed(sim, ControlState.Down, .25f, .9f);
            Assert.That(cracks, Is.Zero);
            Feed(sim, ControlState.Down, .01f, .9f);
            Assert.That(cracks, Is.EqualTo(1));
            Assert.That(crackIndex, Is.Zero);
            Assert.That(sim.Result.CapsuleCracks, Is.EqualTo(1));
            Assert.That(sim.IsCapsuleAvailable(0), Is.False);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
            Feed(sim, ControlState.Rest, 1.49f);
            Assert.That(regrows, Is.Zero);
            Feed(sim, ControlState.Rest, .01f);
            Assert.That(regrows, Is.EqualTo(1));
            Assert.That(regrowIndex, Is.Zero);
            Assert.That(sim.IsCapsuleAvailable(0), Is.True);
            Assert.That(sim.GripTaken[0], Is.False);
            Toggle(sim);
            Feed(sim, ControlState.Down, .8f);
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
            Assert.That(cracks, Is.EqualTo(1));
        }

        [Test]
        public void PassingTheOrdinaryEntryZoneMarksCapsuleMissedAndPreventsReentry()
        {
            var spec = Spec(); spec.Profile = DifficultyProfile.For(DifficultyLevel.Normal);
            var sim = new LevelSimulation(spec);
            Feed(sim, ControlState.Rest, 4f);
            Assert.That(sim.Flight.X, Is.GreaterThan(spec.GripSpots[0].Radius));
            Assert.That(sim.NearGripIndex, Is.EqualTo(-1));
            Toggle(sim);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.CapsuleCracks, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NormalFlightCanRetryRegrownCapsuleWithoutTeleporting(bool action3)
        {
            var spec = Spec(action3); spec.Profile = DifficultyProfile.For(DifficultyLevel.Normal);
            var sim = new LevelSimulation(spec); int regrows = 0;
            sim.CapsuleRegrown += _ => regrows++;
            if (action3) Toggle(sim); else Feed(sim, ControlState.Rest, .8f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Feed(sim, ControlState.Down, .26f, .9f);
            Assert.That(sim.Result.CapsuleCracks, Is.EqualTo(1));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Feed(sim, ControlState.Rest, 1.5f);
            Assert.That(regrows, Is.EqualTo(1));
            Assert.That(sim.Flight.X, Is.LessThan(spec.GripSpots[0].Radius), "Slowing preserves a retry within the original zone.");
            Assert.That(sim.NearGripIndex, Is.EqualTo(0));
            if (action3) Toggle(sim); else Feed(sim, ControlState.Rest, .8f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Feed(sim, ControlState.Down, .8f);
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
            Assert.That(sim.Result.CapsuleCracks, Is.EqualTo(1));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
        }

        [Test]
        public void OverforceMustBeConsecutiveRatherThanAddingSeparatedSpikes()
        {
            var sim = Enter(); int cracks = 0;
            sim.CapsuleCracked += _ => cracks++;
            Feed(sim, ControlState.Down, .2f, .9f);
            Feed(sim, ControlState.Down, .1f);
            Feed(sim, ControlState.Down, .2f, .9f);
            Assert.That(cracks, Is.Zero);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
        }

        [Test]
        public void IgnoredModeGestureBreaksConsecutiveOverforce()
        {
            var sim = Enter(); int cracks = 0;
            sim.CapsuleCracked += _ => cracks++;
            Feed(sim, ControlState.Down, .2f, .9f);
            Feed(sim, ControlState.Both, .1f, .9f);
            Feed(sim, ControlState.Down, .1f, .9f);
            Assert.That(cracks, Is.Zero);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
        }

        [Test]
        public void RepeatingShortAction3ExitsWithoutCrackingTheCapsule()
        {
            var sim = Enter(); int cracks = 0;
            sim.CapsuleCracked += _ => cracks++;
            Feed(sim, ControlState.Down, .2f);
            Toggle(sim);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
            Assert.That(cracks, Is.Zero);
        }

        [Test]
        public void LongAction3InGripPausesWithoutCrackingOrToggling()
        {
            var sim = Enter(); int cracks = 0;
            sim.CapsuleCracked += _ => cracks++;
            Feed(sim, ControlState.Down, .2f);
            float progress = sim.GripProgress;
            Feed(sim, ControlState.Both, 2f, .9f);
            Assert.That(sim.IsPaused, Is.True);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Assert.That(sim.GripProgress, Is.EqualTo(progress).Within(.001f));
            Assert.That(cracks, Is.Zero);
        }

        [TestCase(CoContractionMode.First)]
        [TestCase(CoContractionMode.Latest)]
        public void LongPauseGestureDoesNotCrackGripInModesThatEnterByHover(CoContractionMode mode)
        {
            // Hover replaces short mode entry; the available Both hold still means pause, not force.
            var sim = new LevelSimulation(Spec(true, mode)); int cracks = 0;
            sim.CapsuleCracked += _ => cracks++;
            Feed(sim, ControlState.Rest, .8f);
            Feed(sim, ControlState.Down, .2f);
            float progress = sim.GripProgress;
            Feed(sim, ControlState.Both, 2f, .9f);
            Assert.That(sim.IsPaused, Is.True);
            Assert.That(cracks, Is.Zero);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Assert.That(sim.GripProgress, Is.EqualTo(progress).Within(.001f));
        }

        [Test]
        public void CancelledGripStartsWithFreshProgressOnExplicitReentry()
        {
            var sim = Enter();
            Feed(sim, ControlState.Down, .4f);
            Assert.That(sim.GripProgress, Is.EqualTo(.5f).Within(.001f));
            Toggle(sim);
            Toggle(sim);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Assert.That(sim.GripProgress, Is.Zero);
        }

        [Test]
        public void CrackDoesNotRemovePreviouslyGrippedSeedsOrAddWallPenalties()
        {
            var spec = Spec(); spec.GripSpots.Add(new GripSpot(5f, 3f));
            var sim = new LevelSimulation(spec); Toggle(sim);
            Feed(sim, ControlState.Down, .8f);
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
            sim.Flight.Teleport(5f, 3f); Toggle(sim);
            Feed(sim, ControlState.Down, .26f, .9f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
            Assert.That(sim.Result.WallBumps, Is.Zero);
            Assert.That(sim.Result.WetHits, Is.Zero);
            Assert.That(sim.Result.CapsuleCracks, Is.EqualTo(1));
        }

        [Test]
        public void GrippedSeedFinishesAtTheReceiverWithTheUsualRestHold()
        {
            var sim = Enter();
            Feed(sim, ControlState.Down, .8f);
            sim.Flight.Teleport(sim.Spec.FinishX, sim.Spec.FinishY);
            Feed(sim, ControlState.Rest, .39f);
            Assert.That(sim.Finished, Is.False);
            Feed(sim, ControlState.Rest, .02f);
            Assert.That(sim.Finished, Is.True);
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
        }

        [Test]
        public void GripModeCannotStartAwayFromCapsules()
        {
            var sim = new LevelSimulation(Spec());
            sim.Flight.Teleport(5f, 3f);
            Toggle(sim);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.SeedsCollected, Is.Zero);
        }

        [TestCase(false, CoContractionMode.Stand)]
        [TestCase(true, CoContractionMode.First)]
        [TestCase(true, CoContractionMode.Latest)]
        public void HoverEntryIsAvailableWithoutStandOrThirdGesture(bool action3, CoContractionMode mode)
        {
            var sim = new LevelSimulation(Spec(action3, mode));
            Feed(sim, ControlState.Rest, .79f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Feed(sim, ControlState.Rest, .01f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Feed(sim, ControlState.Down, .8f);
            Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.BothSeconds, Is.Zero);
        }

        [TestCase(CoContractionMode.First)]
        [TestCase(CoContractionMode.Latest)]
        public void AvailableShortModeCommandExitsHoverGripAndBlocksImmediateReentry(CoContractionMode mode)
        {
            var sim = new LevelSimulation(Spec(true, mode));
            Feed(sim, ControlState.Rest, .8f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Feed(sim, ControlState.Down, .2f);
            Feed(sim, ControlState.Both, .3f, .9f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Feed(sim, ControlState.Rest, Dt);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Assert.That(sim.Result.CapsuleCracks, Is.Zero);
            Feed(sim, ControlState.Rest, 1f);
            Assert.That(sim.NearGripIndex, Is.EqualTo(0));
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
        }

        [Test]
        public void HoverEntryRequiresContinuousNeutralAndDoesNotImmediatelyReenterAfterExit()
        {
            var sim = new LevelSimulation(Spec(false));
            Feed(sim, ControlState.Rest, .5f);
            Feed(sim, ControlState.Down, .1f, .1f);
            Feed(sim, ControlState.Rest, .5f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Feed(sim, ControlState.Rest, .3f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Grip));
            Feed(sim, ControlState.Up, .4f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
            Feed(sim, ControlState.Rest, 1f);
            Assert.That(sim.CurrentMode, Is.EqualTo(RostokMode.Flight));
        }
    }
}
