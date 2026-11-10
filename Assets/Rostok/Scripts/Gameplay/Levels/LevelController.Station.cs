using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.UIElements;
namespace Rostok.Gameplay.Levels {
 public sealed partial class LevelController {
  VisualElement _stationCard; VectorScenePlayer _stationScene; Label _stationText;
  string _stationKey; readonly HintPrioritySlot _hintSlot=new HintPrioritySlot(); float _wallReminderUntil; int _wallTouchStreak; float _lastWallTouch=-99f;
  Vector3 _hintSubject; float _hintBandMin,_hintBandMax; int _hintChannel; bool _hintLesson, _hintFinale;
  public bool StationCardVisible=>_stationCard!=null&&_stationCard.resolvedStyle.display!=DisplayStyle.None;
  void ClearStationCard(){_stationCard?.RemoveFromHierarchy();_stationCard=null;_stationKey=null;_hintSlot.Clear();}
  void SetStationCardVisible(bool visible){if(_stationCard!=null)_stationCard.style.display=visible?DisplayStyle.Flex:DisplayStyle.None;}
  public static void ResetStationLessons(){foreach(var type in new[]{"Grip","Gate","Water"})PlayerPrefs.DeleteKey("rostok.station.lesson."+type);}
  void ShowWallReminder(){
   _wallTouchStreak=Time.unscaledTime-_lastWallTouch<=5?_wallTouchStreak+1:1;_lastWallTouch=Time.unscaledTime;
   if(_simulation==null||_wallTouchStreak<2||LevelSession.WallReminderShown)return;
   LevelSession.WallReminderShown=true;
   if(!_hintSlot.Request("wall",1,Time.unscaledTime,3f))return;
   _wallReminderUntil=Time.unscaledTime+3f;_stationKey="wall";
   ShowStationCard("lesson_corridor","Направляй Ростка по коридору",true);
  }
  void ShowStationCard(string scene,string text,bool lesson){
   _stationCard?.RemoveFromHierarchy();_hintLesson=lesson;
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
   float w=Mathf.Clamp(_ui.Safe.resolvedStyle.width*.24f,280,430),h=_hintLesson?245:_hintFinale?172:154;
   float rw=_ui.Safe.resolvedStyle.width,rh=_ui.Safe.resolvedStyle.height;
   if(!(rw>0&&rh>0))return;
   var candidates=new[]{new Rect(185,150,w,h),new Rect(rw-w-185,150,w,h),new Rect(185,rh-h-115,w,h),new Rect(rw-w-185,rh-h-115,w,h)};
   var robot=ScreenRect(World.Robot?World.Robot.transform.position:World.Point(_simulation.Flight.X,_simulation.Flight.Y),1.1f);
   var item=ScreenRect(_hintSubject,.9f);float best=float.MaxValue;Rect chosen=candidates[0];
   foreach(var c in candidates){float score=(c.Overlaps(robot)?10:0)+(c.Overlaps(item)?10:0);
    bool activeLeft=(_hintChannel==1)^ControlTerms.GaugeMirrored;if((c.center.x<rw*.5f)==activeLeft)score+=1;
    if(score<best){best=score;chosen=c;}}
   _stationCard.style.left=chosen.x;_stationCard.style.top=chosen.y;_stationCard.style.width=w;_stationCard.style.height=h;
  }
  void UpdateStationCard(float dt){
   _hintSlot.Expire(Time.unscaledTime);
   if(_hintSlot.Key==null && _stationCard!=null)ClearStationCard();
   var sim=_simulation;RostokMode mode=sim.CurrentMode;int index=-1,channel=sim.ActiveForceChannel;float x=0,y=0,nearest=float.PositiveInfinity;
   if(mode==RostokMode.Flight){
    for(int i=0;i<_spec.GripSpots.Count;i++){var a=_spec.GripSpots[i];if(sim.IsCapsuleAvailable(i)&&a.X>=sim.Flight.X&&a.X<nearest){nearest=x=a.X;y=a.Y;index=i;mode=RostokMode.Grip;channel=a.Channel==ControlState.Up?1:2;}}
    for(int i=0;i<_spec.Sluices.Count;i++){var a=_spec.Sluices[i];if(!sim.SluiceOpen[i]&&a.X>=sim.Flight.X&&a.X<nearest){nearest=x=a.X;y=_spec.Route.CenterAt(x);index=i;mode=RostokMode.Gate;channel=a.Channel==ControlState.Up?1:2;}}
    for(int i=0;i<_spec.Flowers.Count;i++){var a=_spec.Flowers[i];if(!sim.FlowerWatered[i]&&!sim.IsFlowerMissed(i)&&a.X>=sim.Flight.X&&a.X<nearest){nearest=x=a.X;y=a.Y;index=i;mode=RostokMode.Water;channel=a.Channel==ControlState.Up?1:2;}}
    if(nearest-sim.Flight.X>sim.Profile.ForwardSpeed*4.5f||sim.AwaitingRelease){
     if(_stationKey!="wall" && _stationKey!=null)ClearStationCard();
     if(_stationKey=="wall" && (Time.unscaledTime>=_wallReminderUntil || Mathf.Abs(sim.Flight.Y-_spec.Route.CenterAt(sim.Flight.X))<_spec.CorridorHalfHeightAt(sim.Flight.X)-FlightModel.RobotRadius-.3f))ClearStationCard();
     return;
    }
   }else {
    index=mode==RostokMode.Grip?sim.ActiveGripIndex:mode==RostokMode.Gate?sim.ActiveGateIndex:sim.NearbyFlowerIndex;
    x=sim.Flight.X;y=sim.Flight.Y;
   }
   if(index<0)return;
   _hintBandMin=sim.ForceBandMin;_hintBandMax=sim.ForceBandMax;
   if(sim.CurrentMode==RostokMode.Flight){
    if(mode==RostokMode.Grip){_hintBandMin=_spec.GripSpots[index].Min;_hintBandMax=_spec.GripSpots[index].Max;}
    else if(mode==RostokMode.Gate){_hintBandMin=_spec.Sluices[index].Min;_hintBandMax=_spec.Sluices[index].Max;}
    else {_hintBandMin=_spec.Flowers[index].Min;_hintBandMax=_spec.Flowers[index].Max;}
   }
   _hintChannel=channel;_hintSubject=World.Point(x,y);_hintFinale=mode==RostokMode.Water&&index==_spec.FinalFlowerIndex;
   string key=mode+":"+index;
   if(sim.FinaleStarted && mode==RostokMode.Water)key+="-stage"+sim.FinaleStageIndex;
   _hintSlot.Request(key,2,Time.unscaledTime,float.PositiveInfinity);
   if(_stationKey!=key){
    string flag="rostok.station.lesson."+mode;bool lesson=PlayerPrefs.GetInt(flag,0)==0;
    _stationKey=key;string scene=mode==RostokMode.Grip?"lesson_deliver":mode==RostokMode.Gate?"intro_water":"intro_heart";
    int illustrated=mode==RostokMode.Grip?2:1;
    if(channel!=illustrated)scene+="_channel"+channel;
    ShowStationCard(lesson?scene:mode==RostokMode.Grip?HintIcons.Grip:mode==RostokMode.Gate?HintIcons.GateBand:HintIcons.Water,_hintFinale?$"Последний цветок — полей его трижды\nПолив {sim.FinaleStageIndex+1} из 3":ControlTerms.HoldBand(channel),lesson);
    _stationScene?.ConfigureGaugeSide(channel,ControlTerms.GaugeMirrored,illustrated);
    if(lesson){PlayerPrefs.SetInt(flag,1);PlayerPrefs.Save();}
   }
   SetStationCardVisible(_phase==Phase.Playing);LayoutStationCard();
  }
 }
}
