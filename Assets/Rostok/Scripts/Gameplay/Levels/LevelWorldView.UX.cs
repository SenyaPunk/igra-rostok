using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;

namespace Rostok.Gameplay.Levels {
 public sealed partial class LevelWorldView {
  readonly List<LineRenderer> _uxRings=new List<LineRenderer>();
  readonly List<(float x,float y,int kind,int index)> _uxTargets=new List<(float,float,int,int)>();
  void BuildUXMarkers() {
   _uxRings.Clear();_uxTargets.Clear();
   for(int i=0;i<_spec.GripSpots.Count;i++){var v=_spec.GripSpots[i];AddUXRing(v.X,v.Y+LevelSimulation.GripHoverOffset,0,i,v.Radius);}
   for(int i=0;i<_spec.Flowers.Count;i++){var v=_spec.Flowers[i];AddUXRing(v.X,v.Y,1,i,1.05f);}
   if(_spec.FinalFlowerIndex<0) AddUXRing(_spec.FinishX,_spec.FinishY,2,0,.8f);
  }
  void AddUXRing(float x,float y,int kind,int index,float radius) {
   var go=new GameObject("Кольцо подлёта");go.transform.SetParent(_mechanics,false);
   var line=go.AddComponent<LineRenderer>();line.useWorldSpace=true;line.loop=true;line.positionCount=64;
   line.sharedMaterial=SceneTransparent("Кольцо подлёта",new Color(.72f,.94f,.68f,.85f));line.widthMultiplier=.055f;
   for(int n=0;n<64;n++){float a=n*Mathf.PI*2/64;line.SetPosition(n,Point(x+Mathf.Cos(a)*radius,y+Mathf.Sin(a)*radius)+Vector3.back*.45f);}
   _uxRings.Add(line);_uxTargets.Add((x,y,kind,index));
  }
  void SyncUXMarkers(LevelSimulation sim) {
   float horizon=sim.Profile.ForwardSpeed*4f;
   for(int n=0;n<_uxTargets.Count;n++) {
    var target=_uxTargets[n];float dx=target.x-sim.Flight.X;
    bool done=target.kind==2?sim.Finished:target.kind==0?sim.GripTaken[target.index]||sim.GripMissed[target.index]:sim.FlowerWatered[target.index]||sim.IsFlowerMissed(target.index);
    bool docked=target.kind==0?sim.ActiveGripIndex==target.index:sim.CurrentMode==RostokMode.Water&&sim.NearbyFlowerIndex==target.index;
    bool visible=!done&&!docked&&dx>=-1.4f&&dx<=horizon;
    _uxRings[n].enabled=visible;_uxRings[n].widthMultiplier=.055f+.012f*(.5f+.5f*Mathf.Sin(Time.unscaledTime*3.5f));
    if(target.kind==0&&target.index<_capsuleStations.Count&&_capsuleStations[target.index].Hint)_capsuleStations[target.index].Hint.Visible=visible;
    if(target.kind==1) {
     foreach(var art in _flowerArt)if(art.Index==target.index&&art.Hint)art.Hint.Visible=visible;
     if(target.index==_spec.FinalFlowerIndex&&_finaleHint)_finaleHint.Visible=visible;
    }
   }
   if(Corridor)Corridor.HighlightX=sim.UpcomingStationX;
  }
 }
}
