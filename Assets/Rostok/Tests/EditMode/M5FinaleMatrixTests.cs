using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;

namespace Rostok.Tests
{
    public sealed class M5FinaleMatrixTests
    {
        static IEnumerable<TestCaseData> Cases()
        {
            foreach (DifficultyLevel mode in new[] { DifficultyLevel.Gentle, DifficultyLevel.Normal, DifficultyLevel.Precise })
                for (int source = 0; source < 4; source++)
                    foreach (ControlState channel in new[] { ControlState.Up, ControlState.Down })
                        yield return new TestCaseData(mode, source, channel);
        }

        [TestCaseSource(nameof(Cases))]
        public void FinalFlowerCompletesThroughProcessedSource(DifficultyLevel mode, int source, ControlState channel)
        {
            var spec = M5Signals.Spec();
            spec.Difficulty = mode;
            spec.Action3Available = source != 2;
            spec.FinaleHoldSeconds = mode == DifficultyLevel.Gentle ? .8f : mode == DifficultyLevel.Precise ? 1.6f : 1.2f;
            spec.Flowers.Add(new Flower(0, 3, .575f, .745f, spec.FinaleHoldSeconds) { Channel = channel });
            spec.FinalFlowerIndex = 0;
            spec.FinaleFirstChannel = channel;
            var sim = new LevelSimulation(spec) { StationCycleSeconds = 4f };
            var settings = new ChannelSettings();
            var processor = new SignalProcessor(settings) { AllowAction3 = spec.Action3Available, PreserveExclusiveChannels = source >= 2 };
            var decoder = new PatternStreamDecoder { AllowAction3 = spec.Action3Available };
            var emulator = new PatternStreamEmulator(5) { Noise = 0, LossProbability = 0, MisclassProbability = 0, BurstProbability = 0 };
            float intent = .85f;
            for (int i = 0; i < 1500 && !sim.Finished; i++)
            {
                channel = sim.ActiveForceChannel==1 ? ControlState.Up : sim.ActiveForceChannel==2 ? ControlState.Down : spec.FinaleFirstChannel;
                float force = (sim.ForceBandMin + sim.ForceBandMax) * .5f;
                float off = (channel == ControlState.Up ? settings.Threshold1 : settings.Threshold2) - settings.Hysteresis;
                float raw = off + force * (1 - off);
                // EMG arrives in 0..255; the touch tube maps its liquid height to the same amplitude.
                if (source == 0) raw = (float)System.Math.Round(raw * 255) / 255;
                SignalFrame frame;
                if (source >= 2)
                {
                    float actual = channel == ControlState.Up ? processor.Last.Intensity1 : processor.Last.Intensity2;
                    intent = MathUtil.Clamp01(intent + (force - actual) * .012f);
                    emulator.SetIntent(channel == ControlState.Up ? intent : 0, channel == ControlState.Down ? intent : 0);
                    emulator.Tick(M5Signals.Dt);
                    while (emulator.TryDequeue(out var json))
                        if (GesturePacket.TryParse(json, out var packet)) decoder.Accept(packet);
                    frame = decoder.Update(M5Signals.Dt);
                }
                else frame = new SignalFrame(channel == ControlState.Up ? raw : 0, channel == ControlState.Down ? raw : 0);
                sim.Step(processor.Step(frame, M5Signals.Dt), M5Signals.Dt);
            }
            Assert.That(sim.Finished, Is.True, "source=" + source + " mode=" + mode);
            Assert.That(sim.FlowerWatered[0], Is.True);
            Assert.That(sim.Result.AssistedStations, Is.Zero);
            Assert.That(sim.ActiveForceChannel, Is.Zero);
            if (source >= 2) Assert.That(decoder.PacketsAccepted, Is.GreaterThanOrEqualTo(20));
        }

        [TestCase(DifficultyLevel.Gentle)]
        [TestCase(DifficultyLevel.Normal)]
        [TestCase(DifficultyLevel.Precise)]
        public void FinalIdleNeverBlocksCompletionInAnyControlMode(DifficultyLevel mode)
        {
            foreach (bool action3 in new[] { true, false })
            {
                var sim = M5Signals.Station(3);
                sim.Spec.Difficulty = mode;
                sim.Spec.Action3Available = action3;
                sim.StationCycleSeconds = 4;
                M5Signals.Feed(sim, ControlState.Rest, 6.02f);
                Assert.That(sim.StationReminderVisible, Is.True);
                Assert.That(sim.Finished, Is.False);
                M5Signals.Feed(sim, ControlState.Rest, 20.02f + LevelSimulation.FinaleStageCount * LevelSimulation.FinaleTurnSeconds);
                Assert.That(sim.Finished, Is.True);
                Assert.That(sim.Result.Stars, Is.EqualTo(1));
            }
        }

        [Test] public void PatternEmulatorReachesHighBand()
        {
            var emulator = new PatternStreamEmulator(3) { Noise = 0, LossProbability = 0, MisclassProbability = 0, BurstProbability = 0 };
            var decoder = new PatternStreamDecoder();
            var processor = new SignalProcessor(new ChannelSettings()) { PreserveExclusiveChannels = true };
            emulator.SetIntent(1, 0);
            for (int i = 0; i < 200; i++)
            {
                emulator.Tick(.02f);
                while (emulator.TryDequeue(out var json))
                    if (GesturePacket.TryParse(json, out var packet)) decoder.Accept(packet);
                processor.Step(decoder.Update(.02f), .02f);
            }
            Assert.That(processor.Last.Intensity1, Is.GreaterThan(.8f));
        }
    }
}
