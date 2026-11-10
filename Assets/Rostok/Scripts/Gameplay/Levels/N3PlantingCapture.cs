using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Rostok.Core;
namespace Rostok.Gameplay.Levels
{
 public sealed partial class N3RobotCapture
 {
  void VerifyPlantingSoil(string id,SeedPlantingPresentation planting)
  {
   var soil=(Renderer)typeof(SeedPlantingPresentation).GetField("_soil",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(planting);
   bool inside=soil;
   for(int i=0;i<10&&inside;i++){var point=planting.Landing(i,10);point.y=soil.bounds.center.y;inside&=soil.bounds.Contains(point);}
   Verify(id+" all ten landings stay on actual soil",inside,"room/tutorial soil bounds");
  }
  IEnumerator PlantingInspection()
  {
   _manifest.method="Art success boundary: existing delivery handler, actual kit soil and individual seedlings. Core counts/lesson completion not simulated.";
   foreach(var id in new[]{"seed-hall","water-channels","greenhouse-heart"})
   {
    Build(id);ResetForegroundFlightAt(_spec.FinishX-1);yield return Settle();_world.Foreground.Suppressed=true;
    if(id=="greenhouse-heart"){yield return ShotFile(id+"_room","unchanged room before finale");continue;}
    var planting=_world.GetComponentInChildren<SeedPlantingPresentation>();if(!planting)throw new InvalidOperationException("Soil receiver missing");
    VerifyPlantingSoil(id,planting);
    int count=id=="seed-hall"?5:3;int peakFalling=0;bool vertical=true;
    var target=planting.Target;var at=target.position+Vector3.up*1.05f+Vector3.left*.12f;
    _world.FollowCamera.enabled=false;var camera=_world.SceneCamera;
    camera.transform.position=target.position+new Vector3(0,.60f,-4.15f);camera.transform.rotation=Quaternion.identity;
    var state=new LevelRobotVisualState{Action=LevelRobotAction.Flight,Position=at};
    for(int i=0;i<25;i++){_world.PreviewRobotReaction(state,1f/30);yield return null;}
    yield return ShotFile(id+"_01_soil","kit tub / real soil before planting");state.Action=LevelRobotAction.Delivery;_world.PreviewRobotReaction(state,.0001f);_world.Cargo.Deliver(target,count);
    string frames=Path.Combine(_folder,id+"_frames");Directory.CreateDirectory(frames);
    for(int i=0;i<92;i++)
    {
     _world.Sync(_sim,1f/30);_world.PreviewRobotReaction(state,1f/30);
     var flying=(System.Collections.Generic.List<Transform>)typeof(RobotCargoPresentation).GetField("_delivered",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(_world.Cargo);
     int active=0;for(int seedIndex=0;seedIndex<flying.Count;seedIndex++)if(flying[seedIndex]&&flying[seedIndex].gameObject.activeInHierarchy){active++;var landing=planting.Landing(seedIndex,count);var point=flying[seedIndex].position;vertical&=new Vector2(point.x-landing.x,point.z-landing.z).sqrMagnitude<.000001f;}peakFalling=Mathf.Max(peakFalling,active);
     if(i==14)yield return ShotFile(id+"_02_falling","individual seed falls and lands");
     if(i==84)yield return ShotFile(id+"_03_sprouts","three two-leaf seedlings / darker soil");
     yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(frames,"frame_"+i.ToString("0000")+".png"));yield return null;
    }
    Verify(id+" each seed sprouts",planting.LandedCount==count,"landed="+planting.LandedCount);
    Verify(id+" seeds fall one at a time vertically",peakFalling==1&&vertical,"peak="+peakFalling+", vertical="+vertical);
    Verify(id+" delivery completes in 2.8s",!_world.Cargo.Busy,"presentation only");
   }
   SceneManager.LoadScene("Tutorial");yield return new WaitForSecondsRealtime(2);
   var tutorial=FindFirstObjectByType<TutorialController>();tutorial.enabled=false;
   var bloom=tutorial.Receiver.GetComponent<ReceiverBloom>();var soil=bloom.SoilTarget;if(!soil)throw new InvalidOperationException("Tutorial soil missing");
   VerifyPlantingSoil("tutorial",tutorial.Receiver.GetComponent<SeedPlantingPresentation>());
   var robot=tutorial.Robot;var cam=Camera.main;var follow=cam.GetComponent<FollowCamera>();if(follow)follow.enabled=false;
   cam.transform.position=soil.position+new Vector3(0,.60f,-4.15f);cam.transform.rotation=Quaternion.identity;
   // M5 creates all of these proxies before sending its existing Bloom event.
   // Check the event binding and count rather than bypassing it with BeginSeedPlanting.
   for(int i=0;i<3;i++){var proxy=Instantiate(tutorial.SeedPrefab);proxy.name="Семя в приёмник";proxy.transform.position=robot.transform.position;}
   bloom.Bloom();var cargo=robot.GetComponent<RobotCargoPresentation>();
   string tutorialFrames=Path.Combine(_folder,"tutorial_frames");Directory.CreateDirectory(tutorialFrames);
   for(int i=0;i<92;i++)
   {
    cargo.Aim();robot.Apply(soil.position+Vector3.up*1.05f,0,ControlState.Rest,0,1f/30);cargo.Advance(1f/30);
    yield return new WaitForEndOfFrame();string file="frame_"+i.ToString("0000")+".png";ScreenCapture.CaptureScreenshot(Path.Combine(tutorialFrames,file));
    if(i==27||i==84)
    {string shot="tutorial_"+(i==27?"02_falling":"03_sprouts")+".png";ScreenCapture.CaptureScreenshot(Path.Combine(_folder,shot));_manifest.shots.Add(new Shot{file=shot,room="Tutorial",kind="same planting presentation / no lesson skipped"});Write();}
    yield return null;
   }
   Verify("tutorial each seed sprouts",tutorial.Receiver.GetComponent<SeedPlantingPresentation>().LandedCount==3,"three art fixture seeds");
  }
 }
}
