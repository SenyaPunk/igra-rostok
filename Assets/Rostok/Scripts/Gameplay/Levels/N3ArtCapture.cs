using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Runtime;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Opt-in staged art inspection. No saves or Core state are changed outside this run.</summary>
    public sealed class N3ArtCapture : MonoBehaviour
    {
        [Serializable] sealed class Shot { public string file,room,kind; public float x,time,finale; public int renderers,missingMaterials; }
        [Serializable] sealed class Manifest { public string status="running",error,method="Staged art QA; real simulation signals for gate, hook and finale. HUD hidden to inspect art. Not a player completion test."; public int width,height; public List<Shot> shots=new List<Shot>(); }
        readonly Manifest _manifest=new Manifest();
        string _folder; LevelWorldView _world; LevelSimulation _sim; LevelSpec _spec;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            string[] args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-rostokN3Capture");if(i<0||i+1>=args.Length)return;
            LevelSession.ShowSelection=false;LevelSession.SelectedId="seed-hall";
            var go=new GameObject("N3 art capture");DontDestroyOnLoad(go);go.AddComponent<N3ArtCapture>()._folder=args[i+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(_folder);yield return new WaitForSecondsRealtime(3f);
            var controller=FindFirstObjectByType<LevelController>();if(!controller){Fail("No LevelController");yield break;}
            controller.enabled=false;_world=controller.World;
            foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))doc.rootVisualElement.style.display=DisplayStyle.None;
            RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
            Application.targetFrameRate=60;QualitySettings.vSyncCount=0;
            var args=Environment.GetCommandLineArgs();int wi=Array.IndexOf(args,"-screen-width"),hi=Array.IndexOf(args,"-screen-height");
            int width=wi>=0?int.Parse(args[wi+1]):2400,height=hi>=0?int.Parse(args[hi+1]):1080;
            if(Screen.width!=width||Screen.height!=height){Fail("Wrong capture resolution: "+Screen.width+"x"+Screen.height+" expected "+width+"x"+height);yield break;}
            _manifest.width=Screen.width;_manifest.height=Screen.height;
            var stack=new Stack<IEnumerator>();stack.Push(Run());
            while(stack.Count>0)
            {
                bool moved=false;object next=null;Exception failure=null;
                try{moved=stack.Peek().MoveNext();if(moved)next=stack.Peek().Current;}catch(Exception ex){failure=ex;}
                if(failure!=null){Fail(failure.ToString());yield break;}if(!moved){stack.Pop();continue;}
                if(next is IEnumerator nested)stack.Push(nested);else yield return next;
            }
            _manifest.status="passed";Write();Debug.Log("[N3] PASS "+_manifest.shots.Count+" art shots");Application.Quit(0);
        }
        IEnumerator Run()
        {
            foreach(string id in LevelCatalog.Ids)
            {
                _spec=LevelCatalog.Create(id,DifficultyLevel.Normal,.5f);_world.Build(_spec,_spec.Profile);_world.LevelSigns?.SetVisible(false);
                _world.AuditArtSupports(Path.Combine(_folder,id+"_supports.json"));
                yield return Stage("01_start",0,1);
                yield return Stage("02_middle",_spec.FinishX*.5f,2);
                float mechanic=_spec.Sprinklers.Count>0?_spec.Sprinklers[0].X-1.5f:_spec.Sluices.Count>0?_spec.Sluices[0].X-1.1f:_spec.Flowers[0].X-.65f;
                float t=_spec.Flowers.Count>0?_spec.Flowers[0].OpenFrom+.5f:2;
                yield return Stage("03_mechanic",mechanic,t);
                if(_spec.Sluices.Count>0)
                {
                    var gate=_spec.Sluices[0];for(int i=0;i<35;i++){_sim.Flight.Teleport(gate.X-.55f,_spec.Route.CenterAt(gate.X));_sim.Step(Signal(gate.Channel,(gate.Min+gate.Max)*.5f),gate.HoldSeconds/70f);}
                    yield return Settle();yield return Capture("03b_gate_progress");
                }
                if(_spec.Id!="seed-hall"&&_spec.Anchors.Count>0)
                {
                    var a=_spec.Anchors[0];yield return Stage("04_hook_near",a.X-.4f,2,a.Y-.2f);
                    _sim.Step(Signal(ControlState.Both,.7f),.1f);yield return Settle();yield return Capture("04b_hook_grab");
                }
                if(_spec.Id!="seed-hall"&&_spec.Gusts.Count>0)
                {
                    var g=_spec.Gusts[0];yield return Stage("04c_gust_warning",(g.StartX+g.EndX)*.5f,g.Period-.35f);
                    yield return Stage("04d_gust_active",(g.StartX+g.EndX)*.5f,.8f);
                }
                yield return Stage("05_finish",_spec.FinishX-1.1f,3,_spec.FinishY);
                if(_spec.FinalCommands.Count>0)
                {
                    bool video=Screen.width/(float)Screen.height>2;
                    string frames=Path.Combine(_folder,"finale-frames");if(video)Directory.CreateDirectory(frames);
                    for(int frame=0;frame<240;frame++)
                    {
                        _sim.Flight.Teleport(_spec.FinishX-1.1f,_spec.FinishY);
                        var ch=_sim.CurrentCommandChannel;float strength=.5f;
                        if(_sim.CurrentCommandIndex<_spec.FinalCommands.Count){var c=_spec.FinalCommands[_sim.CurrentCommandIndex];strength=(c.Min+c.Max)*.5f;}
                        _sim.Step(Signal(ch,strength),1f/24f);Pose(1f/24f);
                        yield return new WaitForEndOfFrame();
                        if(video)ScreenCapture.CaptureScreenshot(Path.Combine(frames,"frame-"+frame.ToString("D4")+".png"));
                        if(frame==100)yield return Capture("05b_finale_watering");
                    }
                    for(int i=0;i<40;i++){Pose(.05f);yield return null;}
                    yield return Capture("06_bloom");
                }
            }
        }
        IEnumerator Stage(string kind,float x,float time,float y=float.NaN)
        {
            _sim=new LevelSimulation(_spec);
            for(float t=0;t<time;t+=.05f){_sim.Flight.Teleport(0,_spec.Route.CenterAt(0));_sim.Step(Signal(ControlState.Rest,0),Mathf.Min(.05f,time-t));}
            for(int i=0;i<_sim.SluiceOpen.Length;i++)_sim.SluiceOpen[i]=_spec.Sluices[i].X<x;
            _sim.Flight.Teleport(x,float.IsNaN(y)?_spec.Route.CenterAt(x):y);
            _world.FollowCamera.Snap(_world.Point(_sim.Flight.X,_sim.Flight.Y));
            yield return Settle();yield return Capture(kind);
        }
        IEnumerator Settle(){for(int i=0;i<22;i++){Pose(.04f);yield return null;}}
        void Pose(float dt)
        {
            _world.Sync(_sim,dt);var point=_world.Point(_sim.Flight.X,_sim.Flight.Y);
            _world.SyncRobotReactions(_sim,Signal(ControlState.Rest,0),dt);
            _world.FollowCamera.Follow(point);
        }
        IEnumerator Capture(string kind)
        {
            yield return new WaitForEndOfFrame();string file=_spec.Id+"_"+kind+".png";ScreenCapture.CaptureScreenshot(Path.Combine(_folder,file));
            var shot=new Shot{file=file,room=_spec.Id,kind=kind,x=_sim.Flight.X,time=_sim.Time,finale=N3LevelContract.FinaleProgress(_sim)};
            foreach(var r in _world.GetComponentsInChildren<Renderer>()){if(r.enabled)shot.renderers++;foreach(var m in r.sharedMaterials)if(!m||!m.shader||m.shader.name=="Hidden/InternalErrorShader")shot.missingMaterials++;}
            _manifest.shots.Add(shot);Write();yield return null;
        }
        static ProcessedSignal Signal(ControlState s,float v)=>new ProcessedSignal(s==ControlState.Up||s==ControlState.Both?v:0,s==ControlState.Down||s==ControlState.Both?v:0,s==ControlState.Up||s==ControlState.Both,s==ControlState.Down||s==ControlState.Both,s,s==ControlState.Up||s==ControlState.Both?v:0,s==ControlState.Down||s==ControlState.Both?v:0);
        void Write()=>File.WriteAllText(Path.Combine(_folder,"manifest.json"),JsonUtility.ToJson(_manifest,true));
        void Fail(string error){_manifest.status="failed";_manifest.error=error;Write();Debug.LogError(error);Application.Quit(2);}
    }
}
