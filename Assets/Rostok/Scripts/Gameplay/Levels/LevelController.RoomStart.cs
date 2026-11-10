using Rostok.Core;
using Rostok.UI.Hints;
using Rostok.Runtime;
using Rostok.UI;
using Rostok.Core.Levels;
using UnityEngine;
using UnityEngine.UIElements;
namespace Rostok.Gameplay.Levels {
 public sealed partial class LevelController {
  VisualElement _roomStart;
  float _roomStartAt;
  void ShowRoomStart() {
   _roomStart?.RemoveFromHierarchy();
   _phase=Phase.Intro;_roomStartAt=Time.unscaledTime;
   _ui.HideNotification();_ui.Gauges.SetForceContext(0,null);_ui.Gauges.SetBand(ControlState.Rest,0,0);
   _pauseButton.style.display=DisplayStyle.None;_pauseHint.style.display=DisplayStyle.None;
   _roomStart=new VisualElement{name="room-start",pickingMode=PickingMode.Position};
   _roomStart.style.position=Position.Absolute;_roomStart.style.left=_roomStart.style.right=_roomStart.style.top=_roomStart.style.bottom=0;
   _roomStart.style.backgroundColor=new Color(.035f,.085f,.065f,.8f);
   _roomStart.style.justifyContent=Justify.Center;_roomStart.style.alignItems=Align.Center;
   int n=LevelProgress.IndexOf(_spec.Id)+1;
   var title=new Label($"Комната {n} · {_spec.Title}"){name="room-start-title",pickingMode=PickingMode.Ignore};
   title.style.fontSize=52;title.style.color=Paper;title.style.whiteSpace=WhiteSpace.Normal;title.style.unityTextAlign=TextAnchor.MiddleCenter;
   title.style.maxWidth=Length.Percent(78);
   var goal=new Label("Собери семена и полей цветы"){name="room-start-goal",pickingMode=PickingMode.Ignore};
   goal.style.fontSize=30;goal.style.color=Paper;goal.style.marginTop=20;goal.style.whiteSpace=WhiteSpace.Normal;
   _roomStart.Add(title);_roomStart.Add(goal);
   _roomStart.RegisterCallback<PointerDownEvent>(e=>{e.StopPropagation();EndRoomStart();});
   _ui.Root.Add(_roomStart);
   RostokApp.Instance.Audio.Play("level_open");
   WorldHintIcon.Suppressed=true;
  }
  void TickRoomStart() {
   if(UiRoot.BackPressedThisFrame){EndRoomStart();ShowPause();return;}
   if(Time.unscaledTime-_roomStartAt>=2f)EndRoomStart();
  }
  void EndRoomStart() {
   if(_phase!=Phase.Intro)return;
   _roomStart?.RemoveFromHierarchy();_roomStart=null;_phase=Phase.Playing;
   _accumulator=0;RostokApp.Instance.Signals.ResetAll();
   _pauseButton.style.display=DisplayStyle.Flex;
   Announce("Продолжаем",HintIcons.Hold);
  }
  void RefreshForceGauges() {
   var sim=_simulation;int channel=sim==null||_phase!=Phase.Playing?0:sim.ActiveForceChannel;
   if(sim!=null && ((sim.CurrentMode==RostokMode.Gate && (sim.ActiveGateIndex<0||sim.SluiceOpen[sim.ActiveGateIndex])) ||
      (sim.CurrentMode==RostokMode.Grip && sim.ActiveGripIndex<0) ||
      (sim.CurrentMode==RostokMode.Water && (sim.NearbyFlowerIndex<0||sim.FlowerWatered[sim.NearbyFlowerIndex]))))channel=0;
   bool approach=sim!=null&&_phase==Phase.Playing&&sim.CurrentMode==RostokMode.Flight&&!sim.AwaitingRelease&&StationCardVisible&&_stationKey!="wall";
   if(approach)channel=_hintChannel;
   _ui.Gauges.SetForceContext(channel,channel>0?ControlTerms.HoldBand(channel):null);
   var held=RostokApp.Instance.Signals.Current;
   bool release=sim!=null&&sim.AwaitingRelease&&sim.ReleaseAge>.45f&&held.State!=ControlState.Rest&&held.ActiveIntensity>.1f;
   _ui.Gauges.SetReleaseCue(release?(held.State==ControlState.Up?1:held.State==ControlState.Down?2:sim.LastCompletedChannel):0);
   _ui.Gauges.SetBand(channel==1?ControlState.Up:channel==2?ControlState.Down:ControlState.Rest,channel>0?(approach?_hintBandMin:sim.ForceBandMin):0,channel>0?(approach?_hintBandMax:sim.ForceBandMax):0);
  }
 }
}
