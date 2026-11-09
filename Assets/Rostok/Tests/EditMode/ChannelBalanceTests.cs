using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class ChannelBalanceTests
    {
        [Test] public void ForceLessonRequiresBothChannelsAndKeepsFirstHalfProgress()
        {
            var runner = new TutorialRunner(ControlTerms.Emg.Lessons); runner.Begin(2, "band");
            var profile = DifficultyProfile.For(DifficultyLevel.Gentle);
            var up = new ProcessedSignal(.4f,0,true,false,ControlState.Up,.4f,0);
            var down = new ProcessedSignal(0,.4f,false,true,ControlState.Down,0,.4f);
            for(int i=0;i<16;i++) runner.Step(up,2,.1f,profile);
            Assert.IsTrue(runner.BandSecondHalf); Assert.AreEqual(ControlState.Down, runner.Current.Channel);
            Assert.Less(runner.Progress, 1f);
            runner.Step(up,2,1f,profile); Assert.AreEqual(.5f, runner.Progress);
            TutorialEvent e = TutorialEvent.None;
            for(int i=0;i<16;i++) e = runner.Step(down,2,.1f,profile);
            Assert.AreEqual(TutorialEvent.LessonCompleted,e);
            Assert.AreEqual(ControlState.Up, ControlTerms.Emg.Lessons.Find(l=>l.Id=="band").Channel);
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
