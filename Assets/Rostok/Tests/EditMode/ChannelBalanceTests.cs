using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class ChannelBalanceTests
    {
        [TestCase(false)] [TestCase(true)]
        public void FourDiagonalRingsAlternatePhysicalRightUpAndLeftDown(bool mirrored)
        {
            bool before=ControlTerms.GaugeMirrored;
            try
            {
                ControlTerms.GaugeMirrored=mirrored;
                var runner=new TutorialRunner(ControlTerms.Emg.Lessons);runner.Begin(2,"band");
                var profile=DifficultyProfile.For(DifficultyLevel.Gentle);
                var used=new System.Collections.Generic.HashSet<ControlState>();
                for(int ring=0;ring<TutorialBandFlight.RingCount;ring++)
                {
                    var flight=runner.StrengthFlight;
                    bool rising=ring%2==0;
                    var channel=flight.Channel;used.Add(channel);
                    Assert.That(ControlTerms.GaugeSide(channel==ControlState.Up?1:2),Is.EqualTo(rising?"правую":"левую"));
                    Assert.That(runner.Current.Instruction,Does.Contain(rising?"поднимется":"опустится"));
                    Assert.That(TutorialBandFlight.RingHeight(ring),Is.EqualTo(rising?1.1f:-1.1f));
                    float start=flight.Height, x=flight.Distance;
                    var wrong=channel==ControlState.Up?ControlState.Down:ControlState.Up;
                    runner.Step(M5Signals.Signal(wrong,.9f),2,.2f,profile);
                    Assert.That(flight.Height,Is.EqualTo(start));Assert.That(flight.Distance,Is.EqualTo(x));
                    runner.Step(M5Signals.Signal(ControlState.Rest,0),2,.2f,profile);
                    Assert.That(flight.Height,Is.EqualTo(start));
                    float velocity=0;
                    for(int step=0;step<34;step++)
                    {
                        runner.Step(M5Signals.Signal(channel,flight.BandCenter),2,.05f,profile);
                        if(step==0)velocity=flight.VerticalVelocity;
                        Assert.That(flight.VerticalVelocity,Is.EqualTo(velocity).Within(.00001f));
                        Assert.That(flight.Height,Is.EqualTo(start+velocity*(step+1)*.05f).Within(.00002f));
                    }
                    Assert.That(flight.RingsPassed,Is.EqualTo(ring+1));
                    Assert.That(flight.Height,Is.EqualTo(TutorialBandFlight.RingHeight(ring)).Within(.00002f));
                    if(ring<3)Assert.That(flight.Channel,Is.EqualTo(wrong));
                }
                Assert.That(used.Count,Is.EqualTo(2));
                Assert.That(runner.StrengthFlight.Finished,Is.True);
                Assert.That(runner.StrengthFlight.Misses,Is.Zero);
            }
            finally {ControlTerms.GaugeMirrored=before;}
        }
        [TestCase(.25f,false)] [TestCase(.9f,true)]
        public void ForceCurveChangesSpeedAndAMissedRingIsNotCredited(float force,bool overshoot)
        {
            var flight=new TutorialBandFlight(ControlState.Down);
            var signal=M5Signals.Signal(flight.Channel,force);
            for(int i=0;i<34;i++)flight.Step(signal,.05f);
            Assert.That(flight.RingsPassed,Is.Zero);
            Assert.That(flight.Misses,Is.EqualTo(1));
            Assert.That(flight.Retrying,Is.True);
            Assert.That(overshoot?flight.Height>TutorialBandFlight.RingHeight(0):flight.Height<TutorialBandFlight.RingHeight(0),Is.True);
            Assert.That(flight.SpeedAt(.8f),Is.GreaterThan(flight.SpeedAt(.55f)));
            Assert.That(flight.SpeedAt(.55f),Is.GreaterThan(flight.SpeedAt(.2f)));
            for(int i=0;i<24;i++)flight.Step(M5Signals.Signal(ControlState.Rest,0),.05f);
            Assert.That(flight.Retrying,Is.False);
            Assert.That(flight.Height,Is.EqualTo(TutorialBandFlight.StartHeight));
            Assert.That(flight.Distance,Is.Zero);
            for(int i=0;i<34;i++)flight.Step(M5Signals.Signal(flight.Channel,flight.BandCenter),.05f);
            Assert.That(flight.RingsPassed,Is.EqualTo(1));
        }
        [Test] public void ChannelSharesIncludeCoactivationAndExcludeRest()
        {
            var m = new TrainingMetrics();
            m.Step(new ProcessedSignal(.4f,0,true,false,ControlState.Up,.4f,0),1,0,1);
            m.Step(new ProcessedSignal(0,.4f,false,true,ControlState.Down,0,.4f),2,0,1);
            m.Step(new ProcessedSignal(.4f,.4f,true,true,ControlState.Both,.4f,.4f),1,0,1);
            m.Step(new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0),1,0,1);
            Assert.AreEqual(40,m.Channel1Percent); Assert.AreEqual(60,m.Channel2Percent);
        }
    }
}
