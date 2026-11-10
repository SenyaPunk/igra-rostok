using System.Collections;
using UnityEngine;
namespace Rostok.Gameplay.Levels
{
 public sealed partial class N3RobotCapture
 {
  IEnumerator WateringForegroundInspection()
  {
   _manifest.method="Kit waterer added only to water-room foreground atlas. Exact same view before/after; live corridor, robot, object and HUD bounds stay protected.";
   foreach(var id in new[]{"seed-hall","water-channels","greenhouse-heart"})
   {
    Build(id);ResetForegroundFlightAt(_spec.Route.Length*.43f);yield return Settle();var framing=_world.Foreground;
    if(id!="water-channels"){yield return ShotFile(id+"_room","approved foreground retained");Verify(id+" has no waterers",framing.WateringVisibleCount==0,"waterers="+framing.WateringVisibleCount);continue;}
    float best=-1,area=0;bool safe=true;
    for(int i=0;i<64;i++)
    {
     float x=_spec.Route.Length*(i+.5f)/64;
     ResetForegroundFlightAt(x);for(int n=0;n<20;n++){Pose(.05f);yield return null;}framing.Refresh(1);
     safe&=ForegroundSafe(framing);
     if(framing.WateringVisibleCount>0&&framing.WateringCoverage>area){area=framing.WateringCoverage;best=x;}
    }
    Verify("waterer sweep protects live bounds",safe,"64 route samples");Verify("waterer visible",best>=0,"best route x="+best);
    ResetForegroundFlightAt(best);yield return Settle();framing.Refresh(1);
    framing.WateringForegroundEnabled=false;framing.Refresh(1);yield return ShotFile("water-channels_01_before","approved plant foreground before waterer");
    framing.WateringForegroundEnabled=true;framing.Refresh(1);yield return ShotFile("water-channels_02_after","blurred kit tank / valve / bent spout in same safe edge");
    Verify("selected waterer visible and safe",framing.WateringVisibleCount>0&&ForegroundSafe(framing),"waterers="+framing.WateringVisibleCount+", triangles="+framing.VisibleTriangles);
    for(int i=0;i<6;i++){ResetForegroundFlightAt(best+(i-2)*1.25f);yield return Settle();framing.Refresh(1);yield return ShotFile("water-channels_pass_"+(i+1).ToString("00"),"same faster parallax / protected flight");}
    _world.FollowCamera.SetInteraction(true,_world.RobotCameraBounds.center,4);
    for(int i=0;i<24;i++){_world.FollowCamera.Advance(.04f);framing.Refresh(.04f);yield return null;}
    Verify("interaction removes waterer",framing.WateringVisibleCount==0&&framing.VisibleCount==0,"visible="+framing.VisibleCount);
   }
  }
 }
}
