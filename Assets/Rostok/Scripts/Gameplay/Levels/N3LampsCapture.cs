using System.Collections;
using System.IO;
using Rostok.Core.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace Rostok.Gameplay.Levels
{
    public sealed partial class N3RobotCapture
    {
        IEnumerator LampInspection()
        {
            _manifest.method="Lighting decor only; original art Core unchanged. One matching mid-route frame per room plus Tutorial and MainMenu.";
            bool fallback=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-rostokN3LampsFallback")>=0;
            foreach(var id in fallback?new string[0]:LevelCatalog.Ids)
            {Build(id);ResetForegroundFlightAt(_spec.Route.Length*.43f);yield return Settle();_world.Foreground.Suppressed=true;yield return ShotFile(id+"_after","Sparse wall lamps / short high pendants");}
            foreach(var scene in new[]{"Tutorial","MainMenu"})
            {
                SceneManager.LoadScene(scene);yield return null;
                if(fallback)
                {
                    var set=GameObject.Find("Conservatory corridor")??GameObject.Find("Conservatory corner");
                    foreach(var t in set.GetComponentsInChildren<Transform>())if(t.name.StartsWith("12-column-tall"))t.name="Неподходящая для крепления колонна";
                }
                yield return new WaitForSecondsRealtime(2);
                var tutorial=FindFirstObjectByType<TutorialController>();if(tutorial)tutorial.enabled=false;
                var camera=Camera.main;var follow=camera.GetComponent<FollowCamera>();if(follow)follow.enabled=false;
                camera.transform.position=scene=="Tutorial"?new Vector3(2.8f,2.7f,-9f):new Vector3(.4f,2.55f,-9f);
                yield return new WaitForEndOfFrame();string file=scene.ToLower()+"_after.png";ScreenCapture.CaptureScreenshot(Path.Combine(_folder,file));_manifest.shots.Add(new Shot{file=file,room=scene,kind="Lighting only / UI unchanged"});Write();yield return null;
            }
        }
    }
}
