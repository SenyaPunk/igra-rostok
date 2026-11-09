using System;
using System.Collections;
using System.Collections.Generic;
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
  IEnumerator RunM5Quick() {
   var app=RostokApp.Instance;app.Settings.Source=SignalSourceKind.ChannelEmulator;
   app.Settings.Difficulty=DifficultyLevel.Normal;app.Settings.HealthyHand=HealthyHand.Right;
   app.Settings.CoContraction=CoContractionMode.Stand;app.Settings.Channels=new ChannelSettings();
   app.Settings.Accessibility.TouchMenus=true;app.SaveSettings();
   _m5RealChannels=true;_selectedSourceMode=true;app.Signals.UseSource(app.Signals.Emulator);
   LevelController.ResetStationLessons();
   if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokM5QuickRooms")>=0) {
    LevelSession.SelectedId="seed-hall";LevelSession.ShowSelection=false;SceneManager.LoadScene("Level");yield return null;
    yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().IsPlaying,10,"Quick room load");
    yield return M5PlayRoom(FindFirstObjectByType<LevelController>(),"seed-hall");
   } else {
   yield return M5Tutorial();
   var tutorial=FindFirstObjectByType<TutorialController>();yield return M5ATapSign(tutorial.DifficultySigns,1);
   yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().IsPlaying,10,"Quick mode touch starts room");
   var level=FindFirstObjectByType<LevelController>();
   yield return M5ATapElement(Read<Button>(level,"_pauseButton"));Require(level.PhaseName=="Paused","Quick touch pause");
   yield return M5ATapRow(Read<TagList>(level,"_choices"),"К комнатам");
   yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().PhaseName=="Selection",8,"Quick room selection");
   level=FindFirstObjectByType<LevelController>();yield return Capture("touch_room_selection");yield return M5ATapSign(level.World.LevelSigns,0);
   yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().IsPlaying,8,"Room sign touch starts flight");
   level=FindFirstObjectByType<LevelController>();yield return M5PlayRoom(level,"seed-hall");
   }
   foreach(var id in new[]{"water-channels","greenhouse-heart"}) {
    M5SetSignal(ControlState.Rest,0);LevelSession.SelectedId=id;LevelSession.ShowSelection=false;SceneManager.LoadScene("Level");yield return null;
    yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().IsPlaying,8,"Art room");
    yield return new WaitForSecondsRealtime(.5f);yield return Capture(id+"_art");
   }
   M5SetSignal(ControlState.Rest,0);
  }
  Touchscreen _m5Screen; int _m5TouchId=100;
  IEnumerator M5ATapPoint(Vector2 point) {
   if(_m5Screen==null) _m5Screen=InputSystem.AddDevice<Touchscreen>();
   int id=++_m5TouchId;
   InputSystem.QueueStateEvent(_m5Screen,new TouchState{touchId=id,phase=UnityEngine.InputSystem.TouchPhase.Began,position=point});
   yield return new WaitForSecondsRealtime(.09f);
   InputSystem.QueueStateEvent(_m5Screen,new TouchState{touchId=id,phase=UnityEngine.InputSystem.TouchPhase.Ended,position=point});
   yield return new WaitForSecondsRealtime(.25f);
  }
  IEnumerator M5ATapElement(VisualElement element) {
   Require(element!=null,"Touch target missing");
   yield return null;
   var root=FindFirstObjectByType<UiRoot>().Root.worldBound;var pt=element.worldBound.center;
   yield return M5ATapPoint(new Vector2((pt.x-root.x)/root.width*Screen.width,Screen.height-(pt.y-root.y)/root.height*Screen.height));
  }
  IEnumerator M5ATapRow(TagList list,string text) {
   TagItem target=null;foreach(var row in list.Items)if(row.Label.text==text)target=row;
   Require(target!=null,"Missing row: "+text);
   if(list.Scroll!=null){list.Scroll.ScrollTo(target.Root);yield return new WaitForSecondsRealtime(.2f);}
   yield return M5ATapElement(target.Root);
  }
  IEnumerator M5ATapSign(SignMenu menu,int index) {
   foreach(var sign in menu.GetComponentsInChildren<MenuSign>())if(menu.IndexOf(sign)==index){
    var col=sign.GetComponentInChildren<Collider>();Require(col,"Sign collider missing");
    var point=UnityEngine.Camera.main.WorldToScreenPoint(col.bounds.center);
    var hits=Physics.RaycastAll(UnityEngine.Camera.main.ScreenPointToRay(point),80f);
    Debug.Log("[M5Touch] menu="+menu.name+" pointer="+menu.GetComponent<MenuSignPointerInput>().isActiveAndEnabled+" index="+index+" at="+point+" hits="+string.Join(",",System.Array.ConvertAll(hits,h=>h.collider.name)));
    yield return M5ATapPoint(point);
    yield return new WaitForSecondsRealtime(.65f);yield break;
   }
   Require(false,"Sign target missing");
  }
  IEnumerator M5ABack() {
   var keyboard=Keyboard.current??InputSystem.AddDevice<Keyboard>();
   InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));yield return null;yield return null;
   InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return new WaitForSecondsRealtime(.25f);
  }
  IEnumerator RunM5Addendum() {
   var app=RostokApp.Instance;
   app.Settings.Accessibility.TouchMenus=true;app.Settings.Source=SignalSourceKind.ChannelEmulator;
   app.Settings.HealthyHand=Screen.width/(float)Screen.height<1.5f?HealthyHand.Left:HealthyHand.Right;
   app.Settings.Channels=new ChannelSettings();app.Progress.TutorialCompleted=true;app.Progress.CalibrationOffered=true;
   app.SaveSettings();_m5RealChannels=true;_selectedSourceMode=true;app.Signals.UseSource(app.Signals.Emulator);
   SceneManager.LoadScene("MainMenu");yield return new WaitForSecondsRealtime(.7f);
   var menu=FindFirstObjectByType<MainMenuScreen>();
   yield return M5ATapSign(menu.Signs,2);Require(Read<bool>(menu,"_settingsOpen"),"Touch Settings failed");
   var settings=Read<SettingsScreen>(menu,"_settings");
   yield return M5ATapRow(Read<TagList>(settings,"_list"),"Удобство");
   yield return Capture("touch_settings_comfort");yield return M5ABack();
   yield return M5ATapRow(Read<TagList>(settings,"_list"),"Управление");
   yield return M5ATapRow(Read<TagList>(settings,"_list"),"Калибровка");
   var calibration=Read<CalibrationScreen>(settings,"_calibration");
   yield return Capture("touch_calibration_primary");
   yield return M5ATapRow(Read<TagList>(calibration,"_backList"),"Начать замер");
   Require(calibration.Session!=null,"Touch calibration start failed");yield return M5ABack();yield return M5ABack();yield return M5ABack();
   Require(!Read<bool>(menu,"_settingsOpen"),"Settings Back failed");
   yield return M5ATapSign(menu.Signs,3);Require(Read<bool>(menu,"_metaOpen"),"Touch notebook failed");
   var meta=Read<MetaScreen>(menu,"_meta");yield return M5ATapRow(meta.List,"Результаты комнат");
   yield return Capture("touch_notebook_rooms");yield return M5ABack();yield return M5ABack();
   yield return M5ATapSign(menu.Signs,1);yield return Until(()=>FindFirstObjectByType<LevelController>(),8,"Touch Garden");
   var level=FindFirstObjectByType<LevelController>();yield return Until(()=>level.PhaseName=="Selection",5,"Room selector");
   yield return M5ATapSign(level.World.LevelSigns,0);yield return Until(()=>HintOverlay.Active,5,"Touch room starts intro");
   yield return Capture("touch_room_intro");yield return Until(()=>HintOverlay.Active&&HintOverlay.Active.Ready,15,"Intro full cycle");
   yield return M5ATapElement(FindFirstObjectByType<UiRoot>().Root.Q<Button>("begin-flight"));
   Require(level.IsPlaying,"Touch intro continue failed");
   yield return M5AIdleStation(level);
   // Finish each room with processed emulator signals; tap actual pause and result buttons.
   foreach(var id in LevelCatalog.Ids) {
    if(level.Spec.Id!=id) {
     LevelSession.SelectedId=id;LevelSession.ShowSelection=false;SceneManager.LoadScene("Level");yield return null;
     yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().Spec!=null,8,"Room load");level=FindFirstObjectByType<LevelController>();
     if(HintOverlay.Active){yield return Until(()=>HintOverlay.Active.Ready,15,"Intro cycle");yield return M5ATapElement(FindFirstObjectByType<UiRoot>().Root.Q<Button>("begin-flight"));}
    }
    yield return M5PlayRoom(level,id);
    var choices=Read<TagList>(level,"_choices");yield return M5ATapRow(choices,"Блокнот");
    Require(level.PhaseName=="Details","Touch room notebook failed");yield return M5ABack();
    Require(level.PhaseName=="Results","Room result Back failed");
    if(id=="greenhouse-heart") {yield return M5ATapRow(Read<TagList>(level,"_choices"),"Итоги занятия");Require(level.PhaseName=="SessionResults","Touch session results failed");yield return Capture("touch_session_results");yield return M5ATapRow(Read<TagList>(level,"_choices"),"В главное меню");}
   }
  }
  IEnumerator M5AIdleStation(LevelController level) {
   var sim=level.Simulation;var ui=FindFirstObjectByType<UiRoot>();
   yield return Until(()=>sim.ActiveForceChannel>0,15,"First auto dock");M5SetSignal(ControlState.Rest,0);
   yield return Until(()=>sim.AutoContinueSeconds>0,22,"Idle countdown");yield return Capture("notice_idle_countdown");
   M5SetSignal(sim.ActiveForceChannel==1?ControlState.Up:ControlState.Down,.98f);yield return new WaitForSecondsRealtime(.3f);
   Require(sim.AutoContinueSeconds==0&&ui.NotificationText.IndexOf("через",StringComparison.Ordinal)<0,"Activity did not cancel countdown");
   yield return Capture("notice_countdown_cancelled");
   M5SetSignal(sim.ActiveForceChannel==1?ControlState.Up:ControlState.Down,(sim.ForceBandMin+sim.ForceBandMax)*.5f);
   yield return Until(()=>sim.ActiveForceChannel==0,5,"Complete station after activity");
   yield return M5ATapElement(Read<Button>(level,"_pauseButton"));Require(level.PhaseName=="Paused","Touch pause failed");
   yield return Capture("touch_pause");yield return M5ATapRow(Read<TagList>(level,"_choices"),"Продолжить");Require(level.IsPlaying,"Touch resume failed");
   yield return M5ABack();Require(level.PhaseName=="Paused","System Back pause failed");yield return M5ABack();Require(level.IsPlaying,"System Back resume failed");
  }
 }
}
