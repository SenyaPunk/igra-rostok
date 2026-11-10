using System.Collections;
using UnityEngine;
using Rostok.Core;
namespace Rostok.Gameplay.Levels {
 public sealed partial class N3RobotCapture {
  IEnumerator RobotV2Pose(string name,LevelRobotVisualState state){
   var group=new Bounds(state.Position,Vector3.one*1.2f);if(state.HasTarget)group.Encapsulate(new Bounds(state.Target,Vector3.one*.8f));
   _world.FollowCamera.Snap(state.Position);_world.FollowCamera.SetInteraction(true,group.center,4f);
   for(int i=0;i<35;i++){_world.PreviewRobotReaction(state,.04f);_world.FollowCamera.Advance(.04f);yield return null;}
   var rig=_world.Robot;var grip=rig.GripPoint.position;var shoulder=FindRobotJoint("RST_Gripper_SHOULDER_PIVOT");var wrist=FindRobotJoint("RST_Gripper_WRIST_PIVOT");
   var shoulderAt=shoulder.position;var wristAt=wrist.position;
   var sleeves=rig.GetComponent<RobotArmSleeves>();sleeves.RefreshGeometry();
   var visible=_world.RobotCameraBounds;
   if(state.HasTarget)visible.Encapsulate(new Bounds(state.Target,Vector3.one*.5f));
   FrameRobotV2(visible);
   Verify(name+" geometry keeps original pivots and grip",Vector3.Distance(grip,rig.GripPoint.position)<.00001f&&Vector3.Distance(shoulderAt,shoulder.position)<.00001f&&Vector3.Distance(wristAt,wrist.position)<.00001f,"no animation transform changes");
   if(state.Action==LevelRobotAction.Grip||state.Action==LevelRobotAction.GateHold)
    Verify(name+" claw contacts target",Vector3.Distance(rig.GripPoint.position,state.Target)<.22f,"distance="+Vector3.Distance(rig.GripPoint.position,state.Target));
   if(state.Action==LevelRobotAction.Water)
    Verify(name+" stream begins at claw",_world.WaterJetActive&&Vector3.Distance(_world.WaterJetOrigin,rig.GripPoint.position)<.001f,"jet from unchanged GripPoint");
   yield return ShotFile("arm_"+name,"production rig API / geometry-only sleeves");
  }
  void FrameRobotV2(Bounds bounds){
   var camera=_world.SceneCamera;
   _world.FollowCamera.enabled=false;
   // The actual rendered rig includes the leaf and delivery hover offset.
   float distance=Mathf.Max(bounds.size.y,bounds.size.x/camera.aspect)*.75f/Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
   camera.transform.position=bounds.center+Vector3.back*Mathf.Max(3f,distance);
   camera.transform.LookAt(bounds.center);
  }
  Transform FindRobotJoint(string name){foreach(var t in _world.Robot.GetComponentsInChildren<Transform>(true))if(t.name==name)return t;throw new System.InvalidOperationException(name);}
  IEnumerator RobotV2ArmStates(){
   Build("seed-hall");ResetAt(5,_spec.Route.CenterAt(5));yield return Settle();_world.Foreground.Suppressed=true;
   yield return RobotV2Pose("flight",new LevelRobotVisualState{Action=LevelRobotAction.Flight,Position=_world.Point(5,_spec.Route.CenterAt(5))});
   var target=_world.GripCapsuleTarget(0).position;
   yield return RobotV2Pose("grip",new LevelRobotVisualState{Action=LevelRobotAction.Grip,Position=target+Vector3.left*.65f+Vector3.up*.66f,Target=target,HasTarget=true,Force=.55f,Progress=.5f,Channel=ControlState.Down});
   Build("water-channels");ResetAt(_spec.Sluices[0].X-.55f,_spec.Route.CenterAt(_spec.Sluices[0].X));yield return Settle();_world.Foreground.Suppressed=true;
   target=_world.GateHandleTarget(0).position;
   yield return RobotV2Pose("gate",new LevelRobotVisualState{Action=LevelRobotAction.GateHold,Position=_world.GateDockPoint(0),Target=target,HasTarget=true,Force=.6f,Progress=.5f,Channel=ControlState.Up});
   Build("greenhouse-heart");ResetAt(_spec.Flowers[0].X,_spec.Flowers[0].Y);yield return Settle();_world.Foreground.Suppressed=true;
   target=_world.Point(_spec.Flowers[0].X,_spec.Flowers[0].Y);
   yield return RobotV2Pose("watering",new LevelRobotVisualState{Action=LevelRobotAction.Water,Position=target+new Vector3(-.78f,.78f,0),Target=target,HasTarget=true,WaterActive=true,Channel=ControlState.Up});
   target=_world.FinaleWaterTarget;
   for(int i=0;i<3;i++){
    var side=i==0?new Vector3(-1.9f,1f,-.35f):i==1?new Vector3(1.9f,.35f,-.35f):new Vector3(0,2.2f,-.35f);
    yield return RobotV2Pose("finale_"+(i+1),new LevelRobotVisualState{Action=LevelRobotAction.Water,Position=target+side,Target=target,HasTarget=true,WaterActive=true,Channel=i==1?ControlState.Down:ControlState.Up});
   }
   Build("seed-hall");ResetAt(_spec.FinishX-1,_spec.FinishY);yield return Settle();_world.Foreground.Suppressed=true;
   var planting=_world.GetComponentInChildren<SeedPlantingPresentation>();
   _world.Cargo.Deliver(planting.transform,3);
   var delivery=new LevelRobotVisualState{Action=LevelRobotAction.Delivery,Position=_world.Point(_spec.FinishX-1,_spec.FinishY)};
   for(int i=0;i<22;i++){_world.PreviewRobotReaction(delivery,.04f);yield return null;}
   var plantingBounds=_world.RobotCameraBounds;
   plantingBounds.Encapsulate(ArtFixtureGeometry.Bounds(planting.transform));
   FrameRobotV2(plantingBounds);
   yield return ShotFile("arm_planting","production cargo and planting API");
   yield return HatchCloseShot("hatch_05_planting");
  }
 }
}
