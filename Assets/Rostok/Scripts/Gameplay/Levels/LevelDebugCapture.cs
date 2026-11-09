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
using UnityEngine.UIElements;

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
            public int width,height, missingMaterials, missingScripts, renderers, staticRenderers, activeVisualRenderers, visualSourceRenderers, manualCombinedRenderers, seedsCollected, seedsTotal, finalCommandsCompleted, finalCommandsTotal;
            public string staticMethod="Renderer.isPartOfStaticBatch; manualCombinedRenderers counts enabled meshes named Оранжерея: секция; visualSourceRenderers counts disabled source renderers retained after merging";
            public float gripErrorMeters=-1f;
            public Vector3 robotWorldPosition, cameraWorldPosition, robotViewportPosition;
            public bool robotCenterInViewport;
            public bool selectionFitsViewport, captionOverlapsSeedHud;
            public float selectionViewportMaxX;
            public Rect captionTitleBounds, seedHudBounds;
            public float x,y,simulationSeconds,channel1,channel2,robotViewportHeight,forwardFlightSeconds;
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
            public string status="running", error, unityVersion, graphicsDevice, graphicsApi;
            public bool developmentBuild;
            public int requestedWidth,requestedHeight;
            public string staging="All captures are staged visual QA. Flight.Teleport sets camera positions; gate/flower/anchor/final commands use the real simulation. No complete player playthrough is implied.";
            public List<Shot> shots=new List<Shot>();
            public List<Perf> performance=new List<Perf>();
        }
        readonly CaptureSource _source=new CaptureSource();
        readonly Manifest _manifest=new Manifest();
        readonly Dictionary<string,(bool existed,int value)> _progress=new Dictionary<string,(bool,int)>();
        string _folder;
        bool _performanceOnly, _restored;
        int _captureWidth=2400,_captureHeight=1080;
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
            capture._captureWidth=ReadDimension(args,"-screen-width",2400);capture._captureHeight=ReadDimension(args,"-screen-height",1080);
        }
        static int ReadDimension(string[] args,string key,int fallback)
        {
            int index=Array.IndexOf(args,key);
            return index>=0 && index+1<args.Length && int.TryParse(args[index+1],out int result) && result>0 ? result : fallback;
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(_folder);_manifest.unityVersion=Application.unityVersion;
            _manifest.graphicsDevice=SystemInfo.graphicsDeviceName;_manifest.graphicsApi=SystemInfo.graphicsDeviceType.ToString();_manifest.developmentBuild=Debug.isDebugBuild;
            _manifest.requestedWidth=_captureWidth;_manifest.requestedHeight=_captureHeight;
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
            if(Debug.isDebugBuild)throw new Exception("D2 visual and performance QA requires a non-Development player.");
            yield return new WaitForSecondsRealtime(1.6f);
            var app=RostokApp.Instance;app.Settings.Difficulty=DifficultyLevel.Normal;
            if (!FindFirstObjectByType<LevelController>())
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(LevelSession.SceneName);
                yield return null;
                yield return new WaitForSecondsRealtime(.5f);
            }
            Application.targetFrameRate=60;QualitySettings.vSyncCount=0;
            if(!_performanceOnly)
            {
                _savedTutorial=app.Progress.TutorialCompleted;_savedTutorialCaptured=true;app.Progress.TutorialCompleted=true;
                var selection=FindFirstObjectByType<LevelController>();if(!selection)throw new Exception("Selection controller not found");
                var method=typeof(LevelController).GetMethod("ShowSelection",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                if(method==null)throw new Exception("Level selection debug entry not found");method.Invoke(selection,null);
                app.Signals.UseSource(_source);Screen.SetResolution(_captureWidth,_captureHeight,FullScreenMode.Windowed);yield return new WaitForSecondsRealtime(3f);
                yield return Capture(selection,"00_selection");app.Progress.TutorialCompleted=_savedTutorial;
            }
            foreach(var id in LevelCatalog.Ids)
            {
                var controller=FindFirstObjectByType<LevelController>();if(!controller)throw new Exception("LevelController not found. Build capture player with Level as its entry scene.");
                _source.ResetSignals();controller.DebugBeginLevel(id);app.Signals.UseSource(_source);
                if(!_performanceOnly)
                {
                    Screen.SetResolution(_captureWidth,_captureHeight,FullScreenMode.Windowed);yield return SettleCamera(controller,1.2f);
                    yield return Capture(controller,"01_start");
                    yield return StageMechanic(controller);
                    yield return Capture(controller,"02_mechanic");
                    yield return StageMiddle(controller);
                    yield return Capture(controller,"02b_middle");
                    Time.timeScale = 1f;
                    Set(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.2f);
                    var sim=controller.Simulation;var spec=controller.Spec;
                    if(sim.Mode==LevelMode.Watering) yield return EnsureFlightMode(controller);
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
                    if(sim.Mode==LevelMode.Watering) yield return EnsureFlightMode(controller);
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
                    if(spec.FinalCommands.Count>0)
                    {
                        sim.Flight.Teleport(spec.FinishX-1f,spec.FinishY);Set(ControlState.Both,.7f);
                        yield return SettleCamera(controller,.65f);yield return Capture(controller,"05b_bloom");
                    }
                    sim.Flight.Teleport(spec.FinishX,spec.FinishY);Set(ControlState.Rest,0);
                    float deadline=Time.realtimeSinceStartup+6f;while(!sim.Finished && Time.realtimeSinceStartup<deadline)yield return null;
                    if(!sim.Finished)throw new Exception("Finish receiver did not complete.");
                    yield return new WaitForSecondsRealtime(.6f);yield return Capture(controller,"06_result");
                    if (id == "greenhouse-heart")
                    {
                        controller.DebugShowSessionResults();
                        yield return new WaitForSecondsRealtime(.4f);
                        yield return Capture(controller,"07_session_result");
                    }
                }
                if(_performanceOnly)
                {
                    // Separate player runs keep screenshot I/O out of the GPU measurements.
                    _source.ResetSignals();controller.DebugBeginLevel(id);app.Signals.UseSource(_source);
                    yield return Measure(controller);
                    _source.ResetSignals();controller.DebugBeginLevel(id);app.Signals.UseSource(_source);
                    yield return Measure(controller,true);
                }
            }
        }
        IEnumerator EnsureFlightMode(LevelController controller)
        {
            var sim = controller.Simulation;
            if (sim.Mode != LevelMode.Watering) yield break;
            var flower = controller.Spec.Flowers[0];
            sim.Flight.Teleport(flower.X, flower.Y);
            Set(ControlState.Rest, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 3f, "release before watering toggle");
            Set(ControlState.Both, .7f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Both, 3f, "watering toggle activation");
            float began = sim.Time;
            yield return Until(() => sim.Time >= began + .25f, 3f, "watering toggle hold");
            Set(ControlState.Rest, 0f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 3f, "watering toggle release");
            yield return null;
            if (sim.Mode != LevelMode.Flight) throw new Exception("Real watering toggle did not restore flight");
        }

        IEnumerator StageMiddle(LevelController controller)
        {
            var sim = controller.Simulation; var spec = controller.Spec;
            if(sim.Mode==LevelMode.Watering) yield return EnsureFlightMode(controller);
            float x = spec.FinishX * .5f;
            OpenEarlierGates(sim,x);
            sim.Flight.Teleport(x,spec.Route.CenterAt(x));
            controller.DebugRefreshHud();
            Set(ControlState.Rest,0);
            Time.timeScale = 0f;
            yield return SettleCamera(controller,.1f);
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
                var flower=spec.Flowers[0];AdvanceClock(sim,Mathf.Max(sim.Time,flower.OpenFrom+.1f));
                Set(ControlState.Rest,0f);
                yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 5f, "release before staged watering");
                float releasedAt = sim.Time;
                yield return Until(() => sim.Time > releasedAt, 5f, "simulation observes watering release");
                sim.Flight.Teleport(flower.X-.7f,flower.Y);
                Set(ControlState.Both,.7f);
                yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Both, 5f, "staged watering activation");
                float activatedAt = sim.Time;
                yield return Until(() => sim.Time >= activatedAt + .25f, 5f, "staged watering simulation hold");
                Set(ControlState.Rest,0f);
                yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 5f, "staged watering release");
                yield return Until(() => sim.Mode == LevelMode.Watering, 5f, "staged watering mode switched on processed release");
                Debug.Log("[RostokLevelsCapture] Watering pulse processed: activation="+activatedAt+", release="+sim.Time);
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
            OpenEarlierGates(sim,x);
            if(atFinish && spec.FinalCommands.Count>0)CompleteFinalForPerformance(sim);
            sim.Flight.Teleport(x,spec.Route.CenterAt(x));Set(ControlState.Rest,0);
            var follow=controller.World.FollowCamera;var point=controller.World.Point(x,spec.Route.CenterAt(x));
            if(follow) follow.Snap(point);
            controller.World.Robot?.Apply(point, 0f, ControlState.Rest, 0f, 1f);
            float warmupEnd=Time.realtimeSinceStartup+2f;
            while(Time.realtimeSinceStartup<warmupEnd)
            {
                if(atFinish && sim.Flight.X>spec.FinishX-.7f)sim.Flight.Teleport(x,spec.FinishY);
                yield return null;
            }
            if(!controller.IsPlaying || sim.IsPaused || sim.Finished)throw new Exception("Performance warmup must retain a live, unpaused simulation.");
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
            result.passedDrawBudget=result.drawCounterValid && result.frames>0 && result.drawCounterFrames==result.frames && result.maximumDrawCalls<=300;result.passedAverageFps=result.averageFps>=59;
            _manifest.performance.Add(result);WriteManifest();Debug.Log("[RostokLevelsPerf] "+JsonUtility.ToJson(result));Set(ControlState.Rest,0);
            if(!result.passedDrawBudget)throw new Exception("Draw-call QA failed for "+result.level+"/"+result.segment+": max="+result.maximumDrawCalls+", valid frames="+result.drawCounterFrames+"/"+result.frames);
        }
        static void CompleteFinalForPerformance(LevelSimulation sim)
        {
            sim.Flight.Teleport(sim.Spec.FinishX-1.4f,sim.Spec.FinishY);
            int guard=0;
            while(sim.CurrentCommandIndex<sim.Spec.FinalCommands.Count && guard++<32)
            {
                var command=sim.Spec.FinalCommands[sim.CurrentCommandIndex];
                int index=sim.CurrentCommandIndex;
                for(int step=0;step<100 && sim.CurrentCommandIndex==index;step++)sim.Step(Exact(command.Channel,(command.Min+command.Max)*.5f),.02f);
                if(sim.CurrentCommandIndex==index)throw new Exception("Could not stage final plant command "+index);
                sim.Step(Exact(ControlState.Rest,0),.02f);
            }
            if(sim.CurrentCommandIndex!=sim.Spec.FinalCommands.Count)throw new Exception("Final bloom performance staging failed.");
        }
        IEnumerator SettleCamera(LevelController controller,float seconds)
        {
            var follow=controller.World.FollowCamera;var point=controller.World.Point(controller.Simulation.Flight.X,controller.Simulation.Flight.Y);
            // A frozen simulation cannot move a smoothed RobotRig with Time.deltaTime.
            // Snap the visual pose and camera together before any staged screenshot.
            if (controller.World.Robot) controller.World.Robot.Apply(point, 0f, ControlState.Rest, 0f, 1f);
            if(follow) follow.Snap(point);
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
            if(name=="05b_bloom" && (sim.CurrentCommandIndex!=controller.Spec.FinalCommands.Count || controller.PhaseName!="Playing"))throw new Exception("Bloom screenshot requires the completed command sequence before the results overlay.");
            if(name=="06_result" && (!sim.Finished || controller.PhaseName!="Results"))throw new Exception("Result screenshot requires completed simulation and visible results.");
            if(name=="02_mechanic" && controller.Spec.Id=="greenhouse-heart" && sim.Mode!=LevelMode.Watering)throw new Exception("Heart mechanic screenshot requires watering mode.");
        }
        IEnumerator Capture(LevelController controller,string name)
        {
            AssertResolution(_captureWidth,_captureHeight,"capture");AssertShotState(controller,name);
            bool contrast = name=="01_start" || name=="00_selection";
            bool frozen = contrast || name=="02b_middle";
            float previousScale=Time.timeScale;
            if(frozen) Time.timeScale=0f;
            // Let UI Toolkit finish wrapping and commit worldBound after staged HUD updates.
            yield return null;
            yield return new WaitForEndOfFrame();AssertShotState(controller,name);string file=controller.Spec.Id+"_"+name+".png";string path=Path.Combine(_folder,file);if(File.Exists(path))File.Delete(path);ScreenCapture.CaptureScreenshot(path);
            var sim=controller.Simulation;var shot=new Shot{level=controller.Spec.Id,file=file,phase=controller.PhaseName,width=Screen.width,height=Screen.height,x=sim.Flight.X,y=sim.Flight.Y,simulationSeconds=sim.Time,anchored=sim.IsAnchored,watering=sim.Mode==LevelMode.Watering,completed=sim.Finished,channel1=RostokApp.Instance.Signals.Current.Smoothed1,channel2=RostokApp.Instance.Signals.Current.Smoothed2,seedsCollected=sim.Result.SeedsCollected,seedsTotal=controller.Spec.Seeds.Count,finalCommandsCompleted=sim.CurrentCommandIndex,finalCommandsTotal=controller.Spec.FinalCommands.Count};
            MeasureFraming(controller,shot);
            AssertCaptureLayout(controller,shot,name);
            if(name=="02b_middle" && !shot.robotCenterInViewport)
                throw new Exception("Staged middle robot is outside camera: world="+shot.robotWorldPosition+", camera="+shot.cameraWorldPosition+", viewport="+shot.robotViewportPosition);
            if(sim.IsAnchored)
            {
                var target=controller.World.AnchorTarget(sim.ActiveAnchorIndex);var robot=controller.World.Robot;
                if(!target || !robot || !robot.GripPoint)throw new Exception("Anchored screenshot requires a hook target and the robot GripPoint.");
                shot.gripErrorMeters=Vector3.Distance(robot.GripPoint.position,target.position);
                if(shot.gripErrorMeters>.01f)throw new Exception("GripPoint misses the hook by "+shot.gripErrorMeters+"m in "+file);
            }
            foreach(var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)){shot.renderers++;if(r.enabled && r.gameObject.activeInHierarchy)shot.activeVisualRenderers++;else if(!r.enabled)shot.visualSourceRenderers++;if(r.enabled && r.name.StartsWith("Оранжерея: секция "))shot.manualCombinedRenderers++;if(r.isPartOfStaticBatch)shot.staticRenderers++;foreach(var m in r.sharedMaterials)if(!m || !m.shader || m.shader.name=="Hidden/InternalErrorShader")shot.missingMaterials++;}
            foreach(var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())foreach(var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))if(!behaviour)shot.missingScripts++;
            if(shot.missingMaterials>0 || shot.missingScripts>0)throw new Exception("Capture contains missing scripts or materials: "+file);
            _manifest.shots.Add(shot);WriteManifest();float deadline=Time.realtimeSinceStartup+8f;while(!File.Exists(path) && Time.realtimeSinceStartup<deadline)yield return null;if(!File.Exists(path))throw new IOException("Screenshot was not written: "+path);
            bool validPng=false;
            while(!validPng && Time.realtimeSinceStartup<deadline)
            {
                byte[] bytes=File.ReadAllBytes(path);
                if(bytes.Length>=24)
                {
                    int width=(bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19],height=(bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23];
                    if(width!=_captureWidth || height!=_captureHeight)throw new IOException("PNG dimensions do not match the requested output: "+file);
                    validPng=bytes.Length>=12 && bytes[bytes.Length-8]==73 && bytes[bytes.Length-7]==69 && bytes[bytes.Length-6]==78 && bytes[bytes.Length-5]==68;
                }
                if(!validPng)yield return null;
            }
            if(!validPng)throw new IOException("Screenshot was not fully written: "+path);
            if(contrast)yield return CaptureContrast(controller,file,path);
            Time.timeScale=previousScale;
            yield return null;yield return null;
        }
        [Serializable] sealed class ContrastLabel
        {
            public string text, className;
            public float x,y,width,height,opacity;
            public float[] color;
        }
        [Serializable] sealed class ContrastLabels
        {
            public string method="Paired frozen frame, hidden glyph ink with Label backing retained, white glyph mask";
            public int width,height;
            public List<ContrastLabel> labels=new List<ContrastLabel>();
        }
        static void SaveFrame(string path)
        {
            var texture=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path,texture.EncodeToPNG());Destroy(texture);
        }
        IEnumerator CaptureContrast(LevelController controller,string file,string mainPath)
        {
            var ui=controller.GetComponent<UiRoot>();var root=ui.Root;
            var labels=new List<Label>();var record=new ContrastLabels{width=Screen.width,height=Screen.height};
            float sx=Screen.width/root.resolvedStyle.width,sy=Screen.height/root.resolvedStyle.height;
            foreach(var label in root.Query<Label>().ToList())
            {
                var rect=label.worldBound;
                if(label.resolvedStyle.display==DisplayStyle.None || label.resolvedStyle.visibility!=Visibility.Visible || string.IsNullOrEmpty(label.text) || rect.width<=0 || rect.height<=0)continue;
                bool visible=true;float opacity=1;
                for(VisualElement e=label;e!=null;e=e.parent){if(e.resolvedStyle.display==DisplayStyle.None)visible=false;opacity*=e.resolvedStyle.opacity;}
                if(!visible || opacity<.01f)continue;
                var color=label.resolvedStyle.color;
                labels.Add(label);record.labels.Add(new ContrastLabel{text=label.text,className=string.Join(" ",label.GetClasses()),x=rect.x*sx,y=rect.y*sy,width=rect.width*sx,height=rect.height*sy,color=new[]{color.r,color.g,color.b,color.a},opacity=opacity});
            }
            string folder=Path.Combine(_folder,"contrast");Directory.CreateDirectory(folder);
            string stem=Path.Combine(folder,Path.GetFileNameWithoutExtension(file));
            // The normal frame, background and mask share a stopped simulation and camera.
            yield return new WaitForEndOfFrame();SaveFrame(mainPath);
            // Hide only glyph ink, preserving each Label's own backing and border.
            var backgroundColors=new List<StyleColor>();var backgroundShadows=new List<StyleTextShadow>();
            foreach(var label in labels){backgroundColors.Add(label.style.color);backgroundShadows.Add(label.style.textShadow);label.style.color=Color.clear;label.style.textShadow=new TextShadow{color=Color.clear};}
            yield return new WaitForEndOfFrame();SaveFrame(stem+".background.png");
            var whiteScene=new VisualElement{pickingMode=PickingMode.Ignore};
            whiteScene.style.position=Position.Absolute;whiteScene.style.left=0;whiteScene.style.right=0;whiteScene.style.top=0;whiteScene.style.bottom=0;whiteScene.style.backgroundColor=Color.white;root.Insert(0,whiteScene);
            yield return new WaitForEndOfFrame();SaveFrame(stem+".white-background.png");
            whiteScene.RemoveFromHierarchy();
            for(int i=0;i<labels.Count;i++){labels[i].style.color=backgroundColors[i];labels[i].style.textShadow=backgroundShadows[i];}
            var blackout=new VisualElement{pickingMode=PickingMode.Ignore};
            blackout.style.position=Position.Absolute;blackout.style.left=0;blackout.style.right=0;blackout.style.top=0;blackout.style.bottom=0;blackout.style.backgroundColor=Color.black;root.Insert(0,blackout);
            var colors=new List<StyleColor>();var shadows=new List<StyleTextShadow>();var opacities=new List<StyleFloat>();
            foreach(var label in labels)
            {
                colors.Add(label.style.color);shadows.Add(label.style.textShadow);opacities.Add(label.style.opacity);
                label.style.color=Color.white;label.style.opacity=1;label.style.textShadow=new TextShadow{color=Color.clear};
            }
            yield return new WaitForEndOfFrame();SaveFrame(stem+".mask.png");
            for(int i=0;i<labels.Count;i++){labels[i].style.color=colors[i];labels[i].style.textShadow=shadows[i];labels[i].style.opacity=opacities[i];}
            blackout.RemoveFromHierarchy();File.WriteAllText(stem+".json",JsonUtility.ToJson(record,true));
            yield return null;
        }

        static void AssertCaptureLayout(LevelController controller, Shot shot, string name)
        {
            if (name == "00_selection")
            {
                var menu = controller.World.LevelSigns;
                var camera = controller.World.SceneCamera;
                float right = float.NegativeInfinity;
                if (menu && camera)
                    foreach (var sign in menu.GetComponentsInChildren<MenuSign>())
                    {
                        if (menu.IndexOf(sign) < 0) continue;
                        foreach (var renderer in sign.GetComponentsInChildren<Renderer>())
                        {
                            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is ParticleSystemRenderer) continue;
                            var bounds = renderer.bounds;
                            for (int i = 0; i < 8; i++)
                            {
                                var corner = bounds.center + Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                                var viewport = camera.WorldToViewportPoint(corner);
                                if (viewport.z > 0f) right = Mathf.Max(right,viewport.x);
                            }
                        }
                    }
                shot.selectionViewportMaxX = right;
                shot.selectionFitsViewport = !float.IsInfinity(right) && right <= .87f;
                if (!shot.selectionFitsViewport)
                    throw new Exception("Level selection boards exceed viewport right limit .87: " + right);
            }
            if (!controller.IsPlaying) return;
            var ui = controller.GetComponent<UiRoot>();
            var title = ui.Content.Q<Label>(className:"caption__title");
            var hudField = typeof(LevelController).GetField("_seedHud",System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var hud = hudField?.GetValue(controller) as VisualElement;
            if (title == null || hud == null || title.worldBound.width <= 0f || hud.worldBound.width <= 0f)
                throw new Exception("Playing capture requires laid-out caption title and seed HUD");
            shot.captionTitleBounds = title.worldBound; shot.seedHudBounds = hud.worldBound;
            float overlapX = Mathf.Min(shot.captionTitleBounds.xMax,shot.seedHudBounds.xMax) - Mathf.Max(shot.captionTitleBounds.xMin,shot.seedHudBounds.xMin);
            float overlapY = Mathf.Min(shot.captionTitleBounds.yMax,shot.seedHudBounds.yMax) - Mathf.Max(shot.captionTitleBounds.yMin,shot.seedHudBounds.yMin);
            shot.captionOverlapsSeedHud = overlapX > 1f && overlapY > 1f;
            if (shot.captionOverlapsSeedHud)
                throw new Exception("Caption title overlaps seed HUD: title="+shot.captionTitleBounds+", HUD="+shot.seedHudBounds);
        }

        static void MeasureFraming(LevelController controller,Shot shot)
        {
            var world=controller.World;var camera=world.SceneCamera;var robot=world.Robot;
            if(!camera || !robot)return;
            float minY=float.PositiveInfinity,maxY=float.NegativeInfinity;Vector3 center=robot.transform.position;
            shot.robotWorldPosition = center;
            shot.cameraWorldPosition = camera.transform.position;
            shot.robotViewportPosition = camera.WorldToViewportPoint(center);
            var viewportCenter = shot.robotViewportPosition;
            shot.robotCenterInViewport = viewportCenter.z > camera.nearClipPlane && viewportCenter.z < camera.farClipPlane
                && viewportCenter.x >= 0f && viewportCenter.x <= 1f && viewportCenter.y >= 0f && viewportCenter.y <= 1f;
            foreach(var renderer in robot.GetComponentsInChildren<Renderer>())
            {
                if(!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is ParticleSystemRenderer)continue;
                var bounds=renderer.bounds;
                for(int corner=0;corner<8;corner++)
                {
                    var point=bounds.center+Vector3.Scale(bounds.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1));
                    var viewport=camera.WorldToViewportPoint(point);
                    if(viewport.z<=0)continue;
                    minY=Mathf.Min(minY,viewport.y);maxY=Mathf.Max(maxY,viewport.y);
                }
            }
            if(!float.IsInfinity(minY))shot.robotViewportHeight=maxY-minY;
            var ray=camera.ViewportPointToRay(new Vector3(1,camera.WorldToViewportPoint(center).y,0));
            var plane=new Plane(Vector3.forward,world.Point(0,0));
            if(plane.Raycast(ray,out float distance))shot.forwardFlightSeconds=Mathf.Max(0,(ray.GetPoint(distance).x-world.Point(controller.Simulation.Flight.X,0).x)/controller.Spec.Profile.ForwardSpeed);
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
