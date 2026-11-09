using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
namespace Rostok.Tests {
 public sealed class M5NoticeTests {
  [TestCase(0)][TestCase(1)][TestCase(2)] public void HelpWidensBandAndLeavingRequiresRelease(int kind){var sim=M5Signals.Station(kind);M5Signals.Feed(sim,ControlState.Down,7f,.95f);float width=sim.ForceBandMax-sim.ForceBandMin;M5Signals.Feed(sim,ControlState.Down,13.1f,.95f);Assert.That(sim.ForceBandMax-sim.ForceBandMin,Is.GreaterThan(width));Assert.That(sim.StationLeaveOffered,Is.True);M5Signals.Feed(sim,ControlState.Down,1f,.95f);Assert.That(sim.ActiveForceChannel,Is.EqualTo(1));M5Signals.Feed(sim,ControlState.Rest,.1f);Assert.That(sim.AwaitingRelease,Is.True);}
  [Test] public void IdleOfferNeverMovesRobotWithoutRelease(){var sim=M5Signals.Station(0);M5Signals.Feed(sim,ControlState.Rest,30f);Assert.That(sim.ActiveForceChannel,Is.EqualTo(1));Assert.That(sim.StationLeaveOffered,Is.True);Assert.That(sim.Result.CapsulesMissed,Is.Zero);}
  [Test] public void HeldInputCannotThrowRobotAfterSuccess(){var a=M5Signals.Station(0);var b=M5Signals.Station(0);M5Signals.Feed(a,ControlState.Up,1.6f);M5Signals.Feed(b,ControlState.Up,1.6f);M5Signals.Feed(a,ControlState.Up,.5f,1);M5Signals.Feed(b,ControlState.Down,.5f,1);Assert.That(a.AwaitingRelease,Is.True);Assert.That(a.Flight.Y,Is.EqualTo(b.Flight.Y).Within(.0001f));}
  [TestCase(0,.9f)][TestCase(0,3f)][TestCase(0,5f)][TestCase(2,.9f)][TestCase(2,3f)][TestCase(2,5f)]public void FirstItemDocksAtEveryHeight(int kind,float y){var sim=M5Signals.Station(kind);sim.Flight.Teleport(sim.Flight.X,y);M5Signals.Feed(sim,ControlState.Rest,.02f);Assert.That(sim.ActiveForceChannel,Is.EqualTo(1));}
  [TestCase(5,0,1)][TestCase(0,5,1)][TestCase(5,5,3)]public void BothGoalsCountInStars(int seeds,int flowers,int expected){var r=new LevelResult{SeedsTotal=5,FlowersTotal=5,SeedsCollected=seeds,FlowersWatered=flowers,WateringAccuracy=1};r.CalculateStars();Assert.That(r.Stars,Is.EqualTo(expected));}
 }
}
