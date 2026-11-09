using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Core.Meta;

namespace Rostok.Tests
{
    public sealed class LevelTests
    {
        sealed class Sink : IGameEventSink
        {
            public readonly List<GameEvent> Events = new List<GameEvent>();
            public void Emit(GameEvent e) => Events.Add(e);
            public int Count(GameEventType type) => Events.FindAll(e => e.Type == type).Count;
        }
        static ProcessedSignal Signal(ControlState state, float intensity = 0.4f) => new ProcessedSignal(
            state == ControlState.Up || state == ControlState.Both ? intensity : 0f,
            state == ControlState.Down || state == ControlState.Both ? intensity : 0f,
            state == ControlState.Up || state == ControlState.Both, state == ControlState.Down || state == ControlState.Both,
            state, intensity, intensity);
        static LevelSpec Spec(float length = 50f) => new LevelSpec
        {
            Id = "test", Title = "Тест", Difficulty = DifficultyLevel.Normal,
            Route = new FlightRoute(new[] { (0f, 3f), (length, 3f) }),
            Profile = new DifficultyProfile("Тест", "", 2f, 1f, 2f, 0.3f, 0.6f, 0.4f)
        };
        static void Feed(LevelSimulation sim, ControlState state, float seconds, float intensity = 0.4f, float dt = 0.01f)
        {
            int frames = (int)Math.Round(seconds / dt);
            for (int i = 0; i < frames; i++) sim.Step(Signal(state, intensity), dt);
        }
        static void Switch(LevelSimulation sim)
        { Feed(sim, ControlState.Both, 0.3f); Feed(sim, ControlState.Rest, 0.01f); }
        static LevelSpec FlowerSpec(float from = 0f, float until = 20f)
        {
            var s = Spec(); s.Flowers.Add(new Flower(0f, 3f, from, until, 0.3f, 0.6f, 0.5f)); return s;
        }

        [Test] public void TwoActions_NeutralAnchorShowsProgressFreezesAndReleasesOnDirection()
        {
            var spec = Spec(); spec.Action3Available = false;
            spec.Anchors.Add(new Anchor(0f,3f)); spec.Currents.Add(new Current(0f,5f,.8f));
            var sim = new LevelSimulation(spec);
            Feed(sim,ControlState.Rest,.4f);
            Assert.That(sim.IsAnchored,Is.False); Assert.That(sim.AnchorRestProgress,Is.EqualTo(.5f).Within(.02f));
            Assert.That(sim.Flight.X,Is.Zero); Assert.That(sim.Flight.Y,Is.EqualTo(3f));
            Feed(sim,ControlState.Rest,.4f);
            Assert.That(sim.IsAnchored,Is.True); Assert.That(sim.Result.AnchorsGrabbed,Is.EqualTo(1));
            Feed(sim,ControlState.Rest,3f); Assert.That(sim.IsPaused,Is.False);
            Feed(sim,ControlState.Down,.1f);
            Assert.That(sim.IsAnchored,Is.False); Assert.That(sim.Flight.X,Is.GreaterThan(0f));
        }

