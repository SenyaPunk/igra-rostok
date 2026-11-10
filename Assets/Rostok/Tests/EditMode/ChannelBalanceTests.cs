using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class ChannelBalanceTests
    {
        [Test] public void ForceFlightRequiresThreeRingsAndBothChannels()
        {
            var runner = new TutorialRunner(ControlTerms.Emg.Lessons); runner.Begin(2, "band");
            var profile = DifficultyProfile.For(DifficultyLevel.Gentle);
            for(int ring=0;ring<3;ring++) {
                Assert.AreEqual(ring,runner.StrengthFlight.RingsPassed);
                var channel=ring<2?ControlState.Up:ControlState.Down;
                Assert.AreEqual(channel,runner.Current.Channel);
                float saved=runner.Progress;
                runner.Step(M5Signals.Signal(ControlState.Rest,0),2,1f,profile);
                Assert.AreEqual(saved,runner.Progress);
                TutorialEvent e=TutorialEvent.None;
                for(int i=0;i<20;i++) e=runner.Step(M5Signals.Signal(channel,runner.StrengthFlight.BandCenter),2,.1f,profile);
                if(ring==2) Assert.AreEqual(TutorialEvent.LessonCompleted,e);
            }
            Assert.AreEqual(6f,runner.StrengthFlight.Distance,.001f);
            Assert.AreEqual(ControlState.Up, ControlTerms.Emg.Lessons.Find(l=>l.Id=="band").Channel);
        }
        [TestCase(ControlState.Up)] [TestCase(ControlState.Down)]
        public void ForceFlightStopsOutsideBandAndKeepsPassedRings(ControlState first)
        {
            var flight=new TutorialBandFlight(first);
            for(int i=0;i<20;i++)flight.Step(M5Signals.Signal(first,.45f),.1f);
            Assert.AreEqual(1,flight.RingsPassed);
            float x=flight.Distance;
            flight.Step(M5Signals.Signal(first,.2f),5f);
            flight.Step(M5Signals.Signal(first==ControlState.Up?ControlState.Down:ControlState.Up,.62f),5f);
            Assert.AreEqual(x,flight.Distance);
            for(int i=0;i<20;i++)flight.Step(M5Signals.Signal(first,.62f),.1f);
            Assert.AreEqual(2,flight.RingsPassed);
            Assert.AreNotEqual(first,flight.Channel);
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
