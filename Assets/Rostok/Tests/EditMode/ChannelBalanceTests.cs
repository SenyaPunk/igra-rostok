using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class ChannelBalanceTests
    {
        [Test] public void ForceFlightUsesFourZigzagRingsAndMatchesForceToHeight()
        {
            var runner=new TutorialRunner(ControlTerms.Emg.Lessons);runner.Begin(2,"band");
            var profile=DifficultyProfile.For(DifficultyLevel.Gentle);
            var heights=new[]{0f,1.1f,0f,-1.1f};
            for(int ring=0;ring<TutorialBandFlight.RingCount;ring++) {
                Assert.AreEqual(ring,runner.StrengthFlight.RingsPassed);
                Assert.That(TutorialBandFlight.RingHeight(ring),Is.EqualTo(heights[ring]));
                Assert.AreEqual(ControlState.Up,runner.Current.Channel);
                float saved=runner.Progress;
                runner.Step(M5Signals.Signal(ControlState.Rest,0),2,1f,profile);
                Assert.AreEqual(saved,runner.Progress);
                for(int i=0;i<100&&runner.StrengthFlight.RingsPassed==ring;i++)
                    runner.Step(M5Signals.Signal(ControlState.Up,runner.StrengthFlight.BandCenter),2,.05f,profile);
                Assert.AreEqual(ring+1,runner.StrengthFlight.RingsPassed);
                Assert.That(runner.StrengthFlight.Height,Is.EqualTo(heights[ring]).Within(.05f));
            }
            Assert.That(runner.StrengthFlight.Distance,Is.EqualTo(4*TutorialBandFlight.RingSpacing).Within(.001f));
        }
        [TestCase(ControlState.Up)] [TestCase(ControlState.Down)]
        public void ForceChangesHeightSmoothlyOutsideBandAndRestKeepsHeight(ControlState channel)
        {
            var flight=new TutorialBandFlight(channel);
            flight.Step(M5Signals.Signal(channel,.8f),.02f);
            Assert.That(flight.Height,Is.InRange(.01f,.2f));
            Assert.That(flight.Distance,Is.Zero);
            float height=flight.Height;
            flight.Step(M5Signals.Signal(ControlState.Rest,0),1f);
            Assert.That(flight.Height,Is.EqualTo(height));
            for(int i=0;i<100&&flight.RingsPassed==0;i++)flight.Step(M5Signals.Signal(channel,.5f),.05f);
            Assert.That(flight.RingsPassed,Is.EqualTo(1));
            Assert.That(flight.BandCenter,Is.EqualTo(.75f));
            float x=flight.Distance;
            flight.Step(M5Signals.Signal(channel,.2f),.05f);
            Assert.That(flight.Distance,Is.EqualTo(x));
            for(int i=0;i<100&&flight.RingsPassed==1;i++)flight.Step(M5Signals.Signal(channel,.75f),.05f);
            Assert.That(flight.RingsPassed,Is.EqualTo(2));
            Assert.That(flight.Channel,Is.EqualTo(channel));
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