        [Test] public void Anchor_HoldsPositionAndZeroVelocityDuringGust()
        {
            var spec = Spec(); spec.Anchors.Add(new Anchor(0f, 3f)); spec.Gusts.Add(new GustZone(0f, 5f, 2f, 0f));
            var sink = new Sink(); var sim = new LevelSimulation(spec, sink);
            Feed(sim, ControlState.Both, 10f);
            Assert.That(sim.IsAnchored, Is.True); Assert.That(sim.Flight.X, Is.EqualTo(0f));
            Assert.That(sim.Flight.Y, Is.EqualTo(3f)); Assert.That(sim.Flight.VerticalVelocity, Is.Zero);
            Assert.That(sim.IsPaused, Is.False); Assert.That(sink.Count(GameEventType.AnchorGrab), Is.EqualTo(1));
        }
        [Test] public void Anchor_ReleaseEmitsDurationAndRestoresDrift()
        {
            var spec = Spec(); spec.Anchors.Add(new Anchor(0f, 3f)); spec.Currents.Add(new Current(0f, 5f, 0.5f));
            var sink = new Sink(); var sim = new LevelSimulation(spec, sink);
            Feed(sim, ControlState.Both, 0.5f); Feed(sim, ControlState.Rest, 0.1f);
            Assert.That(sim.IsAnchored, Is.False); Assert.That(sim.Flight.Y, Is.GreaterThan(3f));
            Assert.That(sink.Count(GameEventType.AnchorRelease), Is.EqualTo(1));
            Assert.That(sink.Events.Find(e => e.Type == GameEventType.AnchorRelease).Value, Is.InRange(0.49f, 0.52f));
        }
        [Test] public void Anchor_NeedsBothAndEuclideanReach()
        {
            var s = Spec(); s.Anchors.Add(new Anchor(0f, 5f, 1f));
            var sim = new LevelSimulation(s); Feed(sim, ControlState.Both, 0.3f); Feed(sim, ControlState.Rest, 0.01f);
            Assert.That(sim.IsAnchored, Is.False); Assert.That(sim.Result.AccidentalCoActivations, Is.EqualTo(1));
        }
        [Test] public void BothFarFromHook_FreezesAndCountsAsAccidentalOnRelease()
        {
            var sink = new Sink(); var sim = new LevelSimulation(Spec(), sink);
            Feed(sim, ControlState.Both, 0.3f); Assert.That(sim.Flight.X, Is.Zero);
            Feed(sim, ControlState.Rest, 0.01f);
            Assert.That(sim.Result.AccidentalCoActivations, Is.EqualTo(1));
            Assert.That(sink.Count(GameEventType.CoActivationAccidental), Is.EqualTo(1));
        }
        [Test] public void Anchor_UngrabbedInGustEmitsSlipOnce()
        {
            var s = Spec(); s.Anchors.Add(new Anchor(0f, 3f)); s.Gusts.Add(new GustZone(0f, 5f, 0.2f, 0f));
            var sink = new Sink(); var sim = new LevelSimulation(s, sink); Feed(sim, ControlState.Rest, 0.5f);
            Assert.That(sink.Count(GameEventType.AnchorSlip), Is.EqualTo(1));
        }
        [Test] public void Current_AddsToChannelVelocityAndDriftsAtRest()
        {
            var s = Spec(); s.Currents.Add(new Current(0f, 10f, 0.4f)); var sim = new LevelSimulation(s);
            Feed(sim, ControlState.Up, 0.1f, 0.5f); Assert.That(sim.Flight.VerticalVelocity, Is.EqualTo(1.4f).Within(0.0001f));
            Feed(sim, ControlState.Rest, 0.1f); Assert.That(sim.Flight.VerticalVelocity, Is.EqualTo(0.4f).Within(0.0001f));
        }
        [Test] public void Sluice_BlocksForwardUntilFullHoldInBand()
        {
            var s = Spec(); s.Sluices.Add(new Sluice(0.55f, 0.3f, 0.6f, 1f, ControlState.Up)); var sim = new LevelSimulation(s);
            Feed(sim, ControlState.Rest, 1f); Assert.That(sim.Flight.X, Is.Zero);
            Feed(sim, ControlState.Up, 0.99f); Assert.That(sim.SluiceOpen[0], Is.False);
            Feed(sim, ControlState.Up, 0.01f); Assert.That(sim.SluiceOpen[0], Is.True);
            Feed(sim, ControlState.Rest, 0.1f); Assert.That(sim.Flight.X, Is.GreaterThan(0f));
        }
        [Test] public void Sluice_WrongChannelCannotOpen()
        {
            var s = Spec(); s.Sluices.Add(new Sluice(0.55f, 0.3f, 0.6f, 0.4f, ControlState.Down)); var sim = new LevelSimulation(s);
            Feed(sim, ControlState.Up, 1f); Assert.That(sim.SluiceOpen[0], Is.False);
            Feed(sim, ControlState.Down, 0.4f); Assert.That(sim.SluiceOpen[0], Is.True);
        }
        [Test] public void Sluice_LeavingBandResetsContinuousHoldAndFirstTry()
        {
            var s = Spec(); s.Sluices.Add(new Sluice(0.55f, 0.3f, 0.6f, 1f, ControlState.Up)); var sim = new LevelSimulation(s);
            Feed(sim, ControlState.Up, 0.6f); Feed(sim, ControlState.Up, 0.1f, 0.9f);
            Assert.That(sim.SluiceProgress[0], Is.Zero);
            Feed(sim, ControlState.Up, 0.5f); Assert.That(sim.SluiceOpen[0], Is.False);
            Feed(sim, ControlState.Up, 0.5f); Assert.That(sim.Result.GatesFirstTry, Is.Zero);
        }
        [Test] public void Sluice_FirstSuccessfulAttemptEmitsGateAndBandEvents()
        {
            var s = Spec(); s.Sluices.Add(new Sluice(0.55f, 0.3f, 0.6f, 0.5f, ControlState.Up));
            var sink = new Sink(); var sim = new LevelSimulation(s, sink); Feed(sim, ControlState.Up, 0.6f);
            Assert.That(sim.Result.GatesFirstTry, Is.EqualTo(1));
            Assert.That(sink.Count(GameEventType.GateOpened), Is.EqualTo(1)); Assert.That(sink.Count(GameEventType.BandHoldCompleted), Is.EqualTo(1));
        }
        [Test] public void Mode_ShortBothInFlowerZoneSwitchesOnReleaseBothDirections()
        {
            var sim = new LevelSimulation(FlowerSpec()); Switch(sim); Assert.That(sim.Mode, Is.EqualTo(LevelMode.Watering));
            Switch(sim); Assert.That(sim.Mode, Is.EqualTo(LevelMode.Flight));
            Assert.That(sim.Result.IntentionalCoActivations, Is.EqualTo(2)); Assert.That(sim.Result.AccidentalCoActivations, Is.Zero);
        }
        [TestCase(0.1f)] [TestCase(0.7f)]
        public void Mode_TooShortOrLongBothDoesNotSwitch(float duration)
        {
            var sim = new LevelSimulation(FlowerSpec()); Feed(sim, ControlState.Both, duration); Feed(sim, ControlState.Rest, 0.01f);
            Assert.That(sim.Mode, Is.EqualTo(LevelMode.Flight)); Assert.That(sim.Result.AccidentalCoActivations, Is.EqualTo(1));
        }
        [Test] public void Mode_AnchorHasPriorityOverWateringGesture()
        {
            var s = FlowerSpec(); s.Anchors.Add(new Anchor(0f, 3f)); var sim = new LevelSimulation(s); Switch(sim);
            Assert.That(sim.Mode, Is.EqualTo(LevelMode.Flight)); Assert.That(sim.Result.IntentionalCoActivations, Is.EqualTo(1));
        }
        [Test] public void Flower_CannotBeWateredInFlight()
        {
            var sim = new LevelSimulation(FlowerSpec()); Feed(sim, ControlState.Up, 0.8f);
            Assert.That(sim.FlowerWatered[0], Is.False);
        }
        [Test] public void Flower_WateringNeedsWindowAndRequiredForce()
        {
            var sim = new LevelSimulation(FlowerSpec()); Switch(sim);
            Feed(sim, ControlState.Up, 0.7f, 0.9f); Assert.That(sim.FlowerWatered[0], Is.False);
            Feed(sim, ControlState.Up, 0.5f, 0.45f); Assert.That(sim.FlowerWatered[0], Is.True);
            Assert.That(sim.Result.WateringAccuracy, Is.EqualTo(1f).Within(0.001f));
        }
        [Test] public void Flower_ClosedWindowDoesNotAccumulateAndEmitsMissOnce()
        {
            var sink = new Sink(); var sim = new LevelSimulation(FlowerSpec(2f, 3f), sink); Switch(sim);
            Feed(sim, ControlState.Up, 1f); Assert.That(sim.FlowerProgress[0], Is.Zero);
            Feed(sim, ControlState.Rest, 3f); Assert.That(sink.Count(GameEventType.FlowerMissed), Is.EqualTo(1));
        }
        [Test] public void Watering_FreezesVerticalAndForwardDespiteCurrent()
        {
            var s = FlowerSpec(); s.Currents.Add(new Current(0f, 10f, 1f)); var sim = new LevelSimulation(s); Switch(sim);
            float x = sim.Flight.X, y = sim.Flight.Y; Feed(sim, ControlState.Up, 0.8f);
            Assert.That(sim.Flight.X, Is.EqualTo(x)); Assert.That(sim.Flight.Y, Is.EqualTo(y));
        }
        [Test] public void Flower_OutOfVerticalReachCannotBeWatered()
        {
            var s = FlowerSpec(); s.Flowers[0].Y = 5f; var sim = new LevelSimulation(s); Switch(sim); Feed(sim, ControlState.Up, 0.8f);
            Assert.That(sim.FlowerWatered[0], Is.False);
        }
        [Test] public void Pause_OpensAtTwoSecondsAndSuspendsSimulation()
        {
            var sink = new Sink(); var sim = new LevelSimulation(Spec(), sink);
            Feed(sim, ControlState.Both, 1.99f); Assert.That(sim.IsPaused, Is.False);
            Feed(sim, ControlState.Both, 0.01f); Assert.That(sim.IsPaused, Is.True);
            float time = sim.Time; Feed(sim, ControlState.Both, 2f);
            Assert.That(sim.Time, Is.EqualTo(time)); Assert.That(sink.Count(GameEventType.PauseOpened), Is.EqualTo(1));
        }
        [Test] public void Pause_AlsoWorksInWateringMode()
        {
            var sim = new LevelSimulation(FlowerSpec()); Switch(sim); Feed(sim, ControlState.Both, 2f);
            Assert.That(sim.IsPaused, Is.True); Assert.That(sim.Mode, Is.EqualTo(LevelMode.Watering));
        }
        [Test] public void PauseDetector_ResetsOnReleaseAndIgnoresHookHold()
        {
            var d = new SignalPauseDetector(); Assert.That(d.Step(ControlState.Both, 1.5f), Is.False);
            d.Step(ControlState.Rest, 0.01f); Assert.That(d.Step(ControlState.Both, 1f), Is.False);
            Assert.That(d.Step(ControlState.Both, 4f, true), Is.False); Assert.That(d.HeldSeconds, Is.Zero);
        }
        [Test] public void PauseDetector_FiresOncePerHold()
        {
            var d = new SignalPauseDetector(); Assert.That(d.Step(ControlState.Both, 2f), Is.True);
            Assert.That(d.Step(ControlState.Both, 2f), Is.False);
            d.Step(ControlState.Rest, 0.01f); Assert.That(d.Step(ControlState.Both, 2f), Is.True);
        }
        [Test] public void Resume_ReenablesTimeAndMovement()
        {
            var sim = new LevelSimulation(Spec()); Feed(sim, ControlState.Both, 2f); sim.Resume(); Feed(sim, ControlState.Rest, 0.2f);
            Assert.That(sim.IsPaused, Is.False); Assert.That(sim.Flight.X, Is.GreaterThan(0f));
        }
        [Test] public void Sprinkler_OnJetPushesDownAndCountsWetPenalty()
        {
            var s = Spec(); s.Sprinklers.Add(new Sprinkler(0f, 10f, 0f, 6f, 1f)); var sim = new LevelSimulation(s);
            Feed(sim, ControlState.Rest, 0.5f); Assert.That(sim.Flight.Y, Is.LessThan(3f)); Assert.That(sim.Result.WetHits, Is.EqualTo(1));
        }
        [Test] public void Sprinkler_OffPhaseDoesNotHit()
        {
            var s = Spec(); s.Sprinklers.Add(new Sprinkler(0f, 10f, 6f, 6f, 1f)); var sim = new LevelSimulation(s);
            Feed(sim, ControlState.Rest, 0.1f); Assert.That(sim.Result.WetHits, Is.Zero);
        }
        [Test] public void SeedPickup_EmitsOnceAndCopiesSpecInsteadOfMutatingIt()
        {
            var s = Spec(); s.Seeds.Add(new LevelSeed(0.1f, 3f)); var sink = new Sink(); var sim = new LevelSimulation(s, sink);
            Feed(sim, ControlState.Rest, 0.3f); Assert.That(sim.Result.SeedsCollected, Is.EqualTo(1));
            Assert.That(sink.Count(GameEventType.SeedCollected), Is.EqualTo(1));
            Assert.That(new LevelSimulation(s).Flight.Seeds[0].Collected, Is.False);
        }
        [Test] public void Finish_NeedsRestAndProducesStarsAndSingleCompletionEvent()
        {
            var sink = new Sink(); var sim = new LevelSimulation(Spec(1f), sink);
            Feed(sim, ControlState.Rest, 2f); Assert.That(sim.Finished, Is.True); Assert.That(sim.Result.Stars, Is.EqualTo(3));
            Feed(sim, ControlState.Rest, 1f); Assert.That(sink.Count(GameEventType.LevelCompleted), Is.EqualTo(1));
        }
        [Test] public void FinalPlant_BothIsIntentionalAndDoesNotSwitchMode()
        {
            var s = Spec(2f); s.Flowers.Add(new Flower(0f, 3f, 0f, 10f, 0.3f, 0.6f, 0.5f));
            s.FinalCommands.Add(new TimedCommand(ControlState.Both, 0f, 1f, 0.3f));
            var sim = new LevelSimulation(s); sim.Flight.Teleport(0.5f, 3f);
            Feed(sim, ControlState.Both, 0.3f); Feed(sim, ControlState.Rest, 0.01f);
            Assert.That(sim.CurrentCommandIndex, Is.EqualTo(1)); Assert.That(sim.Mode, Is.EqualTo(LevelMode.Flight));
            Assert.That(sim.Result.AccidentalCoActivations, Is.Zero);
        }
        [Test] public void FinalPlant_IncorrectCommandDoesNotAdvance()
        {
            var s = Spec(2f); s.FinalCommands.Add(new TimedCommand(ControlState.Down, 0.3f, 0.6f, 0.4f));
            var sim = new LevelSimulation(s); sim.Flight.Teleport(0.5f, 3f); Feed(sim, ControlState.Up, 1f);
            Assert.That(sim.CurrentCommandIndex, Is.Zero); Feed(sim, ControlState.Down, 0.4f); Assert.That(sim.CurrentCommandIndex, Is.EqualTo(1));
        }
        [Test] public void FixedDeltaAndInput_ProduceIdenticalStateAndEvents()
        {
            var s = LevelCatalog.Create("water-channels"); var a = new LevelSimulation(s, new Sink()); var b = new LevelSimulation(s, new Sink());
            for (int i = 0; i < 2000; i++)
            {
                var signal = Signal(i % 170 < 60 ? ControlState.Up : i % 170 < 120 ? ControlState.Down : ControlState.Rest, 0.4f);
                a.Step(signal, 0.02f); b.Step(signal, 0.02f);
                Assert.That(a.Flight.X, Is.EqualTo(b.Flight.X)); Assert.That(a.Flight.Y, Is.EqualTo(b.Flight.Y));
                Assert.That(a.Events.Count, Is.EqualTo(b.Events.Count));
            }
            Assert.That(a.Result.WallBumps, Is.EqualTo(b.Result.WallBumps));
        }
        [Test] public void InvalidDelta_DoesNotChangeSimulation()
        {
            var sim = new LevelSimulation(Spec()); sim.Step(Signal(ControlState.Up), float.NaN); sim.Step(Signal(ControlState.Up), float.PositiveInfinity);
            sim.Step(Signal(ControlState.Up), -1f); Assert.That(sim.Time, Is.Zero); Assert.That(sim.Flight.X, Is.Zero);
        }
        [Test] public void Catalog_ThreeNormalLevelsLastTwoToFourMinutesAndHaveTimingBudget()
        {
            Assert.That(LevelCatalog.Ids.Count, Is.EqualTo(3));
            foreach (var id in LevelCatalog.Ids)
            {
                var s = LevelCatalog.Create(id);
                TestContext.WriteLine(id + ": " + s.EstimatedSeconds.ToString("F2") + "s; timing=" + s.TimingCriticalFraction.ToString("P2"));
                Assert.That(s.EstimatedSeconds, Is.InRange(120f, 240f), id);
                Assert.That(s.TimingCriticalFraction, Is.InRange(0.6f, 0.8f), id);
            }
        }
        [Test] public void Catalog_NoDifficultyCanCompleteAtOneFixedHeight()
        {
            foreach (var id in LevelCatalog.Ids)
                foreach (DifficultyLevel difficulty in Enum.GetValues(typeof(DifficultyLevel)))
                    foreach (float adaptation in new[] { 0f, 0.5f, 1f })
                    {
                        var s = LevelCatalog.Create(id, difficulty, adaptation);
                        float bottom = float.NegativeInfinity, top = float.PositiveInfinity;
                        foreach (var p in s.Route.Points)
                        {
                            bottom = Math.Max(bottom, p.y - s.Profile.CorridorHalfHeight + FlightModel.RobotRadius);
                            top = Math.Min(top, p.y + s.Profile.CorridorHalfHeight - FlightModel.RobotRadius);
                        }
                        Assert.That(bottom, Is.GreaterThan(top), id + " " + difficulty + " " + adaptation);
                    }
        }
        [TestCase("seed-hall")]
        [TestCase("water-channels")]
        [TestCase("greenhouse-heart")]
        public void Catalog_SeedsFitShortMobileLevelAndRemainOnRoute(string id)
        {
            var spec = LevelCatalog.Create(id);
            Assert.That(spec.Seeds.Count, Is.InRange(8, 12));
            float previous = -1f;
            foreach (var seed in spec.Seeds)
            {
                Assert.That(seed.X, Is.GreaterThan(previous));
                Assert.That(seed.X, Is.InRange(1f, spec.FinishX - 1f));
                Assert.That(Math.Abs(seed.Y - spec.Route.CenterAt(seed.X)), Is.LessThan(spec.Profile.CorridorHalfHeight));
                previous = seed.X;
            }
        }

