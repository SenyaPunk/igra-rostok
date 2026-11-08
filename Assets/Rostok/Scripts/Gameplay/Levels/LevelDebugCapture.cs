using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Runtime;
using Rostok.UI;
using Unity.Profiling;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    /// <summary>
    /// Opt-in visual QA, with explicit staging. Teleports prepare a scene; mechanics are evaluated
    /// by the real simulation. This is not a claim of a complete signal-only acceptance playthrough.
    /// </summary>
    [DefaultExecutionOrder(-950)]
    public sealed class LevelDebugCapture : MonoBehaviour
    {
        sealed class CaptureSource : ISignalSource
        {
            public SignalFrame Value;
            public string DisplayName => "Level visual QA: staged positions, real signals";
            public SignalFrame Read(float dt) => Value;
            public void ResetSignals() => Value=SignalFrame.Rest;
        }
        [Serializable] sealed class Shot
        {
            public string level, file, phase, method="staged position, real LevelSimulation state";
            public int width,height, missingMaterials, missingScripts, renderers, staticRenderers;
            public string staticMethod="Renderer.isPartOfStaticBatch (GameObject.isStatic is an editor flag)";
            public float x,y,simulationSeconds,channel1,channel2;
            public bool anchored,watering,completed;
        }
        [Serializable] sealed class Perf
        {
            public string level,segment,method="1920x1080, 2s warmup, 6s real frame sampling without screenshots; route section is staged, actual rendering and game update";
            public int width,height,frames,drawCounterFrames,batchCounterFrames,cpuTimingFrames;
            public bool drawCounterValid,batchCounterValid,passedDrawBudget,passedAverageFps;
            public double seconds,averageFps,minimumFps,maximumFps,averageDrawCalls,minimumDrawCalls,maximumDrawCalls,averageBatches,maximumBatches,averageCpuFrameMs,maximumCpuFrameMs;
        }
        [Serializable] sealed class Manifest
        {
            public string status="running", error, unityVersion;
            public string staging="All captures are staged visual QA. Flight.Teleport sets camera positions; gate/flower/anchor/final commands use the real simulation. No complete player playthrough is implied.";
            public List<Shot> shots=new List<Shot>();
            public List<Perf> performance=new List<Perf>();
        }
        readonly CaptureSource _source=new CaptureSource();
        readonly Manifest _manifest=new Manifest();
        readonly Dictionary<string,(bool existed,int value)> _progress=new Dictionary<string,(bool,int)>();
        string _folder;
        bool _performanceOnly, _restored;
        bool _savedTutorial,_savedTutorialCaptured;
        ProfilerRecorder _drawCalls,_batches;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-rostokLevelsCapture");bool perf=false;
            if(index<0){index=Array.IndexOf(args,"-rostokLevelsPerf");perf=index>=0;}
            if(index<0)return;
            if(index+1>=args.Length){Debug.LogError("[RostokLevelsCapture] Missing output folder");Application.Quit(2);return;}
            LevelSession.ShowSelection=false;LevelSession.SelectedId="seed-hall";
            UiRoot.ForceTouch=true;
            var go=new GameObject("[LevelDebugCapture]");DontDestroyOnLoad(go);var capture=go.AddComponent<LevelDebugCapture>();capture._folder=args[index+1];capture._performanceOnly=perf;
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(_folder);_manifest.unityVersion=Application.unityVersion;
            foreach(var id in LevelCatalog.Ids)foreach(var suffix in new[]{"stars","complete"})
            {string key="rostok.levels.v1."+id+"."+suffix;_progress[key]=(PlayerPrefs.HasKey(key),PlayerPrefs.GetInt(key));}
            try { _drawCalls=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);_batches=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Batches Count",1); }
            catch(Exception e){Debug.LogWarning("[RostokLevelsCapture] Render counters: "+e.Message);}
            var stack=new Stack<IEnumerator>();stack.Push(Run());
            while(stack.Count>0)
            {
                object value=null;bool moved=false;Exception failure=null;
                try {moved=stack.Peek().MoveNext();if(moved)value=stack.Peek().Current;}catch(Exception e){failure=e;}
                if(failure!=null){_manifest.status="failed";_manifest.error=failure.ToString();WriteManifest();Debug.LogError(failure);Restore();Application.Quit(2);yield break;}
                if(!moved){stack.Pop();continue;}if(value is IEnumerator nested)stack.Push(nested);else yield return value;
            }
            _manifest.status="passed";WriteManifest();Restore();Debug.Log("[RostokLevelsCapture] PASS: "+_manifest.shots.Count+" shots, "+_manifest.performance.Count+" performance windows");Application.Quit(0);
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(1.6f);
            var app=RostokApp.Instance;app.Settings.Difficulty=DifficultyLevel.Normal;
            Application.targetFrameRate=60;QualitySettings.vSyncCount=0;
            if(!_performanceOnly)
            {
                _savedTutorial=app.Progress.TutorialCompleted;_savedTutorialCaptured=true;app.Progress.TutorialCompleted=true;
                var selection=FindFirstObjectByType<LevelController>();if(!selection)throw new Exception("Selection controller not found");
                var method=typeof(LevelController).GetMethod("ShowSelection",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                if(method==null)throw new Exception("Level selection debug entry not found");method.Invoke(selection,null);
                app.Signals.UseSource(_source);Screen.SetResolution(2400,1080,FullScreenMode.Windowed);yield return new WaitForSecondsRealtime(1.2f);
                yield return Capture(selection,"00_selection");app.Progress.TutorialCompleted=_savedTutorial;
            }
            foreach(var id in LevelCatalog.Ids)
            {
                var controller=FindFirstObjectByType<LevelController>();if(!controller)throw new Exception("LevelController not found. Build capture player with Level as its entry scene.");
                _source.ResetSignals();controller.DebugBeginLevel(id);app.Signals.UseSource(_source);
                if(!_performanceOnly)
                {
                    Screen.SetResolution(2400,1080,FullScreenMode.Windowed);yield return SettleCamera(controller,1.2f);
                    yield return Capture(controller,"01_start");
                    yield return StageMechanic(controller);
                    yield return Capture(controller,"02_mechanic");
                    Set(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.2f);
                    var sim=controller.Simulation;var spec=controller.Spec;
                    if(sim.Mode==LevelMode.Watering){yield return Signal(ControlState.Both,.7f,.25f);yield return Signal(ControlState.Rest,0,.2f);}
                    if(spec.Anchors.Count>0)
                    {
                        var anchor=spec.Anchors[0];OpenEarlierGates(sim,anchor.X);sim.Flight.Teleport(anchor.X-.55f,anchor.Y-.3f);
                        Set(ControlState.Both,.7f);yield return SettleCamera(controller,.8f);yield return Capture(controller,"03_anchor");Set(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.25f);
                    }
                    // Long Both away from a hook opens the actual pause notebook.
                    sim.Flight.Teleport(3f,spec.Route.CenterAt(3f));Set(ControlState.Both,.7f);yield return Until(()=>sim.IsPaused && controller.PhaseName=="Paused",10f,"signal pause: simulation paused and notebook visible");yield return Capture(controller,"04_pause");
                    Set(ControlState.Rest,0);sim.Resume();
                    // Signal confirmation chooses "Продолжить" on the pause page.
                    yield return new WaitForSecondsRealtime(.25f);yield return Signal(ControlState.Up,.7f,1.05f);yield return Signal(ControlState.Rest,0,.3f);
                    if(!controller.IsPlaying)throw new Exception("Pause did not resume through signal confirmation.");
                    OpenEarlierGates(sim,spec.FinishX+1);sim.Flight.Teleport(spec.FinishX-1.4f,spec.FinishY);
                    if(sim.Mode==LevelMode.Watering)throw new Exception("Staged finish remained in watering mode.");
                    Set(ControlState.Both,.7f);yield return SettleCamera(controller,.85f);yield return Capture(controller,"05_finish");Set(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.15f);
                    // The final plant evaluates the same 6–8 commands and timing bands as normal play.
                    int guard=0;
                    while(sim.CurrentCommandIndex<spec.FinalCommands.Count && guard++<32)
                    {
                        var command=spec.FinalCommands[sim.CurrentCommandIndex];
                        yield return Signal(command.Channel,(command.Min+command.Max)*.5f,command.HoldSeconds+.18f);
                        if(command.Channel==ControlState.Both)yield return Signal(ControlState.Rest,0,.15f);
                    }
                    if(guard>=32)throw new Exception("Final command sequence did not complete.");
                    sim.Flight.Teleport(spec.FinishX,spec.FinishY);Set(ControlState.Rest,0);
                    float deadline=Time.realtimeSinceStartup+6f;while(!sim.Finished && Time.realtimeSinceStartup<deadline)yield return null;
                    if(!sim.Finished)throw new Exception("Finish receiver did not complete.");
                    yield return new WaitForSecondsRealtime(.6f);yield return Capture(controller,"06_result");
                }
                // A fresh real simulation is used for the independent perf window.
                _source.ResetSignals();controller.DebugBeginLevel(id);app.Signals.UseSource(_source);
                yield return Measure(controller);
                _source.ResetSignals();controller.DebugBeginLevel(id);app.Signals.UseSource(_source);
                yield return Measure(controller,true);
            }
        }
        IEnumerator StageMechanic(LevelController controller)
        {
            var sim=controller.Simulation;var spec=controller.Spec;
            if(spec.Sluices.Count>0)
            {
                var gate=spec.Sluices[0];sim.Flight.Teleport(gate.X-.6f,spec.Route.CenterAt(gate.X));
                Set(gate.Channel,(gate.Min+gate.Max)*.5f);yield return SettleCamera(controller,Mathf.Max(.7f,gate.HoldSeconds*.45f));
            }
            else if(spec.Flowers.Count>0)
            {
                var flower=spec.Flowers[0];AdvanceClock(sim,Mathf.Max(sim.Time,flower.OpenFrom+.1f));sim.Flight.Teleport(flower.X-.7f,flower.Y);
                yield return Signal(ControlState.Both,.7f,.25f);yield return Signal(ControlState.Rest,0,.2f);
                if(sim.Mode!=LevelMode.Watering)throw new Exception("Short Both did not switch to watering.");
                Set(ControlState.Up,(flower.Min+flower.Max)*.5f);yield return SettleCamera(controller,.6f);
            }
            else if(spec.Sprinklers.Count>0)
            {
                var sprinkler=spec.Sprinklers[0];float x=sprinkler.X-1.1f;sim.Flight.Teleport(x,spec.Route.CenterAt(x));
                // Keep a stable setup until an active jet is visible.
                float deadline=Time.realtimeSinceStartup+sprinkler.Period+1;
                while(!sprinkler.IsOn(sim.Time) && Time.realtimeSinceStartup<deadline){sim.Flight.Teleport(x,spec.Route.CenterAt(x));yield return null;}
                Set(ControlState.Both,.7f);yield return SettleCamera(controller,.7f);
            }
        }
        IEnumerator Measure(LevelController controller,bool atFinish=false)
        {
            Screen.SetResolution(1920,1080,FullScreenMode.Windowed);var sim=controller.Simulation;var spec=controller.Spec;
            float x=atFinish?spec.FinishX-2f:spec.Flowers.Count>0?spec.Flowers[0].X:spec.Sluices.Count>0?spec.Sluices[0].X-4f:spec.Sprinklers.Count>0?spec.Sprinklers[0].X-3f:10f;
            OpenEarlierGates(sim,x);sim.Flight.Teleport(x,spec.Route.CenterAt(x));Set(ControlState.Rest,0);yield return SettleCamera(controller,2f);
            AssertResolution(1920,1080,"performance");
            var result=new Perf{level=spec.Id,segment=atFinish?"finish":"mechanic",width=Screen.width,height=Screen.height,drawCounterValid=_drawCalls.Valid,batchCounterValid=_batches.Valid,minimumDrawCalls=double.PositiveInfinity,minimumFps=double.PositiveInfinity};
            var timings=new FrameTiming[1];double drawSum=0,batchSum=0,cpuSum=0;float started=Time.realtimeSinceStartup;
            while(Time.realtimeSinceStartup-started<6f)
            {
                // Match the route center with normal channel input; this also exercises the HUD.
                float error=spec.Route.CenterAt(sim.Flight.X+.8f)-sim.Flight.Y;Set(Mathf.Abs(error)<.12f?ControlState.Rest:error>0?ControlState.Up:ControlState.Down,.62f);
                // Keep finish in frame for the complete window, including when a receiver would finish.
                if(atFinish && sim.Flight.X>spec.FinishX-.7f)sim.Flight.Teleport(spec.FinishX-2f,spec.FinishY);
                FrameTimingManager.CaptureFrameTimings();yield return null;
                double dt=Time.unscaledDeltaTime;if(dt<=0)continue;result.frames++;result.seconds+=dt;double fps=1/dt;result.minimumFps=Math.Min(result.minimumFps,fps);result.maximumFps=Math.Max(result.maximumFps,fps);
                if(_drawCalls.Valid && _drawCalls.Count>0){long d=_drawCalls.LastValue;if(d>0){drawSum+=d;result.drawCounterFrames++;result.minimumDrawCalls=Math.Min(result.minimumDrawCalls,d);result.maximumDrawCalls=Math.Max(result.maximumDrawCalls,d);}}
                if(_batches.Valid && _batches.Count>0){long b=_batches.LastValue;if(b>0){batchSum+=b;result.batchCounterFrames++;result.maximumBatches=Math.Max(result.maximumBatches,b);}}
                if(FrameTimingManager.GetLatestTimings(1,timings)>0 && timings[0].cpuFrameTime>0){cpuSum+=timings[0].cpuFrameTime;result.cpuTimingFrames++;result.maximumCpuFrameMs=Math.Max(result.maximumCpuFrameMs,timings[0].cpuFrameTime);}
            }
            result.averageFps=result.frames/Math.Max(.001,result.seconds);result.averageDrawCalls=result.drawCounterFrames>0?drawSum/result.drawCounterFrames:0;result.averageBatches=result.batchCounterFrames>0?batchSum/result.batchCounterFrames:0;result.averageCpuFrameMs=result.cpuTimingFrames>0?cpuSum/result.cpuTimingFrames:0;
            if(double.IsInfinity(result.minimumDrawCalls))result.minimumDrawCalls=0;if(double.IsInfinity(result.minimumFps))result.minimumFps=0;
            result.passedDrawBudget=result.drawCounterFrames>0 && result.maximumDrawCalls<=300;result.passedAverageFps=result.averageFps>=59;
            _manifest.performance.Add(result);WriteManifest();Debug.Log("[RostokLevelsPerf] "+JsonUtility.ToJson(result));Set(ControlState.Rest,0);
        }
        IEnumerator SettleCamera(LevelController controller,float seconds)
        {
            var follow=controller.World.FollowCamera;var point=controller.World.Point(controller.Simulation.Flight.X,controller.Simulation.Flight.Y);
            if(follow){follow.Follow(point);follow.transform.position=new Vector3(point.x+follow.Offset.x,follow.BaseY+(point.y-follow.BaseY)*follow.VerticalFollow+follow.Offset.y,point.z+follow.Offset.z);}
            float end=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<end){controller.World.FollowCamera.Follow(controller.World.Point(controller.Simulation.Flight.X,controller.Simulation.Flight.Y));yield return null;}
        }
        IEnumerator Signal(ControlState state,float intensity,float seconds){Set(state,intensity);yield return new WaitForSecondsRealtime(seconds);}
        void Set(ControlState state,float intensity)
        {
            var c=RostokApp.Instance.Settings.Channels;float off1=Mathf.Max(0,c.Threshold1-c.Hysteresis),off2=Mathf.Max(0,c.Threshold2-c.Hysteresis);float up=Mathf.Max(c.Threshold1+.01f,off1+Mathf.Clamp01(intensity)*(1-off1)),down=Mathf.Max(c.Threshold2+.01f,off2+Mathf.Clamp01(intensity)*(1-off2));
            _source.Value=new SignalFrame(state==ControlState.Up || state==ControlState.Both?up:0,state==ControlState.Down || state==ControlState.Both?down:0);
        }
        static ProcessedSignal Exact(ControlState state,float intensity) => new ProcessedSignal(state==ControlState.Up || state==ControlState.Both?intensity:0,state==ControlState.Down || state==ControlState.Both?intensity:0,state==ControlState.Up || state==ControlState.Both,state==ControlState.Down || state==ControlState.Both,state,state==ControlState.Up || state==ControlState.Both?intensity:0,state==ControlState.Down || state==ControlState.Both?intensity:0);
        static void OpenEarlierGates(LevelSimulation sim,float x)
        {
            for(int i=0;i<sim.Spec.Sluices.Count;i++)
            {
                var gate=sim.Spec.Sluices[i];if(gate.X>x || sim.SluiceOpen[i])continue;
                sim.Flight.Teleport(gate.X-.6f,sim.Spec.Route.CenterAt(gate.X));
                int steps=Mathf.CeilToInt((gate.HoldSeconds+.05f)/.02f);var signal=Exact(gate.Channel,(gate.Min+gate.Max)*.5f);for(int j=0;j<steps;j++)sim.Step(signal,.02f);
                if(!sim.SluiceOpen[i])throw new Exception("Could not stage gate "+i);
            }
        }
        static void AdvanceClock(LevelSimulation sim,float target)
        {
            float x=sim.Flight.X,y=sim.Flight.Y;while(sim.Time<target && !sim.Finished){sim.Step(Exact(ControlState.Rest,0),Mathf.Min(.05f,target-sim.Time));sim.Flight.Teleport(x,y);}
        }
        static IEnumerator Until(Func<bool> condition,float timeout,string description)
        {
            float deadline=Time.realtimeSinceStartup+timeout;
            while(!condition())
            {
                if(Time.realtimeSinceStartup>=deadline)throw new TimeoutException("Capture timed out: "+description);
                yield return null;
            }
        }
        static void AssertShotState(LevelController controller,string name)
        {
            var sim=controller.Simulation;
            if(name=="03_anchor" && !sim.IsAnchored)throw new Exception("Anchor screenshot requires a captured hook.");
            if(name=="04_pause" && (!sim.IsPaused || controller.PhaseName!="Paused"))throw new Exception("Pause screenshot requires the visible pause notebook and paused simulation.");
            if(name=="06_result" && (!sim.Finished || controller.PhaseName!="Results"))throw new Exception("Result screenshot requires completed simulation and visible results.");
            if(name=="02_mechanic" && controller.Spec.Id=="greenhouse-heart" && sim.Mode!=LevelMode.Watering)throw new Exception("Heart mechanic screenshot requires watering mode.");
        }
        IEnumerator Capture(LevelController controller,string name)
        {
            AssertResolution(2400,1080,"capture");AssertShotState(controller,name);
            yield return new WaitForEndOfFrame();AssertShotState(controller,name);string file=controller.Spec.Id+"_"+name+".png";string path=Path.Combine(_folder,file);if(File.Exists(path))File.Delete(path);ScreenCapture.CaptureScreenshot(path);
            var sim=controller.Simulation;var shot=new Shot{level=controller.Spec.Id,file=file,phase=controller.PhaseName,width=Screen.width,height=Screen.height,x=sim.Flight.X,y=sim.Flight.Y,simulationSeconds=sim.Time,anchored=sim.IsAnchored,watering=sim.Mode==LevelMode.Watering,completed=sim.Finished,channel1=RostokApp.Instance.Signals.Current.Smoothed1,channel2=RostokApp.Instance.Signals.Current.Smoothed2};
            foreach(var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)){shot.renderers++;if(r.isPartOfStaticBatch)shot.staticRenderers++;foreach(var m in r.sharedMaterials)if(!m || !m.shader || m.shader.name=="Hidden/InternalErrorShader")shot.missingMaterials++;}
            _manifest.shots.Add(shot);WriteManifest();float deadline=Time.realtimeSinceStartup+8f;while(!File.Exists(path) && Time.realtimeSinceStartup<deadline)yield return null;if(!File.Exists(path))throw new IOException("Screenshot was not written: "+path);yield return null;yield return null;
        }
        static void AssertResolution(int width,int height,string context)
        {
            if(Screen.width!=width || Screen.height!=height)throw new Exception(context+" requires "+width+"x"+height+", actual "+Screen.width+"x"+Screen.height);
        }
        void WriteManifest()=>File.WriteAllText(Path.Combine(_folder,_performanceOnly?"performance-manifest.json":"capture-manifest.json"),JsonUtility.ToJson(_manifest,true));
        void Restore(){if(_restored)return;_restored=true;if(_savedTutorialCaptured)RostokApp.Instance.Progress.TutorialCompleted=_savedTutorial;foreach(var item in _progress){if(item.Value.existed)PlayerPrefs.SetInt(item.Key,item.Value.value);else PlayerPrefs.DeleteKey(item.Key);}PlayerPrefs.Save();_drawCalls.Dispose();_batches.Dispose();}
        void OnApplicationQuit()=>Restore();
    }
}
