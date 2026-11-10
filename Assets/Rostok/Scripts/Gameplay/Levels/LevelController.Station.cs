using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.UIElements;
namespace Rostok.Gameplay.Levels {
 public sealed partial class LevelController {
  VisualElement _stationCard; StationForceCue _stationForceCue; VectorScenePlayer _stationScene; Label _stationText;
  string _stationKey; readonly HintPrioritySlot _hintSlot=new HintPrioritySlot(); float _wallReminderUntil; int _wallTouchStreak; float _lastWallTouch=-99f;
  float _hintBandMin,_hintBandMax; int _hintChannel; bool _hintLesson;
  public bool StationCardVisible=>_stationCard!=null&&_stationCard.resolvedStyle.display!=DisplayStyle.None;
  void ClearStationCard(){_stationCard?.RemoveFromHierarchy();_stationCard=null;_stationForceCue=null;_stationKey=null;_hintSlot.Clear();}
  void SetStationCardVisible(bool visible){if(_stationCard!=null)_stationCard.style.display=visible?DisplayStyle.Flex:DisplayStyle.None;}
  public static void ResetStationLessons(){PlayerPrefs.DeleteKey("rostok.station.force-cue.seen");foreach(var type in new[]{"Grip","Gate","Water"})PlayerPrefs.DeleteKey("rostok.station.lesson."+type);}
  void ShowWallReminder(){
   _wallTouchStreak=Time.unscaledTime-_lastWallTouch<=5?_wallTouchStreak+1:1;_lastWallTouch=Time.unscaledTime;
   if(_simulation==null||_wallTouchStreak<2||LevelSession.WallReminderShown)return;
   LevelSession.WallReminderShown=true;
   if(!_hintSlot.Request("wall",1,Time.unscaledTime,3f))return;
   _wallReminderUntil=Time.unscaledTime+3f;_stationKey="wall";
   ShowStationCard("lesson_corridor","Направляй Ростка по коридору",true);
  }
  void ShowStationCard(string scene,string text,bool lesson){
   _stationCard?.RemoveFromHierarchy();_stationForceCue=null;_hintLesson=lesson;
   _stationCard=new VisualElement{name="station-lesson-card",pickingMode=PickingMode.Ignore};
   _stationCard.style.position=Position.Absolute;
   _stationCard.style.backgroundColor=new Color(.96f,.95f,.86f,.84f);
   _stationCard.style.borderTopLeftRadius=_stationCard.style.borderTopRightRadius=12;
   _stationCard.style.borderBottomLeftRadius=_stationCard.style.borderBottomRightRadius=12;
   _stationCard.style.paddingLeft=_stationCard.style.paddingRight=10;
   if(lesson){_stationScene=new VectorScenePlayer();_stationScene.Load(scene);_stationScene.Loop=true;_stationScene.style.flexGrow=1;_stationCard.Add(_stationScene);}
   else { _stationScene=null;_stationCard.Add(HintIcons.Create(scene,42)); }
   _stationText=new Label(text){pickingMode=PickingMode.Ignore};_stationText.style.color=Ink;_stationText.style.fontSize=26;
   _stationText.style.whiteSpace=WhiteSpace.Normal;_stationText.style.unityTextAlign=TextAnchor.MiddleCenter;
   _stationText.style.paddingBottom=8;_stationCard.Add(_stationText);_ui.Content.Add(_stationCard);LayoutStationCard();
  }
  Rect ScreenRect(Vector3 point,float radius){
   var cam=World.SceneCamera;var q=cam.WorldToScreenPoint(point);var root=_ui.Root.worldBound;
   float x=q.x/Screen.width*root.width,y=(1f-q.y/Screen.height)*root.height;
   float r=radius*Screen.height/Mathf.Max(1,Vector3.Distance(cam.transform.position,point));
   return new Rect(x-r,y-r,r*2,r*2);
  }
  void LayoutStationCard(){
   if(_stationCard==null)return;
   if(_stationForceCue!=null){
    float width=_hintLesson?320:270,height=_hintLesson?170:140;
    float safeWidth=_ui.Safe.resolvedStyle.width,safeHeight=_ui.Safe.resolvedStyle.height;
    bool left=(_hintChannel==1)^ControlTerms.GaugeMirrored;
    _stationCard.style.left=left?140:safeWidth-width-140;
    _stationCard.style.top=safeHeight*.42f;
    _stationCard.style.width=width;_stationCard.style.height=height;return;
   }
   float w=Mathf.Clamp(_ui.Safe.resolvedStyle.width*.24f,280,430),h=_hintLesson?245:154;
   float rw=_ui.Safe.resolvedStyle.width,rh=_ui.Safe.resolvedStyle.height;
   if(!(rw>0&&rh>0))return;
   var candidates=new[]{new Rect(185,150,w,h),new Rect(rw-w-185,150,w,h),new Rect(185,rh-h-115,w,h),new Rect(rw-w-185,rh-h-115,w,h)};
   var robot=ScreenRect(World.Robot?World.Robot.transform.position:World.Point(_simulation.Flight.X,_simulation.Flight.Y),1.1f);
   var item=ScreenRect(World.Point(_simulation.Flight.X,_simulation.Flight.Y),.9f);float best=float.MaxValue;Rect chosen=candidates[0];
   foreach(var c in candidates){float score=(c.Overlaps(robot)?10:0)+(c.Overlaps(item)?10:0);
    bool activeLeft=(_hintChannel==1)^ControlTerms.GaugeMirrored;if((c.center.x<rw*.5f)==activeLeft)score+=1;
    if(score<best){best=score;chosen=c;}}
   _stationCard.style.left=chosen.x;_stationCard.style.top=chosen.y;_stationCard.style.width=w;_stationCard.style.height=h;
  }
  // A station diagram teaches force only after the robot has attached to the item.
  public static bool StationForceHintReady(LevelSimulation sim){
   if(sim==null||sim.Finished||sim.CurrentMode==RostokMode.Flight||sim.StationDockProgress<.999f)return false;
   if(sim.FinaleStarted&&!sim.FinaleReadyToWater)return false;
   if(sim.CurrentMode==RostokMode.Grip)return sim.ActiveGripIndex>=0&&sim.IsCapsuleAvailable(sim.ActiveGripIndex);
   if(sim.CurrentMode==RostokMode.Gate)return sim.ActiveGateIndex>=0&&!sim.SluiceOpen[sim.ActiveGateIndex];
   return sim.CurrentMode==RostokMode.Water&&sim.NearbyFlowerIndex>=0&&!sim.FlowerWatered[sim.NearbyFlowerIndex];
  }
  void UpdateStationCard(float dt){
   _hintSlot.Expire(Time.unscaledTime);
   if(_hintSlot.Key==null&&_stationCard!=null)ClearStationCard();
   var sim=_simulation;
   if(!StationForceHintReady(sim)){
    if(_stationKey!="wall"&&_stationKey!=null)ClearStationCard();
    if(_stationKey=="wall"&&(sim.CurrentMode!=RostokMode.Flight||Time.unscaledTime>=_wallReminderUntil||Mathf.Abs(sim.Flight.Y-_spec.Route.CenterAt(sim.Flight.X))<_spec.CorridorHalfHeightAt(sim.Flight.X)-FlightModel.RobotRadius-.3f))ClearStationCard();
    return;
   }
   var mode=sim.CurrentMode;
   int index=mode==RostokMode.Grip?sim.ActiveGripIndex:mode==RostokMode.Gate?sim.ActiveGateIndex:sim.NearbyFlowerIndex;
   _hintBandMin=sim.ForceBandMin;_hintBandMax=sim.ForceBandMax;_hintChannel=sim.ActiveForceChannel;
   string key=mode+":"+index;
   if(sim.FinaleStarted)key+="-stage"+sim.FinaleStageIndex;
   _hintSlot.Request(key,2,Time.unscaledTime,float.PositiveInfinity);
   if(_stationKey!=key){
    // The first force diagram in this game is larger; every later diagram is compact.
    const string flag="rostok.station.force-cue.seen";
    _hintLesson=PlayerPrefs.GetInt(flag,0)==0;
    _stationCard?.RemoveFromHierarchy();_stationKey=key;_stationScene=null;
    _stationForceCue=new StationForceCue(_hintLesson,_hintChannel,_hintBandMin,_hintBandMax);
    _stationCard=_stationForceCue;_ui.Content.Add(_stationCard);
    PlayerPrefs.SetInt(flag,1);PlayerPrefs.Save();
   }
   _stationForceCue.SetBand(_hintBandMin,_hintBandMax);
   SetStationCardVisible(_phase==Phase.Playing);LayoutStationCard();
  }
 }

