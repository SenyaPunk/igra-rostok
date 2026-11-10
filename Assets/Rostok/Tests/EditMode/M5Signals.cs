using System;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
namespace Rostok.Tests {
 public static class M5Signals {
  public const float Dt=.02f;
  public static ProcessedSignal Signal(ControlState state,float force=.5f) { bool a=state==ControlState.Up||state==ControlState.Both,b=state==ControlState.Down||state==ControlState.Both;return new ProcessedSignal(a?force:0,b?force:0,a,b,state,a?force:0,b?force:0); }
  public static LevelSpec Spec() => new LevelSpec{Id="m5-probe",Difficulty=DifficultyLevel.Normal,Route=new FlightRoute(new[]{(0f,3f),(30f,3f)}),Profile=new DifficultyProfile("","",2f,1.8f,2.6f,.3f,.6f,.5f),GripHoldSeconds=1.2f};
  public static LevelSimulation Station(int kind,ControlState channel=ControlState.Up) {var s=Spec();if(kind==0)s.GripSpots.Add(new GripSpot(0,2.2f){Channel=channel});else if(kind==1)s.Sluices.Add(new Sluice(.55f,.4f,.65f,1.2f,channel));else {s.Flowers.Add(new Flower(0,3,.4f,.65f,1.2f){Channel=channel});if(kind==3){s.FinalFlowerIndex=0;s.FinaleHoldSeconds=1.2f;s.FinaleFirstChannel=channel;}}return new LevelSimulation(s);}
  public static void Feed(LevelSimulation sim,ControlState state,float seconds,float force=.5f) {for(int i=0;i<(int)Math.Round(seconds/Dt);i++)sim.Step(Signal(state,force),Dt);}
  public static ProcessedSignal Pilot(LevelSimulation sim) {
   if(sim.ActiveForceChannel>0)return Signal(sim.ActiveForceChannel==1?ControlState.Up:ControlState.Down,(sim.ForceBandMin+sim.ForceBandMax)*.5f);
   var spec=sim.Spec;float x=sim.Flight.X,ahead=Math.Min(spec.FinishX,x+spec.Profile.ForwardSpeed*sim.ForwardSpeedScale*Dt),desired=spec.Route.CenterAt(ahead),nearest=float.PositiveInfinity,targetY=desired;
   for(int i=0;i<spec.GripSpots.Count;i++){var v=spec.GripSpots[i];if(!sim.GripTaken[i]&&!sim.GripMissed[i]&&v.X>=x&&v.X<nearest){nearest=v.X;targetY=v.Y+LevelSimulation.GripHoverOffset;}}
   for(int i=0;i<spec.Flowers.Count;i++){var v=spec.Flowers[i];if(!sim.FlowerWatered[i]&&!sim.IsFlowerMissed(i)&&v.X>=x&&v.X<nearest){nearest=v.X;targetY=v.Y;}}
   if(nearest-x<3.2f)desired=targetY;
   float allowed=spec.Profile.CorridorHalfHeight-FlightModel.RobotRadius,center=spec.Route.CenterAt(ahead);desired=Math.Max(center-allowed*.96f,Math.Min(center+allowed*.96f,desired));
   float velocity=(desired-sim.Flight.Y)/Dt;
   if(Math.Abs(velocity)<.001f)return Signal(ControlState.Rest);
   return Signal(velocity>0?ControlState.Up:ControlState.Down,Math.Min(1,Math.Abs(velocity)/spec.Profile.VerticalSpeed));
  }
  public static LevelSimulation Play(LevelSpec spec) {var sim=new LevelSimulation(spec);for(int i=0;i<20000&&!sim.Finished;i++)sim.Step(Pilot(sim),Dt);return sim;}
 }
}
