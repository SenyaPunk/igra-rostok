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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
namespace Rostok.Gameplay {
 public sealed partial class DebugCapture {
  bool _m5NativeFlow;
  readonly bool[] _m5Fingers=new bool[2];
  readonly Vector2[] _m5FingerPoints=new Vector2[2];
  void M5NativeAmplitudes(float up,float down){
   var ui=FindFirstObjectByType<UiRoot>();if(!ui)return;
   if(_m5Screen==null)_m5Screen=InputSystem.AddDevice<Touchscreen>();
   var root=ui.Root.worldBound;var settings=RostokApp.Instance.Settings.Channels;
   bool precision=Read<bool>(ui.Gauges,"_precisionMode");
   // Do not let a new contact reuse a released Touchscreen slot in the same input update.
   bool releasing=(_m5Fingers[0]&&up<=.001f)||(_m5Fingers[1]&&down<=.001f);
   for(int i=0;i<2;i++){
    float amplitude=i==0?up:down;bool on=amplitude>.001f;
    if(on&&!_m5Fingers[i]&&releasing)continue;
    var gauge=ui.Gauges.Q<VisualElement>(className:i==0?"gauge--up":"gauge--down");
    var tube=gauge.Q<VisualElement>(className:"gauge__tube");if(!(tube.worldBound.height>1))continue;
    float off=(i==0?settings.Threshold1:settings.Threshold2)-settings.Hysteresis;
    float level=precision?Mathf.Clamp01((amplitude-off)/(1-off)*settings.Sensitivity):Mathf.Clamp01(amplitude);
    // Land inside the tube, then slide. A Begin exactly on the rounded rim can miss hit testing.
    var bounds=CapsuleGaugeVisual.LiquidBounds(tube.contentRect.size,on && !_m5Fingers[i] ? .5f : level);
    Vector2 panel=new Vector2(tube.worldBound.center.x,tube.worldBound.y+bounds.yMin);
    Vector2 point=new Vector2((panel.x-root.x)/root.width*Screen.width,Screen.height-(panel.y-root.y)/root.height*Screen.height);
    if(on||_m5Fingers[i])InputSystem.QueueStateEvent(_m5Screen,new TouchState{touchId=301+i,phase=on?(_m5Fingers[i]?UnityEngine.InputSystem.TouchPhase.Moved:UnityEngine.InputSystem.TouchPhase.Began):UnityEngine.InputSystem.TouchPhase.Ended,position=on?point:_m5FingerPoints[i]});
    _m5Fingers[i]=on;_m5FingerPoints[i]=point;
   }
  }
  IEnumerator RunM5Final(){
   var args=Environment.GetCommandLineArgs();bool matrix=Array.IndexOf(args,"-rostokM5SourceOnly")>=0;
   bool heartOnly=Array.IndexOf(args,"-rostokM7HeartOnly")>=0;
   _m5NativeFlow=Array.IndexOf(args,"-rostokM5Native")>=0;
   if(_m5NativeFlow){_m5Touch=false;_m5RealChannels=false;}
   if(Array.IndexOf(args,"-rostokM5ReleaseCheck")>=0){yield return M5ReleaseCheck();yield break;}
   LevelController.ResetStationLessons();
   var app=RostokApp.Instance;app.Settings.Accessibility.TouchMenus=true;app.SaveSettings();
   if(!matrix&&!heartOnly){
    SceneManager.LoadScene("MainMenu");yield return new WaitForSecondsRealtime(.8f);yield return Capture("final_main_menu");
    if(Array.IndexOf(args,"-rostokM5Menus")>=0){yield return M5FinalMenus();LevelController.ResetStationLessons();}
    yield return M5Tutorial();
    var tutorial=FindFirstObjectByType<TutorialController>();var diagram=Read<VectorScenePlayer>(tutorial,"_modeScene");
    float start=diagram.Elapsed;yield return new WaitForSecondsRealtime(1.1f);
    Require(diagram.Playing&&diagram.Elapsed>start+.3f,"Mode vector preview is not animated");yield return Capture("final_mode_animation");
    yield return M5ATapSign(tutorial.DifficultySigns,(int)app.Settings.Difficulty);
   }
   int roomCount=Array.IndexOf(args,"-rostokM5SeedOnly")>=0?1:3;
   for(int i=heartOnly?2:0;i<roomCount;i++){
    string id=LevelCatalog.Ids[i];var controller=FindFirstObjectByType<LevelController>();
    if(i>0||matrix){LevelSession.SelectedId=id;LevelSession.ShowSelection=false;SceneManager.LoadScene("Level");yield return null;}
    yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().Spec!=null,10,"Final room load");
    controller=FindFirstObjectByType<LevelController>();
    if(!matrix&&controller.PhaseName=="Intro"){
     yield return Capture(id+"_start");
     if(i==0){var cover=FindFirstObjectByType<UiRoot>().Root.Q<VisualElement>("room-start");yield return M5ATapElement(cover);}
    }
    yield return Until(()=>controller.IsPlaying,5,"Final room starts");
    yield return M5FinalRoom(controller,id,matrix);
   }
   if(!matrix&&Array.IndexOf(args,"-rostokM5Last")<0)yield return M5FinalNotice();
   M5SetSignal(ControlState.Rest,0);
   File.WriteAllText(Path.Combine(_folder,"m5-final-timeline.json"),JsonUtility.ToJson(_m5Report,true));
  }
  IEnumerator M5FinalRoom(LevelController controller,string id,bool matrix){
   var sim=controller.Simulation;var spec=controller.Spec;var seen=new HashSet<string>();float began=Time.unscaledTime,deadline=began+260,nextDiagnostic=began+15;string last="";
   while(!sim.Finished&&Time.unscaledTime<deadline){
    Require(controller.IsPlaying,"Unexpected final room state "+controller.PhaseName);
    if(Time.unscaledTime>=nextDiagnostic){nextDiagnostic=Time.unscaledTime+15;var signal=RostokApp.Instance.Signals.Current;Debug.Log($"[M5F-driver] {id} x={sim.Flight.X:F2} y={sim.Flight.Y:F2} mode={sim.CurrentMode} channel={sim.ActiveForceChannel} signal={signal.State} force={signal.Intensity1:F3}/{signal.Intensity2:F3} intent={_intentUp:F3}/{_intentDown:F3} fingers={_m5Fingers[0]}/{_m5Fingers[1]} goals={sim.Result.SeedsCollected}/{sim.Result.FlowersWatered} bumps={sim.Result.WallBumps}");}
    string key=sim.CurrentMode+":"+(sim.CurrentMode==RostokMode.Grip?sim.ActiveGripIndex:sim.CurrentMode==RostokMode.Gate?sim.ActiveGateIndex:sim.NearbyFlowerIndex)+":"+sim.FinaleStagesCompleted;
    if(key!=last){last=key;_m5Report.timeline.Add(new M5Event{room=id,action=key,elapsed=Time.unscaledTime-began,roomTime=sim.Time,x=sim.Flight.X,channel=sim.ActiveForceChannel});}
    if(sim.ActiveForceChannel>0)M5SetSignal(sim.ActiveForceChannel==1?ControlState.Up:ControlState.Down,(sim.ForceBandMin+sim.ForceBandMax)*.5f);else M5TrackRoute(sim);
    if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5Variety")>=0)yield return M5VarietyFrames(controller,seen);
    if(!matrix){
     if(sim.CurrentMode==RostokMode.Gate&&sim.ForceProgress>.25f&&seen.Add("m7-gate-"+sim.ActiveGateIndex))yield return Capture(id+"_gate_"+sim.ActiveGateIndex);
     if(id=="water-channels"&&sim.Flight.X>59.1f&&sim.Flight.X<60f&&seen.Add("m7-former-waterfall"))yield return Capture(id+"_clear_waterfall_site");
     if(id=="seed-hall"&&sim.Result.SeedsGripped==0&&sim.CurrentMode==RostokMode.Flight&&spec.GripSpots[0].X-sim.Flight.X<sim.Profile.ForwardSpeed*3f&&seen.Add("approach")){
      Require(!controller.StationCardVisible,"No item text or diagram on approach");yield return Capture(id+"_approach_marker_only");
     }
     if(sim.CurrentMode==RostokMode.Grip&&sim.ActiveGripIndex==0&&sim.StationDockProgress>=1f&&seen.Add("dock")){
      Require(controller.StationCardVisible,"Force diagram appears at docking");
      var cue=FindFirstObjectByType<UiRoot>().Root.Q<Label>("station-cue-text");Require(cue!=null&&cue.text=="Держи уровень здесь","Docked force cue caption");
      yield return Capture(id+"_docked_force_cue");
     }
     if(sim.CurrentMode==RostokMode.Grip&&sim.ActiveGripIndex==0&&sim.ForceProgress>.2f&&seen.Add("band"))yield return Capture(id+"_seed_band");
     if(sim.Result.SeedsGripped==1&&seen.Add("seed-success")){M5SetSignal(sim.LastCompletedChannel==1?ControlState.Up:ControlState.Down,.7f);yield return new WaitForSecondsRealtime(.75f);yield return Capture(id+"_seed_held_after_success");
      M5SetSignal(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.28f);yield return Capture(id+"_seed_transfer");}
     if(id=="seed-hall"&&sim.CurrentMode==RostokMode.Water&&sim.NearbyFlowerIndex==0&&sim.ForceProgress>.15f&&seen.Add("flower"))yield return Capture(id+"_first_flower");
     if(sim.CurrentMode==RostokMode.Gate&&sim.ActiveGateIndex==0&&sim.ForceProgress>.15f&&seen.Add("gate")){
      yield return Capture(id+"_gate_band");
      if(id=="seed-hall"){
       M5SetSignal(ControlState.Rest,0);yield return M5ATapElement(Read<Button>(controller,"_pauseButton"));Require(controller.PhaseName=="Paused","Native pause button");
       yield return new WaitForSecondsRealtime(.2f);yield return Capture(id+"_pause");
       foreach(var icon in FindObjectsByType<WorldHintIcon>(FindObjectsSortMode.None))Require(WorldHintIcon.Suppressed,"World icon over pause");
       yield return M5ATapRow(Read<TagList>(controller,"_choices"),"Продолжить");Require(controller.IsPlaying,"Native resume");
      }
     }
     if(sim.Result.GatesOpened>0&&seen.Add("gate-done")){
      var gauges=FindFirstObjectByType<UiRoot>().Gauges;foreach(var g in gauges.Query<VisualElement>(className:"gauge").ToList())Require(!g.ClassListContains("gauge--force-active"),"Force glow persists after gate");
      yield return Capture(id+"_gate_cleared");
     }
     if(sim.FinaleStarted&&seen.Add("final-stage-"+sim.FinaleStagesCompleted))yield return Capture(id+"_final_stage_"+sim.FinaleStagesCompleted);
     if(sim.FinaleStarted&&sim.FinaleStagesCompleted<3){
      if(sim.FinaleTravelProgress>.4f&&sim.FinaleTravelProgress<.85f&&seen.Add("orbit-"+sim.FinaleStageIndex))yield return Capture(id+"_final_arc_"+sim.FinaleStageIndex);
      if(sim.FinaleReadyToWater&&sim.ForceProgress>.12f&&seen.Add("side-"+sim.FinaleStageIndex)){
       var world=controller.World;var robot=world.Robot;
       var direction=(world.WaterJetTarget-robot.transform.position).normalized;
       float facing=Vector3.Dot(robot.StationFacingDirection.normalized,direction);
       Require(facing>.98f,"Final watering visor faces flower at stage "+sim.FinaleStageIndex+": "+facing);
       Require(world.WaterJetActive,"Water jet active at final side");
       File.AppendAllText(Path.Combine(_folder,"final-facing.jsonl"),JsonUtility.ToJson(new FinalFacingProbe{stage=sim.FinaleStageIndex,dot=facing,robot=robot.transform.position,target=world.WaterJetTarget,jet=world.WaterJetOrigin})+"\n");
       yield return Capture(id+"_final_side_"+sim.FinaleStageIndex);
      }
     }
    }
    yield return null;
   }
   M5SetSignal(ControlState.Rest,0);Require(sim.Finished,$"Final room timeout: {id} x={sim.Flight.X:F2} y={sim.Flight.Y:F2} mode={sim.CurrentMode} signal={RostokApp.Instance.Signals.Current.State}");
   Require(sim.Result.SeedsGripped==spec.GripSpots.Count&&sim.Result.CapsulesMissed==0,"Final seed collection: "+id);
   Require(sim.Result.FlowersWatered==spec.Flowers.Count&&sim.Result.FlowersMissed==0,"Final flowers: "+id);
   Require(sim.Result.GatesOpened==spec.Sluices.Count,"Final gates: "+id);
   if(sim.FinaleStarted)Require(sim.FinaleStagesCompleted==3,"Finale did not have three stages");
   if(appPattern())Require(RostokApp.Instance.Signals.PatternStream.Decoder.PacketsAccepted>0,"No SP PPR packets");
   _m5Report.rooms.Add(new RcLevelTiming{id=id,seconds=Time.unscaledTime-began,seeds=sim.Result.SeedsCollected,seedsTotal=sim.Result.SeedsTotal,gripped=sim.Result.SeedsGripped,gates=sim.Result.GatesOpened,flowers=sim.Result.FlowersWatered,wallBumps=sim.Result.WallBumps,firstChannelSeconds=sim.Result.Channel1Seconds,secondChannelSeconds=sim.Result.Channel2Seconds});
   if(sim.FinaleStarted&&!matrix) {
    yield return new WaitForSecondsRealtime(2.8f);
    Require(Read<Label>(controller,"_status").resolvedStyle.display==DisplayStyle.None,"Instruction persists after final watering");
    yield return Capture(id+"_bloom");
   }
   yield return Until(()=>controller.PhaseName=="Results",30,"Final room results");
   Require(Read<TagList>(controller,"_choices").Index==1,"Results must focus the main action");
   yield return Capture(id+"_results");
   if(!matrix && Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5Menus")>=0) {
    yield return M5ATapRow(Read<TagList>(controller,"_choices"),"Блокнот");Require(controller.PhaseName=="Details","Touch room details");
    yield return Capture(id+"_notebook");yield return M5ABack();Require(controller.PhaseName=="Results","Back to results");
    if(id=="greenhouse-heart") {yield return M5ATapRow(Read<TagList>(controller,"_choices"),"Итоги занятия");Require(controller.PhaseName=="SessionResults","Touch session results");yield return Capture("touch_session_results");yield return M5ABack();}
   }
  }
  [Serializable] class FinalFacingProbe { public int stage; public float dot;public Vector3 robot,target,jet; }
  bool appPattern()=>RostokApp.Instance.Signals.Source is PatternStreamSource;
  IEnumerator M5ReleaseCheck(){
   M5SetSignal(ControlState.Rest,0);LevelSession.SelectedId="seed-hall";LevelSession.ShowSelection=false;SceneManager.LoadScene("Level");yield return null;
   yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().IsPlaying,10,"Release room");
   var c=FindFirstObjectByType<LevelController>();var sim=c.Simulation;float deadline=Time.unscaledTime+30;
   while(sim.Result.SeedsGripped==0&&Time.unscaledTime<deadline){
    if(sim.ActiveForceChannel>0)M5SetSignal(sim.ActiveForceChannel==1?ControlState.Up:ControlState.Down,(sim.ForceBandMin+sim.ForceBandMax)*.5f);else M5TrackRoute(sim);
    yield return null;
   }
   Require(sim.Result.SeedsGripped==1,"Release seed success");
   M5SetSignal(sim.LastCompletedChannel==1?ControlState.Up:ControlState.Down,.7f);yield return new WaitForSecondsRealtime(.8f);
   var gauges=FindFirstObjectByType<UiRoot>().Gauges;
   Require(gauges.Query<Label>(className:"gauge__mode").ToList().Exists(l=>l.text==ControlTerms.ReleaseHand&&l.resolvedStyle.display!=DisplayStyle.None),"Held signal needs a separate release cue");
   yield return Capture("held_after_seed_success");
   M5SetSignal(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.4f);
   Require(gauges.Query<Label>(className:"gauge__mode").ToList().TrueForAll(l=>l.resolvedStyle.display==DisplayStyle.None),"Release cue persists after rest");
   yield return Capture("relaxed_after_seed_success");
  }
  IEnumerator M5FinalNotice(){
   M5SetSignal(ControlState.Rest,0);LevelSession.SelectedId="seed-hall";LevelSession.ShowSelection=false;SceneManager.LoadScene("Level");yield return null;
   yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().IsPlaying,8,"Notice room");
   var c=FindFirstObjectByType<LevelController>();var sim=c.Simulation;float deadline=Time.unscaledTime+20;
   while(sim.ActiveForceChannel==0&&Time.unscaledTime<deadline){M5TrackRoute(sim);yield return null;}
   Require(sim.ActiveForceChannel>0,"Notice docking");
   while(sim.StationAge<20.2f){M5SetSignal(sim.ActiveForceChannel==1?ControlState.Down:ControlState.Up,.95f);yield return null;}
   yield return Capture("final_long_notice");M5SetSignal(ControlState.Rest,0);yield return new WaitForSecondsRealtime(1f);yield return Capture("final_release_notice");
  }
 }
}
