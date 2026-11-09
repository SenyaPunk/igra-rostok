using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Explicit inspection run. Requires N1 grip contract; refuses to substitute successful gameplay with an animation fixture.</summary>
    public sealed class N3RobotCapture : MonoBehaviour
    {
        [Serializable] sealed class Shot { public string file, room, kind; public float time, x; }
        [Serializable] sealed class Check { public string name; public bool passed; public string detail; }
        [Serializable] sealed class Manifest
        {
            public string status="running", error, method="N1 Core snapshot + N3 art. Teleports only to set up shots; reactions use simulation signals/events. HUD hidden. Not a full playthrough.";
            public int width,height; public List<Shot> shots=new List<Shot>(); public List<Check> checks=new List<Check>();
        }
        readonly Manifest _manifest=new Manifest();
        string _folder; LevelWorldView _world; LevelSpec _spec; LevelSimulation _sim;
        ProcessedSignal _signal;
        bool Wide=>Screen.width/(float)Screen.height>2;
        const float Dt=1f/24f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-rostokN3RobotCapture");if(i<0||i+1>=args.Length)return;
            LevelSession.ShowSelection=false;LevelSession.SelectedId="seed-hall";
            var go=new GameObject("N3 robot inspection");DontDestroyOnLoad(go);go.AddComponent<N3RobotCapture>()._folder=args[i+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(_folder);yield return new WaitForSecondsRealtime(3);
            var controller=FindFirstObjectByType<LevelController>();
            if(!controller){Fail("Level controller missing");yield break;}
            controller.enabled=false;_world=controller.World;
            foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))doc.rootVisualElement.style.display=DisplayStyle.None;
            RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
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
            if(typeof(LevelSpec).GetField("GripSpots")==null)throw new InvalidOperationException("N1 grip Core is required for gameplay inspection capture.");
            foreach(string id in LevelCatalog.Ids)
            {
                Build(id);yield return new WaitForEndOfFrame();
                var audit=_world.AuditArtSupports(Path.Combine(_folder,id+"_supports.json"));
                Verify(id+" support graph",audit.failed==0,audit.passed+" supported / "+audit.failed+" failed");
                foreach(var stage in new[]{("01_start",0f),("02_middle",_spec.FinishX*.5f),("03_mechanic",MechanicX()),("04_finish",_spec.FinishX-1.5f)})
                {
                    ResetAt(stage.Item2,_spec.Route.CenterAt(stage.Item2));yield return Settle();yield return ShotFile(id+"_"+stage.Item1,"room");
                }
            }
            if(!Wide)yield break;
            Build("seed-hall");var spot=GripPosition(0);ResetAt(spot.x,spot.y+.8f);yield return Settle();
            Verify("five seed stations",GripCount()>=4&&GripCount()<=6,GripCount().ToString());
            Verify("seed hall has no loose seeds",_spec.Seeds.Count==0,"Core seeds="+_spec.Seeds.Count);
            yield return ShotFile("01_grip_near","mint flight / look at capsule");
            yield return Episode("grip",108,frame=>GripSignal(frame,.52f),frame=>frame==33?"02_grip_amber_force":frame==54?"03_capsule_absorption":frame==85?"04_grip_celebrate":null);
            Verify("SeedGripped adds one",_sim.Result.SeedsCollected==1,"seeds="+_sim.Result.SeedsCollected);
            Verify("successful grip frees claw",Mode()=="Flight","mode="+Mode());
            spot=GripPosition(1);ResetAt(spot.x,spot.y+.8f);yield return Settle();
            yield return Episode("crack-regrow",100,frame=>GripSignal(frame,.96f),frame=>frame==38?"05_capsule_crack_retract":frame==90?"06_capsule_regrown":null);
            var available=typeof(LevelSimulation).GetMethod("IsCapsuleAvailable");
            Verify("cracked capsule regrows",available!=null&&(bool)available.Invoke(_sim,new object[]{1}),"N1 availability after 4.16 seconds");

            Build("water-channels");var gate=_spec.Sluices[0];ResetAt(gate.X-.55f,_spec.Route.CenterAt(gate.X));yield return Settle();
            yield return Episode("gate",132,frame=>frame<20||frame>65?Signal(ControlState.Rest,0):Signal(gate.Channel,(gate.Min+gate.Max)*.5f),frame=>frame==35?"07_gate_docked_pull":frame==67?"08_gate_release_nod":frame==105?"09_gate_open":null);
            Verify("gate opens from band hold",_sim.SluiceOpen[0],"GateHoldProgress + simulation open");
            yield return GateTransit();

            Build("greenhouse-heart");var flower=_spec.Flowers[0];ResetAt(flower.X,flower.Y+.55f);AdvanceClock(Mathf.Max(0,flower.OpenFrom+.2f));yield return Settle();
            yield return Episode("water",100,frame=>frame<15?Signal(ControlState.Rest,0):frame<20?Signal(ControlState.Both,.5f):frame<25?Signal(ControlState.Rest,0):frame<37?Signal(ControlState.Up,.05f):frame<59?Signal(ControlState.Up,(flower.Min+flower.Max)*.5f):Signal(ControlState.Rest,0),frame=>frame==33?"10_water_outside_band_no_jet":frame==48?"11_water_blue_jet":frame==86?"12_water_flower_open":null);
            Verify("flower watered from first band",_sim.FlowerWatered[0],"FlowerWatered[0]");

            var finalIndex=N3LevelContract.FinalFlowerIndex(_spec);var finalFlower=_spec.Flowers[finalIndex];ResetAt(finalFlower.X,finalFlower.Y+.7f);yield return Settle();
            yield return Episode("finale",192,frame=>frame>18&&frame<85?Signal(ControlState.Up,(finalFlower.Min+finalFlower.Max)*.5f):Signal(ControlState.Rest,0),frame=>frame==14?"13_finale_bud":frame==60?"14_finale_watering":frame==119?"15_finale_celebrate_big":frame==180?"16_finale_bloom":null);
            Verify("finale reaches one",N3LevelContract.FinaleProgress(_sim)>.999f,"FinaleProgress="+N3LevelContract.FinaleProgress(_sim));

            Build("seed-hall");spot=GripPosition(0);ResetAt(spot.x,spot.y+.8f);yield return Settle();
            for(int frame=0;frame<62;frame++)
            { _sim.Flight.Teleport(spot.x,spot.y+.8f);_signal=GripSignal(frame,.52f);_sim.Step(_signal,Dt);Pose(Dt);yield return null; }
            Verify("delivery has collected seed",_sim.Result.SeedsCollected==1,"seeds="+_sim.Result.SeedsCollected);
            _sim.Flight.Teleport(_spec.FinishX-2f,_spec.FinishY);_world.FollowCamera.Snap(_world.Point(_spec.FinishX-2f,_spec.FinishY));yield return Settle();
            yield return Episode("delivery",100,frame=>Signal(ControlState.Rest,0),frame=>frame==38?"17_delivery_drop_into":frame==78?"18_delivery_celebrate":null,true);
            Verify("delivery reaches finish",_sim.Finished,"Finished="+_sim.Finished);
            ResetAt(6,_spec.Route.CenterAt(6));yield return Settle();
            yield return Episode("wall",62,frame=>Signal(ControlState.Rest,0),frame=>frame==23?"19_wall_flinch":null,false,true);
            Verify("wall bump event",_sim.Result.WallBumps>0,"bumps="+_sim.Result.WallBumps);
            yield return Comparisons();
        }
        static ProcessedSignal GripSignal(int f,float force)=>f<15?Signal(ControlState.Rest,0):f<20?Signal(ControlState.Both,.5f):f<25?Signal(ControlState.Rest,0):f<50?Signal(ControlState.Down,force):Signal(ControlState.Rest,0);
        IEnumerator Episode(string name,int frames,Func<int,ProcessedSignal> signal,Func<int,string> key,bool delivery=false,bool wall=false)
        {
            string folder=Path.Combine(_folder,name+"-frames");Directory.CreateDirectory(folder);
            float setupX=_sim.Flight.X,setupY=_sim.Flight.Y;
            for(int frame=0;frame<frames;frame++)
            {
                if(wall&&frame==18)_sim.Flight.Teleport(6,_spec.Route.CenterAt(6)+_spec.Profile.CorridorHalfHeight+1f);
                if(!delivery&&!wall)_sim.Flight.Teleport(setupX,setupY);
                _signal=signal(frame);_sim.Step(_signal,Dt);Pose(Dt);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,"frame-"+frame.ToString("D4")+".png"));
                var keyName=key(frame);
                if(keyName!=null)
                {
                    if(keyName=="02_grip_amber_force")Verify("claw contacts capsule",Vector3.Distance(_world.Robot.GripPoint.position,_world.GripCapsuleTarget(0).position)<.18f,"distance="+Vector3.Distance(_world.Robot.GripPoint.position,_world.GripCapsuleTarget(0).position));
                    if(keyName=="07_gate_docked_pull")Verify("claw contacts gate handle",Vector3.Distance(_world.Robot.GripPoint.position,_world.GateHandleTarget(0).position)<.22f,"distance="+Vector3.Distance(_world.Robot.GripPoint.position,_world.GateHandleTarget(0).position));
                    if(keyName=="10_water_outside_band_no_jet")Verify("off-band water is invisible",!_world.WaterJetActive,"WaterJetActive="+_world.WaterJetActive);
                    if(keyName=="15_finale_celebrate_big")Verify("big celebration follows visible bloom",_world.FinaleVisibleProgress>.98f&&_world.RobotAction==LevelRobotAction.Finale,"bloom="+_world.FinaleVisibleProgress+", action="+_world.RobotAction);
                    if(keyName=="11_water_blue_jet")Verify("valid water has visible fall",_world.WaterJetActive&&Vector3.Distance(_world.WaterJetOrigin,_world.WaterJetTarget)>.3f,"active="+_world.WaterJetActive+", length="+Vector3.Distance(_world.WaterJetOrigin,_world.WaterJetTarget));
                    yield return ShotFile(keyName,name);
                }
            }
        }
        IEnumerator GateTransit()
        {
            var center=_world.GatePassCenter(0);_world.FollowCamera.enabled=false;
            var camera=_world.SceneCamera;
            foreach(int angle in new[]{1,2,3})
                foreach(float offset in new[]{-.65f,0f,.65f})
                {
                    _sim.Flight.Teleport(center.x+offset,center.y);for(int i=0;i<20;i++)Pose(.04f);
                    Vector3 look=center+Vector3.up*.05f;
                    camera.transform.position=look+new Vector3(angle==1?-6.6f:6.6f,angle==3?2.3f:1.25f,-9.5f);
                    camera.transform.LookAt(look);camera.fieldOfView=35;
                    yield return ShotFile("gate_transit_"+angle+"_"+(offset<0?"before":offset>0?"after":"center"),"transit");
                }
            Verify("retracted gate clears robot",_world.GateVisualPassable(0),"fraction="+_world.GateVisualOpenFraction(0));
        }
        IEnumerator Comparisons()
        {
            foreach(string kind in new[]{"capsule","gate","receiver","daisy","shrub","lavender","finale"})
            {
                Build(kind=="capsule"||kind=="receiver"?"seed-hall":kind=="gate"?"water-channels":"greenhouse-heart");
                ResetAt(0,_spec.Route.CenterAt(0));yield return Settle();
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
            _world.SceneCamera.fieldOfView=35;_world.SceneCamera.transform.rotation=Quaternion.identity;_sim=new LevelSimulation(_spec);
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
            _world.Sync(_sim,dt);_world.SyncRobotReactions(_sim,_signal,dt);if(_world.FollowCamera.enabled)_world.FollowCamera.Follow(_world.RobotVisualPoint);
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
            _manifest.shots.Add(new Shot{file=file,room=_spec.Id,kind=kind,time=_sim.Time,x=_sim.Flight.X});Write();yield return null;
        }
        void Verify(string name,bool passed,string detail){_manifest.checks.Add(new Check{name=name,passed=passed,detail=detail});Write();}
        static ProcessedSignal Signal(ControlState state,float value)=>new ProcessedSignal(state==ControlState.Up||state==ControlState.Both?value:0,state==ControlState.Down||state==ControlState.Both?value:0,state==ControlState.Up||state==ControlState.Both,state==ControlState.Down||state==ControlState.Both,state,state==ControlState.Up||state==ControlState.Both?value:0,state==ControlState.Down||state==ControlState.Both?value:0);
        void Write()=>File.WriteAllText(Path.Combine(_folder,"manifest.json"),JsonUtility.ToJson(_manifest,true));
        void Fail(string error){_manifest.status="failed";_manifest.error=error;Write();Debug.LogError(error);Application.Quit(2);}
    }
}
