using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class SignalConnectionTests
    {
        [Test] public void LossHoldsAtPointThreeAndPausesOnlyAfterOnePointFive()
        {
            var c = new SignalConnection(); c.Step(true, 1, 0f);
            c.Step(true, 1, .31f); Assert.IsTrue(c.Holding); Assert.IsFalse(c.Paused);
            c.Step(true, 1, 1.19f); Assert.IsFalse(c.Paused);
            c.Step(true, 1, .01f); Assert.IsTrue(c.Paused);
        }
        [Test] public void RecoveryNeedsASecondOfContinuousFreshPackets()
        {
            var c = new SignalConnection(); c.Step(true, 0, 2f); Assert.IsTrue(c.Paused);
            for (int i = 1; i <= 5; i++) c.Step(true, i, .1f);
            Assert.IsTrue(c.Paused);
            c.Step(true, 5, .4f); Assert.AreEqual(1f, c.ResumeRemaining);
            for (int i = 6; i <= 16; i++) c.Step(true, i, .1f);
            Assert.IsFalse(c.Paused);
        }
        [Test] public void EmulatorNeverPausesAndOldMailboxDoesNotCountAsFresh()
        {
            var c = new SignalConnection(); c.Step(false, 0, 20); Assert.IsFalse(c.Paused);
            c.Step(true, 1, .01f, 5f); Assert.IsTrue(c.Paused);
            c.Step(false, 0, .1f); Assert.IsFalse(c.Paused);
        }
        [Test] public void BackgroundGapUsesTransportAgeAndFreshPacketStartsAFullCountdown()
        {
            var c = new SignalConnection(); c.Step(true, 1, .01f);
            c.Step(true, 1, .01f, 4f); Assert.IsTrue(c.Paused);
            c.Step(true, 2, 3f, 0f); Assert.IsTrue(c.Paused); Assert.AreEqual(1f, c.ResumeRemaining);
        }
        [Test] public void ExternalPatternDoesNotDecayBeforeHolding()
        {
            var d = new PatternStreamDecoder { HoldLastWhenStale = true };
            for (int i = 1; i <= 3; i++) d.Accept(new GesturePacket { TimestampMs = i, Extension = 1 });
            var early = d.Update(.19f); var late = d.Update(.04f);
            Assert.GreaterOrEqual(late.Channel1, early.Channel1);
            var held = d.Update(.08f); Assert.AreEqual(late.Channel1, held.Channel1);
        }
        [Test] public void ExternalPatternHoldsValueAcrossShortLoss()
        {
            var d = new PatternStreamDecoder { HoldLastWhenStale = true };
            for (int i = 1; i <= 3; i++) d.Accept(new GesturePacket { TimestampMs = i, Extension = 1 });
            var before = d.Update(.1f); var after = d.Update(.5f);
            Assert.AreEqual(before.Channel1, after.Channel1); Assert.Greater(after.Channel1, 0);
        }
    }
}
