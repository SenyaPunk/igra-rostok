using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using Rostok.UI;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
namespace Rostok.Gameplay {
 public sealed partial class DebugCapture {
  [Serializable]sealed class M5Event{public string room,action;public float elapsed,roomTime,x;public int channel;}
  [Serializable]sealed class M5Report{public string method="Real source amplitudes and processed signals; no teleport or completion writes";public List<M5Event> timeline=new List<M5Event>();public List<RcLevelTiming> rooms=new List<RcLevelTiming>();}
  [Serializable] sealed class M7StrengthFrame { public int ring,channel; public bool mirrored; public float force,height,speed,x; public string side,instruction; }
  readonly M5Report _m5Report=new M5Report();
  bool _m5Touch, _m5RealChannels;
  IEnumerator RunM5(){
   var app=RostokApp.Instance;var args=Environment.GetCommandLineArgs();
   if(Array.IndexOf(args,"-rostokM7High")>=0)app.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
   _m5Touch=Array.IndexOf(args,"-rostokM5Touch")>=0;
   bool pattern=Array.IndexOf(args,"-rostokM5Pattern")>=0;
   app.Settings.Source=pattern?SignalSourceKind.PatternStreamEmulator:SignalSourceKind.ChannelEmulator;
   app.Settings.PatternGestures=Array.IndexOf(args,"-rostokM5Pattern2")>=0?2:6;
   app.Settings.Difficulty=Array.IndexOf(args,"-rostokM5Precise")>=0?DifficultyLevel.Precise:Array.IndexOf(args,"-rostokM5Gentle")>=0?DifficultyLevel.Gentle:DifficultyLevel.Normal;
   app.Settings.HealthyHand=Array.IndexOf(args,"-rostokM5Left")>=0?HealthyHand.Left:HealthyHand.Right;app.Settings.CoContraction=CoContractionMode.Stand;app.Settings.Channels=new ChannelSettings();app.SaveSettings();
   _m5RealChannels=!pattern&&!_m5Touch;_selectedSourceMode=true;
   app.Signals.UseSource(pattern?(ISignalSource)app.Signals.PatternStream:app.Signals.Emulator);
   if(Array.IndexOf(args,"-rostokM5Final")>=0){yield return RunM5Final();yield break;}
   if(Array.IndexOf(args,"-rostokM5Tutorial")>=0){yield return M5Tutorial();yield break;}
   foreach(string id in LevelCatalog.Ids){
    if(Array.IndexOf(args,"-rostokM5Heart")>=0&&id!="greenhouse-heart")continue;
    var previous=FindFirstObjectByType<LevelController>();
    LevelSession.SelectedId=id;LevelSession.ShowSelection=false;SceneManager.LoadScene("Level");
    yield return null;
    yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>()!=previous,10,"M5 level scene");
    var controller=FindFirstObjectByType<LevelController>();
    yield return Until(()=>controller.Simulation!=null&&controller.Spec.Id==id,10,"M5 level initialized");
    if(HintOverlay.Active) { yield return Until(()=>HintOverlay.Active&&HintOverlay.Active.Ready,15,"M5 room intro cycle"); yield return M5ATapElement(FindFirstObjectByType<UiRoot>().Root.Q<Button>("begin-flight")); }
    yield return Until(()=>controller.IsPlaying,4,"M5 room started");
    yield return M5PlayRoom(controller,id);
    if(Array.IndexOf(args,"-rostokM5First")>=0||Array.IndexOf(args,"-rostokM5ReminderOnly")>=0)break;
   }
   File.WriteAllText(Path.Combine(_folder,"m5-timeline.json"),JsonUtility.ToJson(_m5Report,true));
  }
  void M5SetSignal(ControlState state,float force){
   if(!_m5Touch){
    if(RostokApp.Instance.Signals.Source is PatternStreamSource && state!=ControlState.Rest){
     var st=RostokApp.Instance.Settings.Channels;float off=(state==ControlState.Up?st.Threshold1:st.Threshold2)-st.Hysteresis;
     float raw=off+force/st.Sensitivity*(1f-off),lo=0f,hi=1f;
     for(int i=0;i<16;i++){float u=(lo+hi)*.5f,ext=.005f+.99f*u,sum=ext+.025f+Mathf.Max(.005f,1-ext),confidence=ext/sum,margin=(ext-.005f)/sum;
      float decoded=Mathf.Clamp01((confidence-.35f)/.65f)*(.4f+.6f*margin);if(decoded<raw)lo=u;else hi=u;}
     float intent=(lo+hi)*.5f;SetIntent(state==ControlState.Up?intent:0,state==ControlState.Down?intent:0);return;
    }
    RcSetSignal(state,force);return;
   }
   var ui=FindFirstObjectByType<UiRoot>();
   if(!ui)return;
   _intentUp=_intentDown=0;
   ui.Gauges.DebugTouchForce(state==ControlState.Up?1:state==ControlState.Down?2:0,force);
  }
  IEnumerator M5PlayRoom(LevelController controller,string prefix){
   var sim=controller.Simulation;var spec=controller.Spec;
   float began=Time.unscaledTime,deadline=began+240;
   var captured=new HashSet<string>();string last="";
   bool idleFinal=Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5Idle")>=0;
   while(!sim.Finished&&Time.unscaledTime<deadline){
    if(!_selectedSourceMode)AttachSource();
    Require(controller.IsPlaying,"M5 room left playing unexpectedly");
    string key=sim.CurrentMode+":"+(sim.CurrentMode==RostokMode.Grip?sim.ActiveGripIndex:sim.CurrentMode==RostokMode.Gate?sim.ActiveGateIndex:sim.NearbyFlowerIndex);
    if(key!=last){last=key;_m5Report.timeline.Add(new M5Event{room=prefix,action=key,elapsed=Time.unscaledTime-began,roomTime=sim.Time,x=sim.Flight.X,channel=sim.ActiveForceChannel});}
    if(sim.ActiveForceChannel>0){
     if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5Reminder")>=0&&sim.CurrentMode==RostokMode.Grip&&sim.ActiveGripIndex==1&&sim.StationAge<6.2f)M5SetSignal(ControlState.Rest,0);
     else if(idleFinal&&sim.FinaleStarted){M5SetSignal(ControlState.Rest,0);
      if(sim.StationReminderVisible&&captured.Add("idle-reminder"))yield return Capture(prefix+"_final_idle_06_reminder");
     } else M5SetSignal(sim.ActiveForceChannel==1?ControlState.Up:ControlState.Down,(sim.ForceBandMin+sim.ForceBandMax)*.5f);
     if(sim.StationReminderVisible&&captured.Add(key+"-reminder"))yield return Capture(prefix+"_"+sim.CurrentMode+"_"+(sim.CurrentMode==RostokMode.Grip?sim.ActiveGripIndex:sim.NearbyFlowerIndex)+"_06_reminder");
     if(sim.FirstStation&&sim.StationAge>.4f&&captured.Add(key+"-card"))yield return Capture(prefix+"_"+sim.CurrentMode+"_"+(sim.CurrentMode==RostokMode.Water?sim.NearbyFlowerIndex:0)+"_01_card");
     if(sim.ForceProgress>.15f&&captured.Add(key+"-band"))yield return Capture(prefix+"_"+sim.CurrentMode+"_"+(sim.CurrentMode==RostokMode.Grip?sim.ActiveGripIndex:sim.CurrentMode==RostokMode.Water?sim.NearbyFlowerIndex:sim.ActiveGateIndex)+"_02_band");
    } else {
     M5TrackRoute(sim);
     float dx=sim.UpcomingStationX-sim.Flight.X;
     if(prefix=="seed-hall"&&sim.Result.SeedsGripped==0&&dx<sim.Profile.ForwardSpeed*4&&captured.Add("approach"))yield return Capture("seed-hall_first_01_approach");
     if(prefix=="seed-hall"&&sim.Result.SeedsGripped==0&&dx<sim.Profile.ForwardSpeed*2&&captured.Add("slow"))yield return Capture("seed-hall_first_02_highlight");
    }
    if(sim.Result.SeedsGripped==1&&captured.Add("success")){M5SetSignal(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.2f);yield return Capture(prefix+"_first_05_seed_taken");}
    if(sim.Result.SeedsGripped==1&&sim.CurrentMode==RostokMode.Flight&&sim.Flight.X>spec.GripSpots[0].X+2&&captured.Add("flight")){yield return Capture(prefix+"_first_06_flight");if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5First")>=0)yield break;}
    if((Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5ReminderOnly")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5Quick")>=0)&&sim.Result.SeedsGripped>=2&&sim.CurrentMode==RostokMode.Flight){yield return Capture(prefix+"_second_success");yield break;}
    if(((prefix=="water-channels"&&sim.CurrentMode==RostokMode.Gate)||(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5Quick")>=0&&sim.CurrentMode==RostokMode.Grip&&sim.ActiveGripIndex==1))&&sim.StationAge>.3f&&captured.Add("pause")){
     M5SetSignal(ControlState.Rest,0);yield return M5ATapElement(Read<Button>(controller,"_pauseButton"));yield return new WaitForSecondsRealtime(.3f);BlurPauseButton();
     yield return Capture("water-channels_pause_icons_hidden");
     foreach(var icon in FindObjectsByType<WorldHintIcon>(FindObjectsSortMode.None)){var element=Read<VisualElement>(icon,"_icon");Require(WorldHintIcon.Suppressed&&(element==null||element.resolvedStyle.opacity<.01f),"World icons visible over pause");}
     // The same public button used by a phone tap resumes this controlled pause.
     yield return M5ATapRow(Read<TagList>(controller,"_choices"),"Продолжить");
     yield return Until(()=>controller.IsPlaying,4,"M5 resume");
    }
    yield return null;
   }
   M5SetSignal(ControlState.Rest,0);
   if(idleFinal&&sim.FinaleStarted){Require(sim.Result.AssistedStations==1&&sim.Result.Stars==1,"M5 final idle safety");}
   if(RostokApp.Instance.Signals.Source is PatternStreamSource)Require(RostokApp.Instance.Signals.PatternStream.Decoder.PacketsAccepted>0,"M5 did not use pattern packets");
   Require(sim.Finished,"M5 room failed: "+prefix+" x="+sim.Flight.X+" mode="+sim.CurrentMode);
   Require(sim.Result.SeedsGripped==spec.GripSpots.Count&&sim.Result.CapsulesMissed==0,"M5 missed seed");
   Require(sim.Result.FlowersWatered==spec.Flowers.Count&&sim.Result.FlowersMissed==0,"M5 missed flower");
   Require(sim.Result.GatesOpened==spec.Sluices.Count,"M5 gate incomplete");
   // Wall contacts are a measured result of noisy source input; collection and completion are required.
   _m5Report.rooms.Add(new RcLevelTiming{id=prefix,seconds=Time.unscaledTime-began,seeds=sim.Result.SeedsCollected,seedsTotal=sim.Result.SeedsTotal,gripped=sim.Result.SeedsGripped,gates=sim.Result.GatesOpened,flowers=sim.Result.FlowersWatered,wallBumps=sim.Result.WallBumps,firstChannelSeconds=sim.Result.Channel1Seconds,secondChannelSeconds=sim.Result.Channel2Seconds});
   if(sim.FinaleStarted){yield return Until(()=>controller.PhaseName=="Finale",15,"M5 finale presentation");yield return new WaitForSecondsRealtime(1);yield return Capture(prefix+"_finale");}
   yield return Until(()=>controller.PhaseName=="Results",20,"M5 results");yield return Capture(prefix+"_results");
   File.WriteAllText(Path.Combine(_folder,"m5-timeline.json"),JsonUtility.ToJson(_m5Report,true));
  }
  void M5TrackRoute(LevelSimulation sim){
   var spec=sim.Spec;float x=sim.Flight.X,ahead=Mathf.Min(spec.FinishX,x+spec.Profile.ForwardSpeed*sim.ForwardSpeedScale*.18f),desired=spec.Route.CenterAt(ahead),nearest=float.PositiveInfinity,targetY=desired;
   for(int i=0;i<spec.GripSpots.Count;i++){var v=spec.GripSpots[i];if(!sim.GripTaken[i]&&!sim.GripMissed[i]&&v.X>=x&&v.X<nearest){nearest=v.X;targetY=v.Y+LevelSimulation.GripHoverOffset;}}
   for(int i=0;i<spec.Flowers.Count;i++){var v=spec.Flowers[i];if(!sim.FlowerWatered[i]&&!sim.IsFlowerMissed(i)&&v.X>=x&&v.X<nearest){nearest=v.X;targetY=v.Y;}}
   bool approach=nearest-x<3.2f;if(approach)desired=targetY;
   float allowed=spec.CorridorHalfHeightAt(ahead)-FlightModel.RobotRadius,center=spec.Route.CenterAt(ahead);desired=Mathf.Clamp(desired,center-allowed*.85f,center+allowed*.85f);
   float slope=approach?0:(spec.Route.CenterAt(Mathf.Min(spec.FinishX,ahead+.1f))-spec.Route.CenterAt(ahead))/.1f;
   float velocity=slope*spec.Profile.ForwardSpeed*sim.ForwardSpeedScale+(desired-sim.Flight.Y)*4f;
   M5SetSignal(Mathf.Abs(velocity)<.06f?ControlState.Rest:velocity>0?ControlState.Up:ControlState.Down,Mathf.Min(1,Mathf.Abs(velocity)/spec.Profile.VerticalSpeed));
  }
  float _tutorialBandCenter(TutorialRunner runner)=>runner.StrengthFlight.BandCenter;
  IEnumerator M5Tutorial(){
   SceneManager.LoadScene("Tutorial");yield return Until(()=>FindFirstObjectByType<TutorialController>(),10,"M5 tutorial");yield return new WaitForSecondsRealtime(.5f);AttachSource();yield return Capture("tutorial_intro");RcSetSignal(ControlState.Up,.7f);yield return new WaitForSecondsRealtime(.25f);RcSetSignal(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.3f);
   var controller=FindFirstObjectByType<TutorialController>();var runner=Read<TutorialRunner>(controller,"_tutorial");var seen=new HashSet<string>();
   float deadline=Time.unscaledTime+240;
   while(Time.unscaledTime<deadline){AttachSource();var phase=Read<object>(controller,"_phase").ToString();var flight=Read<FlightModel>(controller,"_flight");
    if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM7StrengthOnly")>=0 && phase=="LessonDone" && runner.Current?.Kind==LessonKind.StrengthFlight) {
     Require(runner.StrengthFlight.RingsPassed==4 && seen.Contains("ring-0") && seen.Contains("ring-1") && seen.Contains("ring-2") && seen.Contains("ring-3"),"All four strength rings captured");
     SetIntent(0,0);yield break;
    }
    if(phase=="Results")break;
    if(phase=="LessonDone"&&seen.Add("success"))yield return Capture("tutorial_success");
    if(phase=="Paused"){SetIntent(0,0);yield return new WaitForSecondsRealtime(.4f);yield return M5ATapRow(Read<TagList>(controller,"_pauseList"),"Продолжить");yield return new WaitForSecondsRealtime(.2f);continue;}
    if(phase=="Lesson" && Read<bool>(controller,"_startRelease")){RcSetSignal(ControlState.Rest,0);yield return null;continue;}
    if(phase=="Lesson"){
     var l=runner.Current;
     if(l.Kind==LessonKind.StrengthFlight && runner.StrengthFlight.RingProgress>.32f && seen.Add("ring-"+runner.StrengthFlight.RingIndex)) {
      int ring=runner.StrengthFlight.RingIndex;
      int channel=runner.StrengthFlight.Channel==ControlState.Up?1:2;
      Require(ControlTerms.GaugeSide(channel)==(ring%2==0?"правую":"левую"),"Physical strength gauge side "+ring);
      Require(l.Instruction.Contains(ring%2==0?"поднимется":"опустится"),"Strength direction copy "+ring);
      var gauges=FindFirstObjectByType<UiRoot>().Gauges;
      var active=gauges.Q<VisualElement>(className:channel==1?"gauge--up":"gauge--down");
      var inactive=gauges.Q<VisualElement>(className:channel==1?"gauge--down":"gauge--up");
      Require(active.ClassListContains("gauge--force-active") && inactive.ClassListContains("gauge--force-muted"),"Strength gauge emphasis "+ring);
      var signal=RostokApp.Instance.Signals.Current;
      var evidence=new M7StrengthFrame {ring=ring+1,channel=channel,mirrored=ControlTerms.GaugeMirrored,force=channel==1?signal.Intensity1:signal.Intensity2,height=runner.StrengthFlight.Height,speed=runner.StrengthFlight.VerticalVelocity,x=runner.StrengthFlight.Distance,side=ControlTerms.GaugeSide(channel),instruction=l.Instruction};
      File.AppendAllText(Path.Combine(_folder,"strength-rings.jsonl"),JsonUtility.ToJson(evidence)+"\n");
      yield return Capture("tutorial_strength_ring_"+(ring+1));
     }
     if(seen.Add(l.Id)){yield return new WaitForSecondsRealtime(.3f);yield return Capture("tutorial_"+runner.Index+"_"+l.Id);}
     switch(l.Kind){case LessonKind.Explore:RcSetSignal(l.Channel,.65f);break;case LessonKind.ReachHeight:if(Read<bool>(controller,"_heightReached"))RcSetSignal(ControlState.Rest,0);else SteerTo(flight,runner.TargetY,1.2f);break;case LessonKind.HoldRest:SetIntent(0,0);if(l.Id=="both"&&runner.PresentationElapsed>=runner.MinimumPresentationSeconds)SubmitPauseButton();break;
      case LessonKind.StrengthFlight:RcSetSignal(l.Channel,_tutorialBandCenter(runner));break;
      case LessonKind.HoldBand:RcSetSignal(l.Channel,(Read<DifficultyProfile>(controller,"_profile").BandMin+Read<DifficultyProfile>(controller,"_profile").BandMax)*.5f);break;
      case LessonKind.Grip:RcSetSignal(ControlState.Down,.525f);break;
      case LessonKind.CoActivationDemo:RcSetSignal(runner.Progress>=.5f?ControlState.Rest:ControlState.Both,.7f);break;
      case LessonKind.Deliver:SteerTo(flight,flight.Route.CenterAt(Mathf.Min(flight.Route.Length,flight.X+.55f)),1.4f);break;}
    }else SetIntent(0,0);yield return null;
   }
   Require(Read<object>(controller,"_phase").ToString()=="Results","M5 tutorial stuck at "+runner.Current?.Id);SetIntent(0,0);yield return Capture("tutorial_results");yield return M5ATapRow(Read<TagList>(controller,"_resultsList"),"Дальше");yield return new WaitForSecondsRealtime(.5f);yield return Capture("tutorial_mode_vector");
  }
 }
}
