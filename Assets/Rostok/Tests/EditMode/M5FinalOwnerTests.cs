using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
namespace Rostok.Tests {
 public class M5FinalOwnerTests {
  [Test] public void FlowerHintReplacesWallAndExpiredWallNeverReturns(){
   var hints=new HintPrioritySlot();Assert.That(hints.Request("wall",1,0,3),Is.True);
   Assert.That(hints.Request("flower",2,.5f,1),Is.True);
   Assert.That(hints.Key,Is.EqualTo("flower"));
   Assert.That(hints.Request("wall",1,.6f,3),Is.False);
   hints.Remove("flower");Assert.That(hints.Key,Is.Null);
   hints.Request("wall",1,10,3);hints.Expire(13);Assert.That(hints.Key,Is.Null);
  }
  [TestCase(ControlState.Up)][TestCase(ControlState.Down)]
  public void FinaleNeedsThreeAlternatingStagesAndEmitsGrowth(ControlState first){
   var spec=M5Signals.Spec();spec.FinaleFirstChannel=first;spec.FinalFlowerIndex=0;spec.FinaleHoldSeconds=.8f;
   spec.Flowers.Add(new Flower(0,3,.3f,.6f,.8f));var sim=new LevelSimulation(spec);var stages=new List<int>();
   sim.FinaleStageCompleted+=stages.Add;sim.Step(M5Signals.Signal(ControlState.Rest),.02f);
   for(int stage=0;stage<3;stage++){
    Assert.That(sim.FinaleStagesCompleted,Is.EqualTo(stage));
    var expected=stage==1?(first==ControlState.Up?ControlState.Down:ControlState.Up):first;
    Assert.That(sim.ActiveForceChannel,Is.EqualTo(expected==ControlState.Up?1:2));
    float mid=(sim.ForceBandMin+sim.ForceBandMax)*.5f;
    if(stage>0){
     Assert.That(sim.FinaleReadyToWater,Is.False);
     M5Signals.Feed(sim,expected,.7f,mid);
     Assert.That(sim.FinaleTravelProgress,Is.InRange(.7f,.9f));
     Assert.That(sim.ForceProgress,Is.Zero,"No watering during the flight to the next side");
     M5Signals.Feed(sim,expected,.3f,mid);
     Assert.That(sim.FinaleTravelProgress,Is.EqualTo(1f));
     Assert.That(sim.FinaleReadyToWater,Is.False,"The visor turns for 0.35 s after arrival");
     Assert.That(sim.ForceProgress,Is.Zero,"No watering while turning");
    }
    while(sim.FinaleStagesCompleted==stage)sim.Step(M5Signals.Signal(expected,mid),.02f);
    Assert.That(sim.FinaleProgress,Is.EqualTo((stage+1)/3f).Within(.001f));
    Assert.That(sim.FlowerWatered[0],Is.EqualTo(stage==2));
   }
   CollectionAssert.AreEqual(new[]{1,2,3},stages);Assert.That(sim.Result.FlowersWatered,Is.EqualTo(1));
  }
  [TestCase(DifficultyLevel.Gentle,0)][TestCase(DifficultyLevel.Normal,0)][TestCase(DifficultyLevel.Precise,0)]
  [TestCase(DifficultyLevel.Gentle,1)][TestCase(DifficultyLevel.Normal,1)][TestCase(DifficultyLevel.Precise,1)]
  [TestCase(DifficultyLevel.Gentle,2)][TestCase(DifficultyLevel.Normal,2)][TestCase(DifficultyLevel.Precise,2)]
  public void DockIsSmoothForEveryObjectAndMode(DifficultyLevel mode,int kind){
   var sim=M5Signals.Station(kind);sim.Spec.Difficulty=mode;sim.Flight.Teleport(-.45f,4.5f);
   var beforeX=sim.Flight.X;var beforeY=sim.Flight.Y;
   sim.Step(M5Signals.Signal(ControlState.Rest),.02f);
   Assert.That(Math.Abs(sim.Flight.X-beforeX),Is.LessThan(.1f));Assert.That(Math.Abs(sim.Flight.Y-beforeY),Is.LessThan(.1f));
   M5Signals.Feed(sim,ControlState.Rest,.35f);Assert.That(sim.StationDockProgress,Is.InRange(.4f,.6f));
   M5Signals.Feed(sim,ControlState.Rest,.45f);Assert.That(sim.StationDockProgress,Is.EqualTo(1f));
  }
 }
}
