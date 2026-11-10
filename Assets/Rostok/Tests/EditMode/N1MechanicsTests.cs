using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
namespace Rostok.Tests {
 public sealed class N1MechanicsTests {
  [TestCase(DifficultyLevel.Gentle)][TestCase(DifficultyLevel.Normal)][TestCase(DifficultyLevel.Precise)]
  public void FinalFlowerCompletesForEveryInputSourceAndHand(DifficultyLevel difficulty){foreach(bool action3 in new[]{true,false})foreach(var mode in new[]{CoContractionMode.Stand,CoContractionMode.First,CoContractionMode.Latest})foreach(var channel in new[]{ControlState.Up,ControlState.Down}){var sim=M5Signals.Station(3,channel);sim.Spec.Action3Available=action3;sim.Spec.Difficulty=difficulty;sim.Spec.CoContraction=mode;M5Signals.Feed(sim,ControlState.Rest,.8f);Assert.That(sim.FinaleStarted,Is.True);Assert.That(sim.ActiveForceChannel,Is.EqualTo(channel==ControlState.Up?1:2));for(int n=0;n<500&&!sim.Finished;n++)sim.Step(M5Signals.Pilot(sim),.02f);Assert.That(sim.Finished,Is.True);Assert.That(sim.FinaleProgress,Is.EqualTo(1));}}
  [TestCase(.5f)][TestCase(2f)] public void CalibratedEmgAndTouchMappingUseNormalizedIntensity(float sensitivity){foreach(int kind in new[]{0,1,2,3}){var sim=M5Signals.Station(kind);var settings=new ChannelSettings{Threshold1=.4f,Threshold2=.4f,Hysteresis=.04f,Sensitivity=sensitivity,SmoothingSeconds=0,MinActivationSeconds=0};var processor=new SignalProcessor(settings);
   for(int i=0;i<1000;i++){
    int ch=sim.ActiveForceChannel==0?1:sim.ActiveForceChannel;float force=sim.ActiveForceChannel==0?.5f:(sim.ForceBandMin+sim.ForceBandMax)*.5f;
    float off=(ch==1?settings.Threshold1:settings.Threshold2)-settings.Hysteresis;float amplitude=off+force/sensitivity*(1-off);
    sim.Step(processor.Step(new SignalFrame(ch==1?amplitude:0,ch==2?amplitude:0),.02f),.02f);
    if(i>5&&sim.CurrentMode==RostokMode.Flight)break;
   }Assert.That(sim.CurrentMode,Is.EqualTo(RostokMode.Flight));}}
  [TestCase(DifficultyLevel.Gentle)][TestCase(DifficultyLevel.Normal)][TestCase(DifficultyLevel.Precise)]public void FinalFlowerCannotDeadlockOnIdleRegardlessOfActionThree(DifficultyLevel difficulty){foreach(bool action3 in new[]{true,false}){var sim=M5Signals.Station(3);sim.Spec.Difficulty=difficulty;sim.Spec.Action3Available=action3;M5Signals.Feed(sim,ControlState.Rest,6.02f);Assert.That(sim.StationReminderVisible,Is.True);M5Signals.Feed(sim,ControlState.Rest,22);Assert.That(sim.Finished,Is.True);Assert.That(sim.Result.AssistedStations,Is.EqualTo(1));Assert.That(sim.Result.Stars,Is.EqualTo(1));}}
 }
}
