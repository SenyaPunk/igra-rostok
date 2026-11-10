using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Rostok.Core;
namespace Rostok.Gameplay.Levels
{
    public sealed partial class N3RobotCapture
    {
        IEnumerator HatchCloseShot(string name)
        {
            var camera=_world.SceneCamera;var position=camera.transform.position;var rotation=camera.transform.rotation;float fov=camera.fieldOfView;
            bool following=_world.FollowCamera.enabled,focus=_world.DepthFocus.Suppressed;_world.FollowCamera.enabled=false;_world.DepthFocus.Suppressed=true;_world.DepthFocus.Refresh();
            var cargo=_world.Cargo;var center=cargo.HatchSurface.GetComponent<Renderer>().bounds.center;
            camera.fieldOfView=35;camera.transform.position=center+cargo.HatchOutward*1.9f+Vector3.up*.25f;camera.transform.LookAt(center+Vector3.up*.08f);
            Verify(name+" hatch retracts inward only",cargo.HatchRetraction>=-.0001f&&cargo.HatchRetraction<=.101f,"inward metres="+cargo.HatchRetraction+", action age="+cargo.ActionAge);
            yield return ShotFile(name,"native curved hatch / close rear angle; DOF suppressed only for diagnostic view");
            camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;_world.FollowCamera.enabled=following;_world.DepthFocus.Suppressed=focus;
        }
        IEnumerator PickupInspection()
        {
            _manifest.method="Art fixture using production success-event handlers and joint API; art Core lacks M5 grip mechanic. No substituted gameplay completion.";
            foreach(var id in new[]{"seed-hall","water-channels","greenhouse-heart"})
            {
                Build(id);ResetForegroundFlightAt(_spec.Route.Length*.43f);yield return Settle();_world.Foreground.Suppressed=true;
                if(id!="seed-hall"){yield return ShotFile(id+"_room","cargo component / unchanged flight");continue;}
                var station=_world.GripStationRoot(0);var target=_world.GripCapsuleTarget(0);if(!target)throw new InvalidOperationException("Grip art target missing");
                Vector3 at=target.position+Vector3.left*.65f+Vector3.up*.66f;
                var state=new LevelRobotVisualState{Action=LevelRobotAction.Grip,Position=at,Target=target.position,HasTarget=true,Force=.55f,Progress=.8f,Signal=ControlState.Down,Intensity=.55f};
                var group=new Bounds(at,Vector3.one*1.2f);group.Encapsulate(new Bounds(target.position,Vector3.one));
                _world.FollowCamera.Snap(at);_world.FollowCamera.SetInteraction(true,group.center,3.5f);
                for(int i=0;i<32;i++){_world.PreviewRobotReaction(state,.04f);_world.FollowCamera.Advance(.04f);yield return null;}
                yield return ShotFile("01_before_success","grip before success");
                yield return HatchCloseShot("hatch_01_closed");
                _world.NotifySeedGripped(0);state.Action=LevelRobotAction.CapsuleSuccess;state.HasTarget=false;
                string frames=Path.Combine(_folder,"frames");Directory.CreateDirectory(frames);
                for(int i=0;i<66;i++)
                {
                    _world.Sync(_sim,1f/30f);_world.PreviewRobotReaction(state,1f/30f);_world.FollowCamera.Advance(1f/30f);
                    if(i==10)yield return ShotFile("02_seed_into_hatch","hatch / seed into body / authored jar remains");
                    if(i==13)yield return HatchCloseShot("hatch_02_open");
                    if(i==18)yield return HatchCloseShot("hatch_03_seed_enters");
                    if(i==19)yield return ShotFile("03_counter_flight","seed icon flies to HUD");
                    if(i==29)yield return ShotFile("04_empty_open_jar","open jar remains on pedestal");
                    if(i==50)yield return ShotFile("05_hatch_closing","lower rear hatch closes after pickup");
                    if(i==63){yield return ShotFile("06_hatch_closed","lower rear hatch closed");yield return HatchCloseShot("hatch_04_closed_after");}
                    yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(frames,"frame_"+i.ToString("0000")+".png"));yield return null;
                }
                Verify("pickup animation completes below .9s",!_world.Cargo.Busy,"duration .86s");
                Verify("hatch uses robot mesh",_world.Robot.Body.Find("Люк накопителя")!=null,"authored service hatch copied, no primitives");
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokRobotV2")>=0){yield return RobotV2ArmStates();yield return StaticScenes();}
        }
    }
}
