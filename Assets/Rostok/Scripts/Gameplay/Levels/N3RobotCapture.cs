using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Explicit inspection run. Requires N1 grip contract; refuses to substitute successful gameplay with an animation fixture.</summary>
    public sealed partial class N3RobotCapture : MonoBehaviour
    {
        [Serializable] sealed class Shot { public string file, room, kind; public float time, x, robotPixels, subjectPixels, groupPixels, interactionBlend, aheadSeconds; }
        [Serializable] sealed class Check { public string name; public bool passed; public string detail; }
        [Serializable] sealed class Manifest
        {
            public string status="running", error, method="N1 Core snapshot + N3 art. Teleports only to set up shots; reactions use simulation signals/events. Runtime interaction camera and unchanged HUD. Not a full playthrough.";
            public int width,height; public List<Shot> shots=new List<Shot>(); public List<Check> checks=new List<Check>();
            public List<EconomySample> performance=new List<EconomySample>();
        }
        readonly Manifest _manifest=new Manifest();
        string _folder; LevelWorldView _world; LevelSpec _spec; LevelSimulation _sim;
        LevelController _controller; UiRoot _ui; float _runtimeFov;
        ProcessedSignal _signal;
        bool Wide=>Screen.width/(float)Screen.height>2;
        const float Dt=1f/24f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-rostokN3RobotCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3StaticCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3EconomyPerf");if(i<0)i=Array.IndexOf(args,"-rostokN3CrackCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3ForegroundCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3ForegroundPerf");if(i<0)i=Array.IndexOf(args,"-rostokN3ModelsCompareCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3WateringForegroundCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3FinalFlowerCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3PlantingCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3AtmosphereCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3PickupCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3LampsCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3DepthCapture");if(i<0)i=Array.IndexOf(args,"-rostokN3LastGatesCapture");if(i<0||i+1>=args.Length)return;
            UiRoot.ForceTouch=true;LevelSession.ShowSelection=false;LevelSession.SelectedId="seed-hall";
            var go=new GameObject("N3 robot inspection");DontDestroyOnLoad(go);go.AddComponent<N3RobotCapture>()._folder=args[i+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(_folder);
            // Explicit art inspection can run from the release player's menu scene too.
            if(!FindFirstObjectByType<LevelController>()){SceneManager.LoadScene("Level");yield return null;}
            yield return new WaitForSecondsRealtime(3);
            var controller=FindFirstObjectByType<LevelController>();
            if(!controller){Fail("Level controller missing");yield break;}
            controller.enabled=false;_controller=controller;_world=controller.World;_ui=controller.GetComponent<UiRoot>();_runtimeFov=_world.SceneCamera.fieldOfView;
            _world.FollowCamera.ManualUpdate=true;
            RostokApp.Instance.Graphics.SetDiagnosticOverride(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3EconomyPerf")>=0?GraphicsQualityLevel.Economy:GraphicsQualityLevel.High);
            Application.targetFrameRate=60;QualitySettings.vSyncCount=0;
            _manifest.width=Screen.width;_manifest.height=Screen.height;
            var stack=new Stack<IEnumerator>();stack.Push(Run());
            while(stack.Count>0)
            {
                bool moved=false;object next=null;Exception failure=null;
                try{moved=stack.Peek().MoveNext();if(moved)next=stack.Peek().Current;}catch(Exception ex){failure=ex;}
                if(failure!=null){Fail(failure.ToString());yield break;}
                if(!moved){stack.Pop();continue;}
                if(next is IEnumerator nested)stack.Push(nested);else yield return next;
            }
            foreach(var check in _manifest.checks)if(!check.passed){Fail("Failed check: "+check.name+" / "+check.detail);yield break;}
            _manifest.status="passed";Write();yield return new WaitForSecondsRealtime(2);Application.Quit(0);
        }
        IEnumerator Run()
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3LastGatesCapture")>=0){yield return LastGatesInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3ModelsCompareCapture")>=0){_manifest.method="Current final assemblies and kit references, shared studio light and camera; diagnostic only.";yield return Comparisons();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3WateringForegroundCapture")>=0){yield return WateringForegroundInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3FinalFlowerCapture")>=0){yield return FinalFlowerInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3PlantingCapture")>=0){yield return PlantingInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3AtmosphereCapture")>=0){yield return AtmosphereInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3PickupCapture")>=0){yield return PickupInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3LampsCapture")>=0){yield return LampInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3DepthCapture")>=0){yield return DepthInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3ForegroundCapture")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3ForegroundPerf")>=0){yield return ForegroundInspection();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3EconomyPerf")>=0){yield return EconomyPerformance();yield break;}
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3StaticCapture")>=0){yield return StaticScenes();yield break;}
            if(typeof(LevelSpec).GetField("GripSpots")==null)throw new InvalidOperationException("N1 grip Core is required for gameplay inspection capture.");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3CrackCapture")>=0)
            {
                Build("seed-hall");var crackSpot=GripPosition(1);ResetAt(crackSpot.x,crackSpot.y+.8f);yield return Settle();
                yield return Episode("crack-regrow",100,frame=>GripSignal(frame,frame<40?.46f:.96f),frame=>frame==90?"06_capsule_regrown":null);
                Verify("crack effect captured",_manifest.shots.Count==2,"event crack and regrowth");yield break;
            }
            foreach(string id in LevelCatalog.Ids)
            {
                Build(id);yield return new WaitForEndOfFrame();
                var audit=_world.AuditArtSupports(Path.Combine(_folder,id+"_supports.json"));
                Verify(id+" support graph",audit.failed==0,audit.passed+" supported / "+audit.failed+" failed");
                foreach(var stage in new[]{("01_start",0f),("02_middle",_spec.FinishX*.5f),("03_mechanic",MechanicX()),("04_finish",_spec.FinishX-1.5f)})
                {
                    ResetAt(stage.Item2,_spec.Route.CenterAt(stage.Item2));yield return Settle();yield return ShotFile(id+"_"+stage.Item1,"room");
                    if(stage.Item1=="01_start")
                    {Verify(id+" flight robot >=110px",PixelHeight(_world.RobotCameraBounds)>=110f*Screen.height/1080f,"pixels="+PixelHeight(_world.RobotCameraBounds));Verify(id+" flight view >=3s",AheadSeconds()>=3f,"seconds="+AheadSeconds());}
                }
            }
            yield return FittingDetails();
            if(!Wide){yield return StaticScenes();yield break;}
            Build("seed-hall");var spot=GripPosition(0);ResetAt(spot.x,spot.y+.8f);yield return Settle();
            Verify("five seed stations",GripCount()>=4&&GripCount()<=6,GripCount().ToString());
            Verify("seed hall has no loose seeds",_spec.Seeds.Count==0,"Core seeds="+_spec.Seeds.Count);
            yield return ShotFile("01_grip_near","mint flight / look at capsule");
            yield return Episode("grip",108,frame=>GripSignal(frame,.52f),frame=>frame==42?"02_grip_amber_force":frame==54?"03_capsule_absorption":frame==62?"04_grip_celebrate":null);
            Verify("SeedGripped adds one",_sim.Result.SeedsCollected==1,"seeds="+_sim.Result.SeedsCollected);
            Verify("successful grip frees claw",Mode()=="Flight","mode="+Mode());
            Verify("grip returns to flight framing",_world.FollowCamera.InteractionBlend<.02f,"blend="+_world.FollowCamera.InteractionBlend);
            spot=GripPosition(1);ResetAt(spot.x,spot.y+.8f);yield return Settle();
            yield return Episode("crack-regrow",100,frame=>GripSignal(frame,frame<40?.46f:.96f),frame=>frame==90?"06_capsule_regrown":null);
            var available=typeof(LevelSimulation).GetMethod("IsCapsuleAvailable");
            Verify("cracked capsule regrows",available!=null&&(bool)available.Invoke(_sim,new object[]{1}),"N1 availability after 4.16 seconds");

            Build("water-channels");var gate=_spec.Sluices[0];ResetAt(gate.X-.55f,_spec.Route.CenterAt(gate.X));yield return Settle();
            yield return Episode("gate",132,frame=>frame<20||frame>65?Signal(ControlState.Rest,0):Signal(gate.Channel,(gate.Min+gate.Max)*.5f),frame=>frame==35?"07_gate_docked_pull":frame==52?"08_gate_release_nod":frame==105?"09_gate_open":null);
            Verify("gate opens from band hold",_sim.SluiceOpen[0],"GateHoldProgress + simulation open");
            yield return GateTransit();

            Build("greenhouse-heart");var flower=_spec.Flowers[0];ResetAt(flower.X,flower.Y+.55f);yield return Settle();
            yield return Episode("water",100,frame=>frame<15?Signal(ControlState.Rest,0):frame<20?Signal(ControlState.Both,.5f):frame<25?Signal(ControlState.Rest,0):frame<37?Signal(ControlState.Up,.05f):frame<59?Signal(ControlState.Up,(flower.Min+flower.Max)*.5f):Signal(ControlState.Rest,0),frame=>frame==33?"10_water_outside_band_no_jet":frame==48?"11_water_blue_jet":frame==66?"12_water_flower_open":null);
            Verify("flower watered from first band",_sim.FlowerWatered[0],"FlowerWatered[0]");

            var finalIndex=_spec.FinalFlowerIndex;var finalFlower=_spec.Flowers[finalIndex];ResetAt(finalFlower.X,finalFlower.Y+.7f);yield return Settle();
            yield return Episode("finale",192,frame=>frame>18&&frame<85?Signal(ControlState.Up,(finalFlower.Min+finalFlower.Max)*.5f):Signal(ControlState.Rest,0),frame=>frame==14?"13_finale_bud":frame==60?"14_finale_watering":frame==119?"15_finale_celebrate_big":frame==180?"16_finale_bloom":null);
            Verify("finale camera stays close",_world.InteractionCameraActive&&_world.FollowCamera.InteractionBlend>.99f,"blend="+_world.FollowCamera.InteractionBlend);
            Verify("finale head <=35 percent",PixelHeight(_world.FinaleInteractionBounds)<=Screen.height*.35f,"head pixels="+PixelHeight(_world.FinaleInteractionBounds));
            Verify("finale reaches one",_sim.FinaleProgress>.999f,"FinaleProgress="+_sim.FinaleProgress);

            Build("seed-hall");spot=GripPosition(0);ResetAt(spot.x,spot.y+.8f);yield return Settle();
            for(int frame=0;frame<62;frame++)
            { _sim.Flight.Teleport(spot.x,spot.y+.8f);_signal=GripSignal(frame,.52f);_sim.Step(_signal,Dt);Pose(Dt);yield return null; }
            Verify("delivery has collected seed",_sim.Result.SeedsCollected==1,"seeds="+_sim.Result.SeedsCollected);
            _sim.Flight.Teleport(_spec.FinishX-2f,_spec.FinishY);_world.FollowCamera.Snap(_world.Point(_spec.FinishX-2f,_spec.FinishY));yield return Settle();
            yield return Episode("delivery",100,frame=>Signal(ControlState.Rest,0),frame=>null,true);
            Verify("delivery reaches finish",_sim.Finished,"Finished="+_sim.Finished);
            ResetAt(6,_spec.Route.CenterAt(6));yield return Settle();
            yield return Episode("wall",62,frame=>Signal(ControlState.Rest,0),frame=>frame==23?"19_wall_flinch":null,false,true);
            Verify("wall bump event",_sim.Result.WallBumps>0,"bumps="+_sim.Result.WallBumps);
            yield return Comparisons();
            yield return StaticScenes();
        }
        static ProcessedSignal GripSignal(int f,float force)=>f<15?Signal(ControlState.Rest,0):f<20?Signal(ControlState.Both,.5f):f<25?Signal(ControlState.Rest,0):f<50?Signal(ControlState.Down,force):Signal(ControlState.Rest,0);
        IEnumerator Episode(string name,int frames,Func<int,ProcessedSignal> signal,Func<int,string> key,bool delivery=false,bool wall=false)
        {
            string folder=Path.Combine(_folder,name+"-frames");Directory.CreateDirectory(folder);
            float setupX=_sim.Flight.X,setupY=_sim.Flight.Y;bool crackedShot=false;int crackFrame=-1,deliveryFrame=-1;
            for(int frame=0;frame<frames;frame++)
            {
                if(wall&&frame==18)_sim.Flight.Teleport(6,_spec.Route.CenterAt(6)+_spec.Profile.CorridorHalfHeight+1f);
                if(!delivery&&!wall)_sim.Flight.Teleport(setupX,setupY);
                _signal=signal(frame);_sim.Step(_signal,Dt);Pose(Dt);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,"frame-"+frame.ToString("D4")+".png"));
                if(name=="grip"&&(frame==16||frame==24||frame==42))yield return ShotFile(frame==16?"20_zoom_entry":frame==24?"21_zoom_middle":"22_zoom_settled","camera transition");
                if(name=="crack-regrow"&&crackFrame<0&&_world.RobotAction==LevelRobotAction.CapsuleCrack)crackFrame=frame;
                if(name=="crack-regrow"&&!crackedShot&&crackFrame>=0&&frame>=crackFrame+5)
                {crackedShot=true;yield return ShotFile("05_capsule_crack_retract","crack event, first visible frame");}
                if(name=="finale"&&(frame==28||frame==46||frame==76||frame==94||frame==148||frame==188))
                    yield return ShotFile("finale_stage_"+frame.ToString("D3"),"bud, swelling, outer petals, inner petals, settle, sway");
                if(name=="delivery"&&deliveryFrame<0&&_world.RobotAction==LevelRobotAction.Delivery)deliveryFrame=frame;
                if(name=="delivery"&&deliveryFrame>=0&&(frame==deliveryFrame+4||frame==deliveryFrame+26))
                    yield return ShotFile(frame==deliveryFrame+4?"17_delivery_drop_into":"18_delivery_celebrate","actual drop then sprout and delayed celebration");
                var keyName=key(frame);
                if(keyName!=null)
                {
                    if(keyName=="02_grip_amber_force")Verify("claw contacts capsule",Vector3.Distance(_world.Robot.GripPoint.position,_world.GripCapsuleTarget(0).position)<.18f,"distance="+Vector3.Distance(_world.Robot.GripPoint.position,_world.GripCapsuleTarget(0).position));
                    if(keyName=="07_gate_docked_pull")Verify("claw contacts gate handle",Vector3.Distance(_world.Robot.GripPoint.position,_world.GateHandleTarget(0).position)<.22f,"distance="+Vector3.Distance(_world.Robot.GripPoint.position,_world.GateHandleTarget(0).position));
                    if(keyName=="10_water_outside_band_no_jet")Verify("off-band water is invisible",!_world.WaterJetActive,"WaterJetActive="+_world.WaterJetActive);
                    if(keyName=="15_finale_celebrate_big")Verify("big celebration follows visible bloom",_world.FinaleVisibleProgress>.98f&&_world.RobotAction==LevelRobotAction.Finale,"bloom="+_world.FinaleVisibleProgress+", action="+_world.RobotAction);
                    if(keyName=="11_water_blue_jet")Verify("valid water has visible fall",_world.WaterJetActive&&Vector3.Distance(_world.WaterJetOrigin,_world.WaterJetTarget)>.3f,"active="+_world.WaterJetActive+", length="+Vector3.Distance(_world.WaterJetOrigin,_world.WaterJetTarget));
                    if(keyName=="02_grip_amber_force"||keyName=="07_gate_docked_pull"||keyName=="11_water_blue_jet"||keyName=="16_finale_bloom")
                    {
                        var group=_world.RobotCameraBounds;group.Encapsulate(_world.InteractionSubjectBounds);float pixels=PixelHeight(group);
                        Verify(keyName+" interaction fills third",pixels>=Screen.height*.26f&&pixels<=Screen.height*.46f,"group pixels="+pixels+", robot="+PixelHeight(_world.RobotCameraBounds));
                    }
                    yield return ShotFile(keyName,name);
                }
            }
        }
        IEnumerator GateTransit()
        {
            var center=_world.GatePassCenter(0);
            foreach(float offset in new[]{-1.35f,0f,1.35f})
            {
                _sim.Flight.Teleport(center.x+offset,center.y);yield return Settle();
                yield return ShotFile("gate_transit_game_"+(offset<0?"before":offset>0?"after":"center"),"runtime transit");
            }
            _world.FollowCamera.enabled=false;
            var camera=_world.SceneCamera;
            foreach(int angle in new[]{1,2,3})
                foreach(float offset in new[]{-1.35f,0f,1.35f})
                {
                    _sim.Flight.Teleport(center.x+offset,center.y);for(int i=0;i<20;i++)Pose(.04f);
                    Vector3 look=center+Vector3.up*.05f;
                    camera.transform.position=look+new Vector3(angle==1?-6.6f:6.6f,angle==3?2.3f:1.25f,-9.5f);
                    camera.transform.LookAt(look);camera.fieldOfView=35;
                    yield return ShotFile("gate_transit_"+angle+"_"+(offset<0?"before":offset>0?"after":"center"),"transit");
                }
            Verify("retracted gate clears robot",_world.GateVisualPassable(0),"fraction="+_world.GateVisualOpenFraction(0));
        }
        IEnumerator FittingDetails()
        {
            foreach(string id in LevelCatalog.Ids)
            {
                Build(id);yield return Settle();
                _world.FollowCamera.enabled=false;
                Transform lamp=null,receiver=null;
                foreach(var t in _world.GetComponentsInChildren<Transform>(true))
                {if(t.name=="30-lamp-wall" && lamp==null)lamp=t;if(t.name=="Приёмник на наборном пьедестале")receiver=t;}
                if(lamp)
                {
                    var look=ArtFixtureGeometry.Bounds(lamp).center;
                    _world.SceneCamera.transform.position=look+new Vector3(-2f,.5f,-3.8f);_world.SceneCamera.transform.LookAt(look);
                    yield return ShotFile(id+"_lamp_mount_close","rear plate and column contact");
                }
                if(receiver)
                {
                    Transform pedestal=null,bowl=null;
                    foreach(Transform child in receiver){if(child.name=="11-column-short")pedestal=child;if(child.name=="23-seed-receiver")bowl=child;}
                    var pb=ArtFixtureGeometry.Bounds(pedestal);var bb=ArtFixtureGeometry.Named(bowl,"_Static_Body").bounds;
                    Verify(id+" receiver seating",Mathf.Abs(pb.center.x-bb.center.x)<.005f&&Mathf.Abs(pb.center.z-bb.center.z)<.005f&&Mathf.Abs(pb.max.y-bb.min.y)<.005f&&Mathf.Abs(pb.size.x-pb.size.z)<.005f,"centred body, zero vertical gap, square pedestal footprint");
                    var look=ArtFixtureGeometry.Bounds(receiver).center;
                    _world.SceneCamera.fieldOfView=45f;
                    _world.SceneCamera.transform.position=look+new Vector3(-3.8f,2f,-6.5f);_world.SceneCamera.transform.LookAt(look);
                    yield return ShotFile(id+"_receiver_seated_close","centred level receiver / pedestal top");
                }
                if(_spec.Sluices.Count>0)
                {
                    var gate=_world.GateAssemblyRoot(0);var look=ArtFixtureGeometry.Bounds(gate).center;
                    _world.SceneCamera.fieldOfView=42f;
                    foreach(bool open in new[]{false,true})
                    {
                        _world.ArtPreviewGate(0,open?1f:0f,open,1f);
                        _world.SceneCamera.transform.position=look+new Vector3(-5f,1.5f,-7.5f);_world.SceneCamera.transform.LookAt(look);
                        yield return ShotFile(id+"_gate_groove_"+(open?"open":"closed"),"rear groove clearance close view");
                    }
                }
            }
        }
        IEnumerator StaticScenes()
        {
            foreach(string scene in new[]{"MainMenu","Tutorial"})
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(scene);yield return new WaitForSecondsRealtime(2f);
                foreach(var follow in FindObjectsByType<FollowCamera>(FindObjectsSortMode.None))follow.enabled=false;
                var controller=FindFirstObjectByType<TutorialController>();if(controller)controller.enabled=false;
                var camera=Camera.main;
                yield return StaticShot(scene+"_game",scene,"game camera / mounted scenery");
                var set=GameObject.Find(scene=="MainMenu"?"Conservatory corner":"Conservatory corridor").transform;
                foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))doc.rootVisualElement.style.display=DisplayStyle.None;
                Transform pendant=null;
                foreach(Transform t in set)if(t.name.StartsWith("Подвес: 29-lamp",StringComparison.Ordinal)){pendant=t;break;}
                if(pendant)
                {
                    var look=ArtFixtureGeometry.Bounds(pendant).center+Vector3.up*.3f;
                    camera.transform.position=look+new Vector3(-2.5f,.5f,-4.5f);camera.transform.LookAt(look);
                    yield return StaticShot(scene+"_chain_close",scene,"visible pendant chain and kit beam");
                }
                if(scene=="Tutorial")
                {
                    var receiver=GameObject.Find("Receiver");var look=ArtFixtureGeometry.Bounds(receiver.transform).center;
                    camera.transform.position=look+new Vector3(-2.5f,1.2f,-4.2f);camera.transform.LookAt(look);
                    yield return StaticShot("Tutorial_receiver_close",scene,"centred receiver and grounded pedestal");
                }
            }
        }
        IEnumerator StaticShot(string name,string scene,string kind)
        {
            yield return new WaitForEndOfFrame();string file=name+".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(_folder,file));
            _manifest.shots.Add(new Shot{file=file,room=scene,kind=kind});Write();yield return null;
        }
        IEnumerator Comparisons()
        {
            foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))doc.rootVisualElement.style.display=DisplayStyle.None;
            foreach(string kind in new[]{"capsule","gate","receiver","daisy","shrub","lavender","finale"})
            {
                Build(kind=="capsule"||kind=="receiver"?"seed-hall":kind=="gate"?"water-channels":"greenhouse-heart");
                ResetAt(0,_spec.Route.CenterAt(0));yield return Settle();
                if(_world.Foreground)_world.Foreground.Suppressed=true;
                if(_world.Atmosphere)_world.Atmosphere.gameObject.SetActive(false);
                _world.DepthFocus.Suppressed=true;_world.DepthFocus.Refresh();
                Transform subject=null;string[] refs;bool plants=false;float yaw=0;
                if(kind=="capsule"){subject=_world.GripStationRoot(0);refs=new[]{"28-seed-jar","20-seed-bank-niche","32-seed-shelf"};}
                else if(kind=="gate"){subject=_world.GateAssemblyRoot(0);refs=new[]{"19-stone-portal","25-gate-emitter","30-lamp-wall"};yaw=-90;}
                else if(kind=="receiver")
                {
                    foreach(var t in _world.GetComponentsInChildren<Transform>())if(t.name=="Приёмник на наборном пьедестале"){subject=t;break;}
                    refs=new[]{"23-seed-receiver","11-column-short","22-dock-finish"};
                }
                else
                {
                    string prefix=kind=="finale"?"Сердце оранжереи: большое растение":"Поливаемое растение в горшке "+(kind=="daisy"?1:kind=="shrub"?2:3);
                    foreach(var t in _world.GetComponentsInChildren<Transform>())if(t.name.StartsWith(prefix,StringComparison.Ordinal)){subject=t;break;}
                    refs=new[]{"03-daisy-white","11-shrub-flowering","24-lavender-cluster"};plants=true;
                    if(kind=="finale")_world.PreviewFinale(1,5f);
                    else _world.PreviewFlower(kind=="daisy"?0:kind=="shrub"?1:2,1f);
                }
                if(!subject)throw new InvalidOperationException("Comparison subject missing "+kind);
                var row=_world.CreateModelComparison(subject,refs,plants,yaw);yield return new WaitForSecondsRealtime(.2f);
                yield return ShotFile("compare_"+kind,"model comparison / shared light and camera");Destroy(row);yield return null;
            }
        }
        float MechanicX()=>_spec.Id=="seed-hall"?GripPosition(0).x:_spec.Sluices.Count>0?_spec.Sluices[0].X-.55f:_spec.Flowers[0].X;
        void Build(string id)
        {
            _spec=LevelCatalog.Create(id,DifficultyLevel.Normal,.5f);_world.Build(_spec,_spec.Profile);_world.LevelSigns?.SetVisible(false);
            _world.Robot.gameObject.SetActive(true);_world.FollowCamera.enabled=true;
            _world.FollowCamera.ManualUpdate=true;_world.SceneCamera.fieldOfView=_runtimeFov;_world.SceneCamera.transform.rotation=Quaternion.identity;_sim=new LevelSimulation(_spec);
        }
        void ResetAt(float x,float y)
        {
            _sim=new LevelSimulation(_spec);_sim.Flight.Teleport(x,y);_signal=Signal(ControlState.Rest,0);
            for(int i=0;i<_sim.SluiceOpen.Length;i++)_sim.SluiceOpen[i]=_spec.Sluices[i].X<x;
            _world.FollowCamera.Snap(_world.Point(x,y));
        }
        void AdvanceClock(float seconds)
        {
            float x=_sim.Flight.X,y=_sim.Flight.Y;
            while(seconds>.001f){float step=Mathf.Min(.02f,seconds);_sim.Flight.Teleport(0,_spec.Route.CenterAt(0));_sim.Step(Signal(ControlState.Rest,0),step);seconds-=step;}
            _sim.Flight.Teleport(x,y);
        }
        IEnumerator Settle(){for(int i=0;i<26;i++){Pose(.04f);yield return null;}}
        void Pose(float dt)
        {
            _world.UpdateCorridor(_sim,dt);_world.Sync(_sim,dt);_world.SyncRobotReactions(_sim,_signal,dt);
            if(_world.FollowCamera.enabled){_world.FollowCamera.Follow(_world.RobotVisualPoint);_world.FollowCamera.Advance(dt);}
            if(_controller)
            {
                typeof(LevelController).GetField("_simulation",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(_controller,_sim);
                typeof(LevelController).GetField("_spec",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(_controller,_spec);
                _controller.DebugRefreshHud();
            }
        }
        Vector2 GripPosition(int index)
        {
            var list=(System.Collections.IList)typeof(LevelSpec).GetField("GripSpots").GetValue(_spec);var spot=list[index];var t=spot.GetType();
            return new Vector2((float)t.GetField("X").GetValue(spot),(float)t.GetField("Y").GetValue(spot));
        }
        int GripCount()=>((System.Collections.IList)typeof(LevelSpec).GetField("GripSpots").GetValue(_spec)).Count;
        string Mode()=>typeof(LevelSimulation).GetProperty("CurrentMode").GetValue(_sim).ToString();
        IEnumerator ShotFile(string file,string kind)
        {
            yield return new WaitForEndOfFrame();file+=".png";ScreenCapture.CaptureScreenshot(Path.Combine(_folder,file));
            var group=_world.RobotCameraBounds;group.Encapsulate(_world.InteractionSubjectBounds);
            _manifest.shots.Add(new Shot{file=file,room=_spec.Id,kind=kind,time=_sim.Time,x=_sim.Flight.X,robotPixels=PixelHeight(_world.RobotCameraBounds),subjectPixels=PixelHeight(_world.InteractionSubjectBounds),groupPixels=PixelHeight(group),interactionBlend=_world.FollowCamera.InteractionBlend,aheadSeconds=AheadSeconds()});Write();yield return null;
        }
        void LateUpdate(){if(_ui&&_ui.Gauges!=null)_ui.Gauges.Refresh(_signal,RostokApp.Instance.Settings.Channels);}
        float PixelHeight(Bounds bounds)
        {
            if(bounds.size.sqrMagnitude<.000001f)return 0f;
            float min=float.PositiveInfinity,max=float.NegativeInfinity;
            for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            {var p=_world.SceneCamera.WorldToScreenPoint(bounds.center+Vector3.Scale(bounds.extents,new Vector3(x,y,z)));if(p.z>0){min=Mathf.Min(min,p.y);max=Mathf.Max(max,p.y);}}
            return max-min;
        }
        float AheadSeconds()
        {
            var point=_world.RobotVisualPoint;var cam=_world.SceneCamera;float depth=cam.WorldToScreenPoint(point).z;
            var right=cam.ScreenToWorldPoint(new Vector3(Screen.width,Screen.height*.5f,depth));return (right.x-point.x)/_spec.Profile.ForwardSpeed;
        }
        void Verify(string name,bool passed,string detail){_manifest.checks.Add(new Check{name=name,passed=passed,detail=detail});Write();}
        static ProcessedSignal Signal(ControlState state,float value)=>new ProcessedSignal(state==ControlState.Up||state==ControlState.Both?value:0,state==ControlState.Down||state==ControlState.Both?value:0,state==ControlState.Up||state==ControlState.Both,state==ControlState.Down||state==ControlState.Both,state,state==ControlState.Up||state==ControlState.Both?value:0,state==ControlState.Down||state==ControlState.Both?value:0);
        void Write()=>File.WriteAllText(Path.Combine(_folder,"manifest.json"),JsonUtility.ToJson(_manifest,true));
        void Fail(string error){_manifest.status="failed";_manifest.error=error;Write();Debug.LogError(error);Application.Quit(2);}
    }
}
