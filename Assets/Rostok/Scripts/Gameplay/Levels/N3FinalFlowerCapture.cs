using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Rostok.Core;
namespace Rostok.Gameplay.Levels
{
 public sealed partial class N3RobotCapture
 {
  IEnumerator FinalFlowerInspection()
  {
   _manifest.method="Art presentation clock fed 0 / 1/3 / 2/3 / 1. Shared production animation, not Core watering success.";
   foreach(var id in new[]{"seed-hall","water-channels","greenhouse-heart"})
   {
    Build(id);ResetForegroundFlightAt(_spec.Route.Length*.43f);yield return Settle();
    if(id!="greenhouse-heart"){yield return ShotFile(id+"_room","unchanged approved background");continue;}
    _world.Foreground.Suppressed=true;
    var target=_world.FinaleWaterTarget;var at=target+Vector3.left*1.9f+Vector3.up*.55f;
    var state=new LevelRobotVisualState{Action=LevelRobotAction.Water,Position=at,Target=target,HasTarget=true,WaterActive=true,Signal=ControlState.Up,Intensity=.52f};
    _world.PreviewFinaleStage(0,0,0,0);
    var group=_world.FinaleInteractionBounds;group.Encapsulate(new Bounds(at,Vector3.one*1.1f));
    float tan=Mathf.Tan(_world.SceneCamera.fieldOfView*.5f*Mathf.Deg2Rad);
    float distance=Mathf.Max(group.size.y/(.66f*tan),group.size.x/(.82f*tan*_world.SceneCamera.aspect))+group.extents.z;
    _world.FollowCamera.Snap(at);_world.FollowCamera.SetInteraction(true,group.center,distance);
    for(int i=0;i<40;i++){_world.PreviewRobotReaction(state,1f/30);_world.FollowCamera.Advance(1f/30);yield return null;}
    yield return ShotFile("01_bud","closed bud before first dose");
    string frames=Path.Combine(_folder,"frames");Directory.CreateDirectory(frames);
    for(int i=0;i<240;i++)
    {
     float feed=i<35?0:i<80?1f/3:i<125?2f/3:1;
     state.WaterActive=(i>=20&&i<35)||(i>=65&&i<80)||(i>=110&&i<125);
     if(i>=202){state.Action=LevelRobotAction.Finale;state.HasTarget=false;}
     _world.Sync(_sim,0);_world.PreviewRobotReaction(state,1f/30);
     _world.PreviewFinaleInput(feed,i/30f,1f/30);_world.FollowCamera.Advance(1f/30);
     if(i==78){Verify("one dose keeps petals closed",_world.FinaleOpenedFraction<.001f,"opening="+_world.FinaleOpenedFraction);yield return ShotFile("02_one_third","bud gains colour and volume / first dose");}
     if(i==123){Verify("two doses keep petals closed",_world.FinaleOpenedFraction<.001f,"opening="+_world.FinaleOpenedFraction);yield return ShotFile("03_two_thirds","larger coloured bud / second dose");}
     if(i==151)yield return ShotFile("04_outer_petals","third dose / outer layer opens first");
     if(i==180)yield return ShotFile("05_inner_petals","inner layer catches up / pollen begins");
     if(i==233)yield return ShotFile("06_open_sway","open / warm garlands / gentle sway");
     yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(frames,"frame_"+i.ToString("0000")+".png"));yield return null;
    }
    Verify("third dose fully opens flower",_world.FinaleOpenedFraction>.999f,"opening="+_world.FinaleOpenedFraction);
    Verify("head <=35 percent",PixelHeight(_world.FinaleInteractionBounds)<=Screen.height*.35f,"head pixels="+PixelHeight(_world.FinaleInteractionBounds));
    Verify("robot >=110px",PixelHeight(_world.RobotCameraBounds)>=110,"robot pixels="+PixelHeight(_world.RobotCameraBounds));
   }
  }
 }
}