 public sealed class StationForceCue : VisualElement {
  readonly VisualElement _band;readonly Label _arrow;readonly float _tubeHeight,_tubeTop;
  public StationForceCue(bool first,int channel,float min,float max){
   name="station-force-cue";pickingMode=PickingMode.Ignore;style.position=Position.Absolute;
   style.backgroundColor=new Color(.96f,.95f,.86f,.96f);
   style.borderTopLeftRadius=style.borderTopRightRadius=style.borderBottomLeftRadius=style.borderBottomRightRadius=12;
   _tubeHeight=first?132:104;_tubeTop=first?19:18;
   var tube=new VisualElement{name="station-cue-tube",pickingMode=PickingMode.Ignore};
   tube.style.position=Position.Absolute;tube.style.left=20;tube.style.top=_tubeTop;tube.style.width=first?48:38;tube.style.height=_tubeHeight;
   tube.style.backgroundColor=channel==1?new Color(.18f,.48f,.36f):new Color(.57f,.37f,.1f);
   tube.style.borderTopLeftRadius=tube.style.borderTopRightRadius=tube.style.borderBottomLeftRadius=tube.style.borderBottomRightRadius=22;
   tube.style.overflow=Overflow.Hidden;Add(tube);
   _band=new VisualElement{name="station-cue-band",pickingMode=PickingMode.Ignore};
   _band.style.position=Position.Absolute;_band.style.left=0;_band.style.right=0;
   _band.style.backgroundColor=new Color(1f,1f,.86f,.94f);tube.Add(_band);
   _arrow=new Label("←"){name="station-cue-arrow",pickingMode=PickingMode.Ignore};
   _arrow.style.position=Position.Absolute;_arrow.style.left=first?70:60;_arrow.style.fontSize=30;_arrow.style.color=new Color(.12f,.23f,.19f);Add(_arrow);
   var text=new Label("Держи уровень здесь"){name="station-cue-text",pickingMode=PickingMode.Ignore};
   text.style.position=Position.Absolute;text.style.left=first?112:100;text.style.right=12;text.style.top=first?55:39;
   text.style.whiteSpace=WhiteSpace.Normal;text.style.fontSize=first?27:23;text.style.color=new Color(.12f,.23f,.19f);Add(text);
   SetBand(min,max);
  }
  public void SetBand(float min,float max){
   _band.style.bottom=Length.Percent(Mathf.Clamp01(min)*100);_band.style.height=Length.Percent((Mathf.Clamp01(max)-Mathf.Clamp01(min))*100);
   _arrow.style.top=_tubeTop+_tubeHeight*(1-(min+max)*.5f)-20;
  }
 }
}
