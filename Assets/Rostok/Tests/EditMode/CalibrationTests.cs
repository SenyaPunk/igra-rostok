using System;
using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class CalibrationTests
    {
        static Calibration Measured(float rest1, float rest2, float maximum1, float maximum2)
        {
            var c = new Calibration();
            c.Step(new SignalFrame(rest1, rest2), 3f);
            c.Step(new SignalFrame(maximum1, 1f), 2f);
            c.Step(new SignalFrame(1f, maximum2), 2f);
            return c;
        }

        [Test] public void MeasurementsUseSeparateChannelsAndSpecifiedDurations()
        {
            var c = new Calibration();
            c.Step(new SignalFrame(0.02f, 0.04f), 2.99f);
            Assert.AreEqual(CalibrationPhase.Rest, c.Phase);
            c.Step(new SignalFrame(0.03f, 0.01f), 0.01f);
            Assert.AreEqual(CalibrationPhase.Channel1, c.Phase);
            c.Step(new SignalFrame(0.8f, 1f), 1.99f);
            Assert.AreEqual(CalibrationPhase.Channel1, c.Phase);
            c.Step(new SignalFrame(0.5f, 1f), 0.01f);
            Assert.AreEqual(CalibrationPhase.Channel2, c.Phase);
            c.Step(new SignalFrame(1f, 0.6f), 2f);
            Assert.IsTrue(c.IsComplete);
            Assert.AreEqual(0.03f, c.Rest1);
            Assert.AreEqual(0.04f, c.Rest2);
            Assert.AreEqual(0.8f, c.Maximum1);
            Assert.AreEqual(0.6f, c.Maximum2);
        }

        [Test] public void ThresholdFormulaAndPerChannelNoiseDeadZonesPreserveOtherSettings()
        {
            var before = new ChannelSettings { SmoothingSeconds = 0.08f, HoldToConfirmSeconds = 1.3f };
            var c = Measured(0.02f, 0.04f, 0.8f, 0.6f);
            var result = c.BuildSettings(before);
            Assert.That(result.Threshold1, Is.EqualTo(0.176f).Within(0.00001f));
            Assert.That(result.Threshold2, Is.EqualTo(0.152f).Within(0.00001f));
            Assert.That(result.DeadZone, Is.EqualTo(0.06f).Within(0.00001f));
            Assert.That(result.DeadZone1, Is.EqualTo(0.03f).Within(0.00001f));
            Assert.That(result.DeadZone2, Is.EqualTo(0.06f).Within(0.00001f));
            Assert.AreEqual(0.08f, result.SmoothingSeconds);
            Assert.AreEqual(1.3f, result.HoldToConfirmSeconds);
            Assert.AreEqual(0.14f, before.Threshold1, "The previous settings are not mutated.");
            Assert.IsTrue(c.HasUsableRange);
        }

        [Test] public void ResultsRespectChannelSettingsSanitizeBounds()
        {
            var high = Measured(0.59f, 0.4f, 1f, 1f).BuildSettings();
            Assert.AreEqual(0.6f, high.Threshold1);
            Assert.AreEqual(0.1f, high.DeadZone);
            var low = Measured(0f, 0f, 0f, 0f).BuildSettings();
            Assert.AreEqual(0.05f, low.Threshold1);
            Assert.AreEqual(0.05f, low.Threshold2);
            Assert.AreEqual(0f, low.DeadZone);
        }

        [Test] public void InvalidValuesAndInvalidTimeCannotPolluteMeasurements()
        {
            var c = new Calibration();
            c.Step(new SignalFrame(1f, 1f), float.NaN);
            c.Step(new SignalFrame(1f, 1f), float.PositiveInfinity);
            c.Step(new SignalFrame(1f, 1f), -1f);
            Assert.AreEqual(0f, c.Elapsed);
            c.Step(new SignalFrame(float.NaN, float.PositiveInfinity), 3f);
            c.Step(new SignalFrame(5f, 1f), 2f);
            c.Step(new SignalFrame(1f, -5f), 2f);
            Assert.AreEqual(0f, c.Rest1);
            Assert.AreEqual(0f, c.Rest2);
            Assert.AreEqual(1f, c.Maximum1);
            Assert.AreEqual(0f, c.Maximum2);
            Assert.IsFalse(c.HasUsableRange);
        }

        [Test] public void MissingContractionOrExcessiveRestNoiseIsNotUsable()
        {
            Assert.IsFalse(Measured(0f, 0f, 1f, 0f).HasUsableRange);
            Assert.IsFalse(Measured(0.7f, 0f, 1f, 1f).HasUsableRange);
            Assert.IsFalse(Measured(0.1f, 0.1f, 0.12f, 0.13f).HasUsableRange);
        }

        static ProcessedSignal Feed(SignalProcessor processor, float a, float b)
        {
            ProcessedSignal result = default;
            for (int i = 0; i < 40; i++) result = processor.Step(new SignalFrame(a, b), 0.02f);
            return result;
        }

        [Test] public void AsymmetricCalibrationKeepsWeakChannelUsableAndReleasable()
        {
            var c = Measured(0.07f, 0.005f, 0.5f, 0.08f);
            Assert.IsTrue(c.HasUsableRange);
            var settings = c.BuildSettings();
            var processor = new SignalProcessor(settings);
            Assert.AreEqual(ControlState.Rest, Feed(processor, 0.07f, 0.005f).State);
            Assert.AreEqual(ControlState.Down, Feed(processor, 0.07f, 0.08f).State);
            Assert.AreEqual(ControlState.Rest, Feed(processor, 0.07f, 0.005f).State);
            Assert.AreEqual(ControlState.Up, Feed(processor, 0.5f, 0.005f).State);
            Assert.AreEqual(ControlState.Rest, Feed(processor, 0.07f, 0.005f).State);
        }

        [Test] public void HighRestNoiseCannotLeaveChannelLatchedAfterCalibration()
        {
            var c = Measured(0.2f, 0.2f, 0.3f, 0.4f);
            var settings = c.BuildSettings();
            Assert.That(settings.Hysteresis, Is.LessThan(settings.Threshold1 - c.Rest1));
            var processor = new SignalProcessor(settings);
            Assert.AreEqual(ControlState.Up, Feed(processor, 0.3f, 0.2f).State);
            Assert.AreEqual(ControlState.Rest, Feed(processor, 0.2f, 0.2f).State);
            Assert.AreEqual(ControlState.Down, Feed(processor, 0.2f, 0.4f).State);
            Assert.AreEqual(ControlState.Rest, Feed(processor, 0.2f, 0.2f).State);
        }

        [Test] public void LegacySettingsRetainSharedDeadZoneAndOverridesAreSanitized()
        {
            var legacy = new GameSettings { Version = 1 };
            legacy.Channels.DeadZone = 0.07f;
            legacy.Channels.DeadZone1 = legacy.Channels.DeadZone2 = 0f; // Missing fields from old JSON.
            legacy.Sanitize();
            Assert.AreEqual(2, legacy.Version);
            Assert.AreEqual(0.07f, legacy.Channels.EffectiveDeadZone1);
            Assert.AreEqual(0.07f, legacy.Channels.EffectiveDeadZone2);
            legacy.Channels.DeadZone1 = float.NaN;
            legacy.Channels.DeadZone2 = 2f;
            legacy.Sanitize();
            Assert.AreEqual(-1f, legacy.Channels.DeadZone1);
            Assert.AreEqual(0.1f, legacy.Channels.EffectiveDeadZone2);
            var calibrated = new GameSettings { Version = 2 };
            calibrated.Channels.DeadZone1 = calibrated.Channels.DeadZone2 = 0f;
            calibrated.Sanitize();
            Assert.AreEqual(0f, calibrated.Channels.EffectiveDeadZone1);
        }

        [Test] public void CalibrationRejectsMaximumAtMinimumThresholdWhichCannotActivate()
        {
            Assert.IsFalse(Measured(0f, 0f, 0.05f, 0.8f).HasUsableRange);
        }

        [Test] public void RawCalibrationGesturesRecognizeWeakSignalAboveItsOwnNoise()
        {
            var gestures = new CalibrationGestureDetector();
            for (int i = 0; i < 25; i++) gestures.Step(new SignalFrame(0.07f, 0.005f), 0.02f);
            Assert.IsTrue(gestures.IsReady);
            Assert.AreEqual(ControlState.Down, gestures.Step(new SignalFrame(0.07f, 0.08f), 0.02f));
            Assert.AreEqual(ControlState.Rest, gestures.Step(new SignalFrame(0.07f, 0.005f), 0.02f));
            Assert.AreEqual(ControlState.Up, gestures.Step(new SignalFrame(0.5f, 0.005f), 0.02f));
            gestures.UseRest(0.2f, 0.005f);
            Assert.AreEqual(ControlState.Rest, gestures.Step(new SignalFrame(0.2f, 0.005f), 0.02f));
            Assert.AreEqual(ControlState.Up, gestures.Step(new SignalFrame(0.3f, 0.005f), 0.02f));
        }

        [Test] public void RawCalibrationGesturesDoNotReuseHeldEntryOrLearnInvalidNoise()
        {
            var gestures = new CalibrationGestureDetector();
            for (int i = 0; i < 25; i++)
                Assert.AreEqual(ControlState.Rest, gestures.Step(new SignalFrame(0.8f, 0f), 0.02f));
            for (int i = 0; i < 25; i++) gestures.Step(new SignalFrame(0.02f, 0.01f), 0.02f);
            Assert.IsTrue(gestures.IsReady);
            Assert.AreEqual(ControlState.Up, gestures.Step(new SignalFrame(0.08f, 0.01f), 0.02f));
            gestures.Step(new SignalFrame(float.NaN, float.PositiveInfinity), 1f);
            Assert.AreEqual(ControlState.Rest, gestures.Step(new SignalFrame(0.02f, 0.01f), 0.02f));
        }

        [Test] public void ReturningFromCalibrationCannotConfirmAgainBeforeRelease()
        {
            var n = new SignalNavigator(0.9f);
            n.WaitForRelease();
            Assert.AreEqual(NavEvent.None, n.Step(ControlState.Up, 5f));
            Assert.AreEqual(NavEvent.None, n.Step(ControlState.Down, 5f));
            Assert.AreEqual(NavEvent.None, n.Step(ControlState.Rest, 0.1f));
            Assert.AreEqual(NavEvent.Confirm, n.Step(ControlState.Up, 1f));
        }

        [Test] public void HitchesCannotSkipUnshownInstructionsAndCompleteResultIsStable()
        {
            var c = new Calibration();
            c.Step(new SignalFrame(0.01f, 0.02f), 30f);
            Assert.AreEqual(CalibrationPhase.Channel1, c.Phase);
            Assert.AreEqual(0f, c.Elapsed);
            Assert.Throws<InvalidOperationException>(() => c.BuildSettings());
            c.Step(new SignalFrame(0.7f, 0f), 2f);
            c.Step(new SignalFrame(0f, 0.8f), 2f);
            c.Step(new SignalFrame(1f, 1f), 10f);
            Assert.AreEqual(0.7f, c.Maximum1);
            Assert.AreEqual(0.8f, c.Maximum2);
        }
    }
}
