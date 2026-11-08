using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class PatternStreamTests
    {
        const string Sample = "{\n \"timestamp_ms\": 1720000000123,\n \"dist\": {\n \"neutral\": 0.05,\n \"flexion\": 0.65,\n \"extension\": 0.15,\n \"pronation\": 0.05,\n \"supination\": 0.05,\n \"adduction\": 0.03,\n \"abduction\": 0.02\n }\n}";

        [Test] public void ParsesContractExampleFromSpec()
        {
            Assert.IsTrue(GesturePacket.TryParse(Sample, out var p));
            Assert.AreEqual(1720000000123L, p.TimestampMs);
            Assert.AreEqual(0.65f, p.Flexion, 1e-6);
            Assert.AreEqual(0.15f, p.Extension, 1e-6);
            Assert.AreEqual(0.02f, p.Abduction, 1e-6);
        }

        [Test] public void RoundTrip_ToJson_TryParse()
        {
            var p = new GesturePacket { TimestampMs = 42, Neutral = 0.1f, Flexion = 0.2f, Extension = 0.3f, Pronation = 0.1f, Supination = 0.1f, Adduction = 0.1f, Abduction = 0.1f };
            Assert.IsTrue(GesturePacket.TryParse(p.ToJson(), out var q));
            Assert.AreEqual(42, q.TimestampMs);
            Assert.AreEqual(0.3f, q.Extension, 1e-4);
        }

        [Test] public void BrokenPackets_AreRejectedWithoutThrowing()
        {
            Assert.IsFalse(GesturePacket.TryParse(null, out _));
            Assert.IsFalse(GesturePacket.TryParse("", out _));
            Assert.IsFalse(GesturePacket.TryParse("{\"dist\":{}}", out _));
            Assert.IsFalse(GesturePacket.TryParse("{\"timestamp_ms\": 10}", out _));
            Assert.IsFalse(GesturePacket.TryParse("garbage", out _));
        }

        [Test] public void Flexion_DrivesDown_Extension_DrivesUp()
        {
            var d = new PatternStreamDecoder();
            GesturePacket.TryParse(Sample, out var p);
            for (int i = 0; i < 3; i++) { p.TimestampMs += 20; d.Accept(p); d.Update(0.02f); }
            for (int i = 0; i < 20; i++) d.Update(0.02f);
            Assert.Greater(d.Down, 0.1f);
            Assert.AreEqual(0f, d.Up, 1e-4);
        }

        [Test] public void OldOrDuplicateTimestamps_AreRejected()
        {
            var d = new PatternStreamDecoder();
            GesturePacket.TryParse(Sample, out var p);
            Assert.IsTrue(d.Accept(p));
            Assert.IsFalse(d.Accept(p));
            p.TimestampMs -= 5;
            Assert.IsFalse(d.Accept(p));
            Assert.AreEqual(2, d.PacketsRejected);
        }

        [Test] public void SingleMisclassification_IsForgiven()
        {
            var d = new PatternStreamDecoder();
            long ts = 1000;
            var rest = new GesturePacket { Neutral = 0.9f, Flexion = 0.02f, Extension = 0.02f, Pronation = 0.02f, Supination = 0.02f, Adduction = 0.01f, Abduction = 0.01f };
            var spike = new GesturePacket { Neutral = 0.05f, Flexion = 0.9f, Extension = 0.01f, Pronation = 0.01f, Supination = 0.01f, Adduction = 0.01f, Abduction = 0.01f };
            for (int i = 0; i < 5; i++) { rest.TimestampMs = ts += 30; d.Accept(rest); d.Update(0.03f); }
            spike.TimestampMs = ts += 30; d.Accept(spike);
            float peak = 0f;
            for (int i = 0; i < 3; i++) { peak = System.Math.Max(peak, d.Update(0.01f).Channel2); }
            rest.TimestampMs = ts += 30; d.Accept(rest);
            for (int i = 0; i < 10; i++) peak = System.Math.Max(peak, d.Update(0.01f).Channel2);
            Assert.Less(peak, 0.05f, "Один ошибочный пакет не должен двигать робота");
        }

        [Test] public void PacketLoss_Over200ms_DecaysToRest_WithoutFreezing()
        {
            var d = new PatternStreamDecoder();
            var up = new GesturePacket { Neutral = 0.05f, Extension = 0.9f, Flexion = 0.01f, Pronation = 0.01f, Supination = 0.01f, Adduction = 0.01f, Abduction = 0.01f };
            long ts = 0;
            for (int i = 0; i < 10; i++) { up.TimestampMs = ts += 20; d.Accept(up); d.Update(0.02f); }
            float before = d.Up;
            Assert.Greater(before, 0.5f);
            for (int i = 0; i < 5; i++) d.Update(0.02f);  // 100 мс без пакетов — ещё держим
            Assert.Greater(d.Up, before * 0.9f);
            for (int i = 0; i < 60; i++) d.Update(0.02f); // > 200 мс — гасим
            Assert.Less(d.Up, 0.05f);
            Assert.IsTrue(d.Stale);
        }

        [Test] public void Emulator_ProducesValidContract_WithJitterAndLoss()
        {
            var e = new PatternStreamEmulator(7);
            e.SetIntent(0.8f, 0f);
            int count = 0; long prev = long.MinValue; long minGap = long.MaxValue, maxGap = 0;
            for (int i = 0; i < 600; i++)
            {
                e.Tick(1f / 60f);
                while (e.TryDequeue(out var json))
                {
                    Assert.IsTrue(GesturePacket.TryParse(json, out var p), json);
                    float sum = 0; for (int g = 0; g < 7; g++) sum += p[(Gesture)g];
                    Assert.AreEqual(1f, sum, 0.01f);
                    if (prev != long.MinValue) { long gap = p.TimestampMs - prev; minGap = System.Math.Min(minGap, gap); maxGap = System.Math.Max(maxGap, gap); }
                    prev = p.TimestampMs; count++;
                }
            }
            Assert.Greater(count, 80, "За 10 с должно прийти больше 80 пакетов");
            Assert.Less(minGap, 40, "Есть быстрые пакеты");
            Assert.Greater(maxGap, 100, "Есть задержки и потери");
        }

        [Test] public void EmulatorToDecoder_EndToEnd_UpIntentGivesUpState()
        {
            var e = new PatternStreamEmulator(3);
            var d = new PatternStreamDecoder();
            var proc = new SignalProcessor(new ChannelSettings());
            e.SetIntent(0.8f, 0f);
            int up = 0, frames = 0;
            for (int i = 0; i < 300; i++)
            {
                e.Tick(1f / 60f);
                while (e.TryDequeue(out var json)) if (GesturePacket.TryParse(json, out var p)) d.Accept(p);
                var s = proc.Step(d.Update(1f / 60f), 1f / 60f);
                if (i > 30) { frames++; if (s.State == ControlState.Up) up++; }
            }
            Assert.Greater(up / (float)frames, 0.9f, "Намерение «вверх» устойчиво распознаётся несмотря на шум и потери");
        }
    }
}
