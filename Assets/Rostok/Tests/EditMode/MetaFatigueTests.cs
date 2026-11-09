using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Meta;

namespace Rostok.Core.Meta
{
    /// <summary>Проверки утомления на синтетических активациях и адаптации параметров режима.</summary>
    public sealed class MetaFatigueTests
    {
        sealed class Collector : IGameEventSink
        {
            public readonly List<GameEvent> Events = new List<GameEvent>();
            public void Emit(GameEvent e) { Events.Add(e); }
        }

        static ProcessedSignal Signal(float amplitude)
        {
            bool active = amplitude > 0f;
            return new ProcessedSignal(amplitude, 0f, active, false,
                active ? ControlState.Up : ControlState.Rest, amplitude, 0f);
        }

        static void Pulse(FatigueMonitor monitor, float time, float peak)
        {
            monitor.Step(Signal(peak), time);
            monitor.Step(Signal(0f), time + 1f);
        }

        static FatigueMonitor WithBaseline(Collector sink = null)
        {
            var monitor = new FatigueMonitor(sink);
            for (int i = 0; i < 6; i++) Pulse(monitor, i * 10f, 0.8f);
            monitor.Evaluate(60f);
            return monitor;
        }

        static void Recent(FatigueMonitor monitor, float amplitude)
        {
            Pulse(monitor, 70f, amplitude);
            Pulse(monitor, 80f, amplitude);
            Pulse(monitor, 90f, amplitude);
        }

        [Test]
        public void FirstMinute_CollectsBaselineWithoutWarning()
        {
            var sink = new Collector();
            var monitor = WithBaseline(sink);
            Assert.That(monitor.BaselinePeak, Is.EqualTo(0.8f).Within(0.0001));
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
            Assert.That(sink.Events, Is.Empty);
        }

        [Test]
        public void PeakDrop_AtExactlyTwentyFivePercent_IsMild()
        {
            var monitor = WithBaseline();
            Recent(monitor, 0.6f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.Mild));
            Assert.That(monitor.Advice, Is.EqualTo("Можно отдохнуть"));
        }

        [Test]
        public void PeakDrop_BelowTwentyFivePercent_DoesNotWarn()
        {
            var monitor = WithBaseline();
            Recent(monitor, 0.61f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
        }

        [Test]
        public void SeverePeakDrop_RequestsRest()
        {
            var monitor = WithBaseline();
            Recent(monitor, 0.4f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.Rest));
            Assert.That(monitor.Advice, Is.EqualTo("Сделай перерыв, чтобы рука отдохнула"));
        }

        [Test]
        public void Median_IgnoresOneLowPeak()
        {
            var monitor = WithBaseline();
            Pulse(monitor, 70f, 0.8f);
            Pulse(monitor, 80f, 0.1f);
            Pulse(monitor, 90f, 0.8f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
        }

        [Test]
        public void Baseline_RemainsFixedAfterFirstMinute()
        {
            var monitor = WithBaseline();
            Recent(monitor, 0.4f);
            monitor.Evaluate(200f);
            Assert.That(monitor.BaselinePeak, Is.EqualTo(0.8f).Within(0.0001));
        }

        [Test]
        public void ExpiredPeaks_LeaveRollingWindowAndClearFatigue()
        {
            var monitor = WithBaseline();
            Recent(monitor, 0.6f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.Mild));
            Assert.That(monitor.Evaluate(151f), Is.EqualTo(FatigueLevel.None));
        }

        [Test]
        public void RisingPeakWithinActivation_UpdatesRollingMedian()
        {
            var monitor = WithBaseline();
            Pulse(monitor, 130f, 0.6f);
            Pulse(monitor, 140f, 0.8f);
            monitor.Step(Signal(0.6f), 150f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.Mild));
            monitor.Step(Signal(0.8f), 150.5f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
        }

