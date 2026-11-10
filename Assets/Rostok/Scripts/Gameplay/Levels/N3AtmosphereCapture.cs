using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Rostok.Runtime;
using Rostok.Core;
using Rostok.Gameplay;
namespace Rostok.Gameplay.Levels
{
    public sealed partial class N3RobotCapture
    {
        IEnumerator AtmosphereInspection()
        {
            _manifest.method="Independent bounded decorative ParticleSystems. Economy timings at production cap; no Core changes.";
            foreach(var id in new[]{"seed-hall","water-channels","greenhouse-heart","MainMenu","Tutorial"})
            {
                GardenAtmosphere atmosphere;
                if(id=="MainMenu"||id=="Tutorial")
                {
                    SceneManager.LoadScene(id);yield return new WaitForSecondsRealtime(2);atmosphere=FindFirstObjectByType<GardenAtmosphere>();
                }
                else{Build(id);ResetForegroundFlightAt(_spec.Route.Length*.43f);yield return Settle();_world.Foreground.Suppressed=true;atmosphere=_world.Atmosphere;}
                if(!atmosphere)throw new System.InvalidOperationException("Atmosphere missing "+id);
                GardenAtmosphere.EffectsEnabled=true;RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
                yield return new WaitForSecondsRealtime(4);
                Verify(id+" bounded visible particles",atmosphere.VisibleCount>0&&atmosphere.LiveCount<=96,"live="+atmosphere.LiveCount+", visible="+atmosphere.VisibleCount);
                yield return new WaitForEndOfFrame();string file=id+".png";ScreenCapture.CaptureScreenshot(Path.Combine(_folder,file));_manifest.shots.Add(new Shot{file=file,room=id,kind="slow atmospheric particles"});Write();yield return null;
                if(id=="MainMenu"||id=="Tutorial")continue;
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.Economy);
                foreach(bool on in new[]{false,true})
                {
                    atmosphere.Suppressed=!on;yield return new WaitForSecondsRealtime(2);
                    float start=Time.realtimeSinceStartup;int frames=0;while(Time.realtimeSinceStartup-start<6){frames++;yield return null;}
                    float seconds=Time.realtimeSinceStartup-start;float fps=frames/seconds;
                    _manifest.performance.Add(new EconomySample{room=id,stage=on?"particles-on":"particles-off",quality="Economy",device=SystemInfo.graphicsDeviceName,frames=frames,seconds=seconds,averageFps=fps});Verify(id+" Economy approximately 30 FPS / "+on,fps>=29,"fps="+fps);Write();
                }
                atmosphere.Suppressed=true;yield return null;yield return null;Verify(id+" effects off clears particles",atmosphere.LiveCount==0,"live="+atmosphere.LiveCount);atmosphere.Suppressed=false;
            }
        }
    }
}
