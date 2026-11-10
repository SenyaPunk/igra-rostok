using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
namespace Rostok.Tests {
 public sealed class GripMechanicsTests {
  [TestCase(true,CoContractionMode.Stand)][TestCase(false,CoContractionMode.Stand)][TestCase(true,CoContractionMode.First)][TestCase(true,CoContractionMode.Latest)]
  public void EnteringRingDocksWithoutAnyModeCommand(bool action3,CoContractionMode mode){var s=M5Signals.Spec();s.Action3Available=action3;s.CoContraction=mode;s.GripSpots.Add(new GripSpot(0,2.2f));var sim=new LevelSimulation(s);M5Signals.Feed(sim,ControlState.Up,.02f);Assert.That(sim.CurrentMode,Is.EqualTo(RostokMode.Grip));Assert.That(sim.GripProgress,Is.Zero);}
  [TestCase(ControlState.Up)][TestCase(ControlState.Down)] public void OnlyTheLevelSelectedChannelTakesSeed(ControlState channel){var sim=M5Signals.Station(0,channel);M5Signals.Feed(sim,channel==ControlState.Up?ControlState.Down:ControlState.Up,1);Assert.That(sim.Result.SeedsGripped,Is.Zero);M5Signals.Feed(sim,channel,1.2f);Assert.That(sim.Result.SeedsGripped,Is.EqualTo(1));M5Signals.Feed(sim,channel,2);Assert.That(sim.Result.SeedsGripped,Is.EqualTo(1));}
  [Test] public void ProgressAccumulatesAcrossExcursionsWithoutCracking(){var sim=M5Signals.Station(0);M5Signals.Feed(sim,ControlState.Rest,.8f);M5Signals.Feed(sim,ControlState.Up,.6f);float before=sim.GripProgress;M5Signals.Feed(sim,ControlState.Up,1,.95f);Assert.That(sim.GripProgress,Is.EqualTo(before));Assert.That(sim.Result.CapsuleCracks,Is.Zero);M5Signals.Feed(sim,ControlState.Up,.6f);Assert.That(sim.GripTaken[0],Is.True);Assert.That(sim.CleanHolds,Is.Zero);}
  [Test] public void ContinuousInBandEarnsOneCleanBonus(){var sim=M5Signals.Station(0);M5Signals.Feed(sim,ControlState.Rest,.8f);M5Signals.Feed(sim,ControlState.Up,1.2f);Assert.That(sim.CleanHolds,Is.EqualTo(1));Assert.That(sim.Result.Score,Is.EqualTo(100));Assert.That(sim.LastStationClean,Is.True);}
  [Test] public void FlyingOutsideRingMissesCapsuleOnce(){var s=M5Signals.Spec();s.GripSpots.Add(new GripSpot(-5,2.2f,.6f));s.GripSpots.Add(new GripSpot(3,1.3f,.6f));var sim=new LevelSimulation(s);sim.GripTaken[0]=true;M5Signals.Feed(sim,ControlState.Rest,8);Assert.That(sim.GripMissed[1],Is.True);Assert.That(sim.Result.CapsulesMissed,Is.EqualTo(1));Assert.That(sim.Result.WallBumps,Is.Zero);}
  [Test] public void ShortBothCannotExitOrEnterMode(){var sim=M5Signals.Station(0);M5Signals.Feed(sim,ControlState.Both,.3f);M5Signals.Feed(sim,ControlState.Rest,.02f);Assert.That(sim.CurrentMode,Is.EqualTo(RostokMode.Grip));Assert.That(sim.GripProgress,Is.Zero);}
  [Test] public void PauseStillWorksWhileDocked(){var sim=M5Signals.Station(0);M5Signals.Feed(sim,ControlState.Both,2);Assert.That(sim.IsPaused,Is.True);float x=sim.Flight.X,y=sim.Flight.Y;M5Signals.Feed(sim,ControlState.Up,1);Assert.That(sim.Flight.X,Is.EqualTo(x));Assert.That(sim.Flight.Y,Is.EqualTo(y));sim.Resume();Assert.That(sim.CurrentMode,Is.EqualTo(RostokMode.Grip));}
 }
}