        [Test]
        public void TooFewPeaks_DoesNotInferAmplitudeFatigue()
        {
            var monitor = new FatigueMonitor();
            Pulse(monitor, 0f, 0.8f);
            monitor.Evaluate(60f);
            Recent(monitor, 0.2f);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
        }

        [Test]
        public void ErrorRate_ExactlyDoubled_IsMild()
        {
            var monitor = new FatigueMonitor();
            for (int i = 0; i < 5; i++) monitor.Emit(GameEvent.Of(
                i == 0 ? GameEventType.WallBump : GameEventType.SeedCollected, i + 1));
            monitor.Evaluate(60f);
            for (int i = 0; i < 5; i++) monitor.Emit(GameEvent.Of(
                i < 2 ? GameEventType.WallBump : GameEventType.SeedCollected, 100 + i));
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.Mild));
        }

        [Test]
        public void ZeroBaselineErrorRate_NewErrorsTriggerWithoutDivisionByZero()
        {
            var monitor = new FatigueMonitor();
            for (int i = 0; i < 5; i++) monitor.Emit(GameEvent.Of(GameEventType.SeedCollected, i + 1));
            monitor.Evaluate(60f);
            for (int i = 0; i < 5; i++) monitor.Emit(GameEvent.Of(GameEventType.WallBump, 100 + i));
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.Mild));
        }

        [Test]
        public void CapsuleCracks_DoNotCountAsFatigueErrors()
        {
            var monitor = new FatigueMonitor();
            for (int i = 0; i < 5; i++) monitor.Emit(GameEvent.Of(GameEventType.SeedCollected, i + 1));
            monitor.Evaluate(60f);
            for (int i = 0; i < 5; i++) monitor.Emit(GameEvent.Of(GameEventType.CapsuleCracked, 100 + i));
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
        }

        [Test]
        public void SessionDuration_UsesStrictFifteenMinuteBoundary()
        {
            var monitor = new FatigueMonitor();
            Assert.That(monitor.Evaluate(900f), Is.EqualTo(FatigueLevel.None));
            Assert.That(monitor.Evaluate(900.01f), Is.EqualTo(FatigueLevel.Rest));
        }

        [Test]
        public void Warnings_AreAtLeastThreeMinutesApart()
        {
            var sink = new Collector();
            var monitor = new FatigueMonitor(sink);
            monitor.Evaluate(901f);
            monitor.Evaluate(1080.99f);
            Assert.That(sink.Events.Count, Is.EqualTo(1));
            monitor.Evaluate(1081f);
            Assert.That(sink.Events.Count, Is.EqualTo(2));
            Assert.That(sink.Events[1].Type, Is.EqualTo(GameEventType.FatigueWarning));
            Assert.That(sink.Events[1].Value, Is.EqualTo((float)FatigueLevel.Rest));
        }

        [Test]
        public void SessionStarted_ResetsClockBaselineAndCooldown()
        {
            var sink = new Collector();
            var monitor = new FatigueMonitor(sink);
            monitor.Evaluate(1000f);
            monitor.Emit(GameEvent.Of(GameEventType.SessionStarted, 0f));
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
            Assert.That(monitor.BaselinePeak, Is.Zero);
            monitor.Evaluate(901f);
            Assert.That(sink.Events.Count, Is.EqualTo(2));
        }

        [Test]
        public void InvalidOrOldSamples_DoNotChangeState()
        {
            var monitor = WithBaseline();
            monitor.Step(Signal(float.NaN), 200f);
            monitor.Step(Signal(0.1f), -1f);
            monitor.Step(Signal(0.1f), 20f);
            monitor.Evaluate(float.PositiveInfinity);
            Assert.That(monitor.Current, Is.EqualTo(FatigueLevel.None));
            Assert.That(monitor.Evaluate(61f), Is.EqualTo(FatigueLevel.None));
        }

        [Test]
        public void WarningEvent_CanReturnThroughMonitorWithoutRecursion()
        {
            var monitor = new FatigueMonitor();
            int count = 0;
            monitor.Warning += e => { count++; monitor.Emit(e); };
            monitor.Evaluate(901f);
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void DefaultAdaptiveCoefficient_PreservesProfile()
        {
            var profile = DifficultyProfile.For(DifficultyLevel.Normal);
            var result = new AdaptiveDifficulty().Apply(profile);
            Assert.That(result.CorridorHalfHeight, Is.EqualTo(profile.CorridorHalfHeight));
            Assert.That(result.ForwardSpeed, Is.EqualTo(profile.ForwardSpeed));
            Assert.That(result.BandMin, Is.EqualTo(profile.BandMin).Within(0.0001));
            Assert.That(result.BandMax, Is.EqualTo(profile.BandMax).Within(0.0001));
        }

        [TestCase(0.851f, 0.6f)]
        [TestCase(0.85f, 0.5f)]
        [TestCase(0.65f, 0.5f)]
        [TestCase(0.649f, 0.4f)]
        public void Staircase_UsesStrictThresholds(float success, float expected)
        {
            var adaptive = new AdaptiveDifficulty();
            adaptive.Adjust(success);
            Assert.That(adaptive.Coefficient, Is.EqualTo(expected).Within(0.0001));
        }

        [TestCase(1f)]
        [TestCase(0f)]
        public void Fatigue_TakesExactlyOneStepEasier(float success)
        {
            var adaptive = new AdaptiveDifficulty();
            adaptive.Adjust(success, FatigueLevel.Mild);
            Assert.That(adaptive.Coefficient, Is.EqualTo(0.4f).Within(0.0001));
        }

        [Test]
        public void Coefficient_IsClampedAtBothEnds()
        {
            var adaptive = new AdaptiveDifficulty();
            for (int i = 0; i < 20; i++) adaptive.Adjust(1f);
            Assert.That(adaptive.Coefficient, Is.EqualTo(1f));
            for (int i = 0; i < 20; i++) adaptive.Adjust(0f);
            Assert.That(adaptive.Coefficient, Is.Zero);
        }

        [Test]
        public void Apply_HarderProfileNarrowsCorridorAndBandAndSpeedsFlight()
        {
            var profile = DifficultyProfile.For(DifficultyLevel.Precise);
            var result = new AdaptiveDifficulty(1f).Apply(profile);
            Assert.That(result.CorridorHalfHeight, Is.LessThan(profile.CorridorHalfHeight));
            Assert.That(result.ForwardSpeed, Is.GreaterThan(profile.ForwardSpeed));
            Assert.That(result.BandMax - result.BandMin, Is.LessThan(profile.BandMax - profile.BandMin));
            Assert.That(result.Title, Is.EqualTo(profile.Title));
            Assert.That(result.VerticalSpeed, Is.EqualTo(profile.VerticalSpeed));
            Assert.That(result.DeliverRestSeconds, Is.EqualTo(profile.DeliverRestSeconds));
        }

        [Test]
        public void Apply_EasierProfileWidensCorridorAndBandAndSlowsFlight()
        {
            var profile = DifficultyProfile.For(DifficultyLevel.Gentle);
            var result = new AdaptiveDifficulty(0f).Apply(profile);
            Assert.That(result.CorridorHalfHeight, Is.GreaterThan(profile.CorridorHalfHeight));
            Assert.That(result.ForwardSpeed, Is.LessThan(profile.ForwardSpeed));
            Assert.That(result.BandMax - result.BandMin, Is.GreaterThan(profile.BandMax - profile.BandMin));
        }

        [Test]
        public void InvalidAdaptiveValues_UseFiniteDefaults()
        {
            var adaptive = new AdaptiveDifficulty(float.NaN, float.PositiveInfinity);
            adaptive.Adjust(float.NaN);
            Assert.That(adaptive.Coefficient, Is.EqualTo(0.5f));
            adaptive.Adjust(float.NaN, FatigueLevel.Rest);
            Assert.That(adaptive.Coefficient, Is.EqualTo(0.4f).Within(0.0001));
        }
    }
}