        [Test] public void Catalog_AdaptationWidensCorridorAndForceBandsAndSlowsFlight()
        {
            var easier = LevelCatalog.Create("seed-hall", DifficultyLevel.Normal, 0f);
            var harder = LevelCatalog.Create("seed-hall", DifficultyLevel.Normal, 1f);
            Assert.That(easier.Profile.CorridorHalfHeight, Is.GreaterThan(harder.Profile.CorridorHalfHeight));
            Assert.That(easier.Profile.ForwardSpeed, Is.LessThan(harder.Profile.ForwardSpeed));
            Assert.That(easier.Profile.BandMax - easier.Profile.BandMin, Is.GreaterThan(harder.Profile.BandMax - harder.Profile.BandMin));
        }
        [Test] public void Sluice_FutureGateNeverPullsRobotBackward()
        {
            var s = Spec(); s.Sluices.Add(new Sluice(20f, 0.3f, 0.6f, 0.5f, ControlState.Up));
            var sim = new LevelSimulation(s); Feed(sim, ControlState.Rest, 5f);
            Assert.That(sim.Flight.X, Is.EqualTo(5f).Within(0.001f));
            Feed(sim, ControlState.Rest, 16f);
            Assert.That(sim.Flight.X, Is.InRange(19.349f, 19.451f));
            Assert.That(sim.Flight.X, Is.GreaterThan(5f));
        }
        [Test] public void EventClock_AddsSessionOffsetWithoutChangingLevelTimeOrWindows()
        {
            var sink = new Sink(); var sim = new LevelSimulation(FlowerSpec(), sink, 120f);
            Assert.That(sink.Events[0].Type, Is.EqualTo(GameEventType.LevelStarted));
            Assert.That(sink.Events[0].Time, Is.EqualTo(120f));
            Switch(sim); Feed(sim, ControlState.Up, 0.5f, 0.45f);
            Assert.That(sim.FlowerWatered[0], Is.True);
            Assert.That(sim.Time, Is.LessThan(1f));
            var watered = sink.Events.Find(e => e.Type == GameEventType.FlowerWatered);
            Assert.That(watered.Time, Is.EqualTo(120f + sim.Time).Within(0.0001f));
        }
        [TestCase(-1f)] [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)]
        public void EventClock_InvalidSessionOffsetUsesZero(float offset)
        {
            var sink = new Sink(); var sim = new LevelSimulation(Spec(), sink, offset);
            Assert.That(sink.Events[0].Time, Is.Zero);
            Feed(sim, ControlState.Both, 0.3f); Feed(sim, ControlState.Rest, 0.01f);
            Assert.That(sink.Events[sink.Events.Count - 1].Time, Is.EqualTo(sim.Time));
        }
        [Test] public void Catalog_RejectsUnknownId() => Assert.Throws<ArgumentException>(() => LevelCatalog.Create("missing"));
    }
}
