using System.Collections;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class N3RobotCapture
    {
        IEnumerator DepthInspection()
        {
            bool uncapped=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-rostokN3DepthUncapped")>=0;
            _manifest.method=uncapped?"High Gaussian DOF on/off, targetFrameRate=-1 and vSync=0; same scene, camera and time. No Core replacement.":"High Gaussian DOF on/off; same current art Core, camera and time. Production 60 FPS cap. No mechanic replacement.";
            foreach(var id in LevelCatalog.Ids)
            {
                Build(id);ResetForegroundFlightAt(_spec.Route.Length*.43f);yield return Settle();
                _world.Foreground.Suppressed=true;
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
                Application.targetFrameRate=uncapped?-1:60;QualitySettings.vSyncCount=0;
                foreach(bool on in new[]{false,true})
                {
                    _world.DepthFocus.Suppressed=!on;_world.DepthFocus.Refresh();
                    yield return Settle();yield return ShotFile(id+(on?"_02_after":"_01_before"),"Gaussian far DOF "+on);
                    yield return DepthSample(id,on);
                }
                var off=_manifest.performance[_manifest.performance.Count-2];var yes=_manifest.performance[_manifest.performance.Count-1];
                Verify(id+" High FPS loss <=10%",yes.averageFps>=off.averageFps*.9f,"off="+off.averageFps+", on="+yes.averageFps);
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.Economy);_world.DepthFocus.Refresh();
                Verify(id+" Economy DOF disabled",!_world.DepthFocus.Active,"active="+_world.DepthFocus.Active);
                yield return ShotFile(id+"_03_economy","Economy / no DOF");
            }
        }
        IEnumerator DepthSample(string id,bool on)
        {
            float warm=Time.realtimeSinceStartup+2;while(Time.realtimeSinceStartup<warm){Pose(Time.unscaledDeltaTime);yield return null;}
            float start=Time.realtimeSinceStartup,last=start;var times=new List<float>();
            while(Time.realtimeSinceStartup-start<6){Pose(Time.unscaledDeltaTime);yield return null;float now=Time.realtimeSinceStartup;times.Add((now-last)*1000);last=now;}
            times.Sort();var s=new EconomySample{room=id,stage=on?"dof-on":"dof-off",quality="High",device=SystemInfo.graphicsDeviceName,frames=times.Count,seconds=last-start,averageFps=times.Count/(last-start),p95FrameMs=times[Mathf.Min(times.Count-1,(int)(times.Count*.95f))]};
            _manifest.performance.Add(s);Write();
        }
    }
}
