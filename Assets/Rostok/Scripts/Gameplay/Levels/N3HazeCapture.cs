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

namespace Rostok.Gameplay.Levels
{
    /// <summary>Replays recorded M4 camera/actor positions for colour regression review, without replacing Core.</summary>
    public sealed class N3HazeCapture : MonoBehaviour
    {
        [Serializable] public sealed class View { public string file,level; public float x,y; public Vector3 cameraPosition,robotPosition; }
        [Serializable] public sealed class RouteData { public string level; public Vector2[] points; }
        [Serializable] public sealed class Views { public View[] views; public RouteData[] routes; }
        [Serializable] public sealed class Result { public string status="running",error,method="M4 recorded route, camera and robot positions; current Core assembly unchanged; obsolete art-branch caption hidden, split gauges for comparison; framing disabled. Visual comparison, not gameplay replay."; public List<View> shots=new List<View>(); }
        string folder; readonly Result result=new Result();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-rostokN3HazeCapture");if(i<0||i+1>=args.Length)return;
            UiRoot.ForceTouch=true;LevelSession.ShowSelection=false;LevelSession.SelectedId="seed-hall";
            var go=new GameObject("N3 haze regression inspection");DontDestroyOnLoad(go);go.AddComponent<N3HazeCapture>().folder=args[i+1];
        }
        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(3);
            var controller=FindFirstObjectByType<LevelController>();controller.enabled=false;
            var world=controller.World;world.FollowCamera.ManualUpdate=true;
            RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
            var views=JsonUtility.FromJson<Views>(File.ReadAllText(Path.Combine(folder,"reference-views.json")));
            var list=new List<View>(views.views);
            foreach(var id in LevelCatalog.Ids)if(list.Exists(view=>view.level==id))list.Add(new View{file=id+"_live_capsule_approach.png",level=id});
            foreach(var view in list)
            {
                var spec=LevelCatalog.Create(view.level,DifficultyLevel.Normal,.5f);
                if(!view.file.Contains("_live_capsule_")&&views.routes!=null)
                    foreach(var route in views.routes)if(route.level==view.level)
                    {
                        var points=new List<(float x,float y)>();foreach(var point in route.points)points.Add((point.x,point.y));
                        spec.Route=new FlightRoute(points);
                    }
                world.Build(spec,spec.Profile);world.LevelSigns?.SetVisible(false);
                if(view.file.Contains("_live_capsule_"))
                {
                    var target=world.GripCapsuleTarget(0).position;
                    view.x=target.x-1.3f;view.y=target.y+1.05f;
                    world.FollowCamera.Snap(world.Point(view.x,view.y));
                    view.cameraPosition=world.SceneCamera.transform.position;view.robotPosition=world.Point(view.x,view.y);
                }
                var sim=new LevelSimulation(spec);sim.Flight.Teleport(view.x,view.y);
                for(int i=0;i<sim.SluiceOpen.Length;i++)sim.SluiceOpen[i]=spec.Sluices[i].X<view.x;
                var signal=new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0);
                typeof(LevelController).GetField("_simulation",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(controller,sim);
                typeof(LevelController).GetField("_spec",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(controller,spec);
                world.FollowCamera.enabled=false;world.SceneCamera.fieldOfView=35;world.SceneCamera.transform.rotation=Quaternion.identity;
                for(int n=0;n<24;n++)
                {
                    world.Sync(sim,.04f);world.SyncRobotReactions(sim,signal,.04f);
                    world.SceneCamera.transform.position=view.cameraPosition;world.Robot.transform.position=view.robotPosition;
                    world.SetRouteVisible(false);controller.DebugRefreshHud();ComparisonHud(controller);
                    // Keep the painted backdrop's follow position in sync with the recorded camera.
                    world.Sync(sim,0);world.Robot.transform.position=view.robotPosition;
                    foreach(var r in world.GetComponentsInChildren<MonoBehaviour>())
                        if(r.GetType().Name=="ForegroundFraming")r.GetType().GetProperty("Suppressed")?.SetValue(r,true);
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,view.file));result.shots.Add(view);Write();yield return null;
            }
            result.status="passed";Write();yield return new WaitForSecondsRealtime(2);Application.Quit(0);
        }
        static void ComparisonHud(LevelController controller)
        {
            // This art branch predates the compact M4 HUD. Hide its obsolete room
            // caption and use the recorded split-gauge geometry only in this opt-in inspection.
            foreach(var field in new[]{"_caption","_pauseHint","_status","_legend"})
                if(typeof(LevelController).GetField(field,BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(controller) is VisualElement e)e.style.display=DisplayStyle.None;
            var ui=controller.GetComponent<UiRoot>();
            var up=ui.Gauges.Q<VisualElement>(className:"gauge--up");var down=ui.Gauges.Q<VisualElement>(className:"gauge--down");
            up.style.left=20;up.style.right=StyleKeyword.Auto;down.style.right=20;down.style.left=StyleKeyword.Auto;
            foreach(var value in ui.Gauges.Query<VisualElement>(className:"gauge__value").ToList())value.style.display=DisplayStyle.None;
        }
        void Write()=>File.WriteAllText(Path.Combine(folder,"manifest.json"),JsonUtility.ToJson(result,true));
    }
}
