using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class GraphicsPolicyTests
    {
        [TestCase("Mali-G52 MC2", 4096, 2000, GraphicsQualityLevel.Economy)]
        [TestCase("Mali-G610 MC6", 4096, 2600, GraphicsQualityLevel.Economy)]
        [TestCase("PowerVR Rogue GE8320", 4096, 2300, GraphicsQualityLevel.Economy)]
        [TestCase("Adreno (TM) 530", 4096, 2200, GraphicsQualityLevel.Economy)]
        [TestCase("Adreno (TM) 630", 4096, 2800, GraphicsQualityLevel.Economy)]
        [TestCase("Adreno (TM) 640", 4096, 2800, GraphicsQualityLevel.High)]
        [TestCase("Adreno (TM) 830", 4096, 4470, GraphicsQualityLevel.High)]
        [TestCase("Modern GPU", 1024, 3000, GraphicsQualityLevel.Economy)]
        [TestCase("Modern GPU", 4096, 1400, GraphicsQualityLevel.Economy)]
        [TestCase(null, 0, 0, GraphicsQualityLevel.High)]
        public void DeviceHints_SelectExpectedLevel(string gpu, int memory, int frequency, GraphicsQualityLevel expected)
        {
            Assert.AreEqual(expected, GraphicsPolicy.InitialQuality(gpu, memory, frequency));
        }

        [TestCase(60, false)]
        [TestCase(45, true)]
        [TestCase(30, true)]
        public void FiveSecondSample_MeasuresFrameTimeAfterWarmup(int hz, bool lower)
        {
            var probe = new GraphicsFrameProbe();
            for (int i = 0; i < 2 * hz; i++) probe.Add(1.0 / hz);
            Assert.IsFalse(probe.Complete);
            Assert.LessOrEqual(probe.Frames, 1, "Startup warmup must not influence the sample.");
            for (int i = 0; i < 5 * hz + 2; i++) probe.Add(1.0 / hz);
            Assert.IsTrue(probe.Complete);
            Assert.AreEqual(lower, probe.ShouldLower);
            Assert.That(probe.Seconds, Is.InRange(5.0, 5.0 + 1.0 / hz + 0.00001));
        }

        [Test] public void Reset_DiscardsPreviousSceneOrForegroundSamples()
        {
            var probe = new GraphicsFrameProbe();
            for (int i = 0; i < 200; i++) probe.Add(1.0 / 30);
            probe.Reset();
            probe.Add(double.NaN);
            probe.Add(double.PositiveInfinity);
            probe.Add(-1);
            Assert.Zero(probe.Frames);
            Assert.Zero(probe.Seconds);
            Assert.IsFalse(probe.Complete);
        }

        [Test] public void ExistingSettings_RequireDeviceSelectionAndPreserveControl()
        {
            var settings = new GameSettings { Version = 1, Difficulty = DifficultyLevel.Precise };
            settings.Sanitize();
            Assert.AreEqual(2, settings.Version);
            Assert.IsFalse(settings.GraphicsInitialized);
            Assert.IsFalse(settings.GraphicsAutoCalibrated);
            Assert.AreEqual(DifficultyLevel.Precise, settings.Difficulty);
        }

        [Test] public void ResetSettings_SelectsDeviceQualityBeforeSavingAgain()
        {
            var old = new GameSettings { GraphicsInitialized = true, GraphicsAutoCalibrated = true,
                GraphicsQuality = GraphicsQualityLevel.High };
            Assert.IsFalse(GraphicsPolicy.InitializeSettings(old, "Mali-G52 MC2", 4096, 2000),
                "A manual saved choice must survive a new launch.");
            Assert.AreEqual(GraphicsQualityLevel.High, old.GraphicsQuality);

            var reset = new GameSettings();
            reset.Sanitize();
            Assert.IsTrue(GraphicsPolicy.InitializeSettings(reset, "Mali-G52 MC2", 4096, 2000));
            Assert.AreEqual(GraphicsQualityLevel.Economy, reset.GraphicsQuality);
            Assert.IsTrue(reset.GraphicsInitialized);
            Assert.IsTrue(reset.GraphicsAutoCalibrated);
        }

        [Test] public void InitialHigh_RemainsEligibleForMenuCalibrationAcrossLaunches()
        {
            var settings = new GameSettings();
            Assert.IsTrue(GraphicsPolicy.InitializeSettings(settings, "Adreno (TM) 830", 4096, 4470));
            Assert.IsFalse(settings.GraphicsAutoCalibrated);
            Assert.IsFalse(GraphicsPolicy.InitializeSettings(settings, "Adreno (TM) 830", 4096, 4470));
            Assert.IsFalse(settings.GraphicsAutoCalibrated);
        }

        [Test] public void InvalidSavedQuality_TriggersSelectionAgain()
        {
            var settings = new GameSettings { GraphicsQuality = (GraphicsQualityLevel)99,
                GraphicsInitialized = true, GraphicsAutoCalibrated = true };
            settings.Sanitize();
            Assert.AreEqual(GraphicsQualityLevel.High, settings.GraphicsQuality);
            Assert.IsFalse(settings.GraphicsInitialized);
            Assert.IsFalse(settings.GraphicsAutoCalibrated);
        }
    }
}
