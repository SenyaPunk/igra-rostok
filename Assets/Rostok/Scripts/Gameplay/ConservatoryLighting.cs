using System.Collections;
using System.Collections.Generic;
using Rostok.Gameplay.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace Rostok.Gameplay
{
    /// <summary>Replaces only conservatory decor, never sign-menu suspension or gameplay objects.</summary>
    public sealed class ConservatoryLighting : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot(){SceneManager.sceneLoaded+=Scene;Scene(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
        static void Scene(UnityEngine.SceneManagement.Scene scene,LoadSceneMode mode)
        {
            if(scene.name!="Tutorial"&&scene.name!="MainMenu")return;
            var go=new GameObject("Бра на колоннах вместо рядов подвесов");go.AddComponent<ConservatoryLighting>().StartCoroutine(Apply());
        }
        static IEnumerator Apply()
        {
            yield return null;yield return null;
            if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-rostokN3LampsBefore")>=0)yield break;
            var set=GameObject.Find("Conservatory corridor")??GameObject.Find("Conservatory corner");if(!set)yield break;
            var columns=new List<Transform>();var beams=new List<Transform>();var hanging=new List<Transform>();var remove=new HashSet<GameObject>();
            foreach(var t in set.GetComponentsInChildren<Transform>())
            {
                if(t.name.StartsWith("12-column-tall"))columns.Add(t);
                if(t.name.StartsWith("13-beam-horizontal"))beams.Add(t);
                if(t.name=="29-lamp-hanging")hanging.Add(t);
                if(t.name=="29-lamp-hanging"||t.name.Contains("hanging-pot"))
                {var root=t.parent&&t.parent.name.StartsWith("Подвес:")?t.parent:t;remove.Add(root.gameObject);}
                if(t.name=="42-vine-garland")
                {
                    var b=ArtFixtureGeometry.Bounds(t);var scale=t.localScale;scale.y*=.25f/Mathf.Max(.01f,b.size.y);t.localScale=scale;b=ArtFixtureGeometry.Bounds(t);t.position+=Vector3.up*(5.25f-b.max.y);
                }
            }
            foreach(var go in remove)go.SetActive(false);
            columns.Sort((a,b)=>a.position.x.CompareTo(b.position.x));
            var prefab=Resources.Load<GameObject>("ConservatoryWallLamp");var sourceColumn=Resources.Load<GameObject>("ConservatoryMountColumn");if(!prefab||!sourceColumn)yield break;
            int mounted=0,pendants=0;
            for(int i=0;i<columns.Count;i+=3)
            {
                var column=columns[i];var columnBounds=ArtFixtureGeometry.Bounds(column);
                // Scene static batching can discard readable CPU vertices. Use the same
                // authored mesh, at exactly the scene instance transform, for mounting.
                var mount=Instantiate(sourceColumn);mount.transform.SetPositionAndRotation(column.position,column.rotation);mount.transform.localScale=column.lossyScale;
                foreach(var renderer in mount.GetComponentsInChildren<Renderer>())renderer.enabled=false;
                var lamp=Instantiate(prefab,set.transform);lamp.name="30-lamp-wall: закреплён на колонне";
                var b=ArtFixtureGeometry.Bounds(lamp.transform);lamp.transform.localScale*=.75f/Mathf.Max(.01f,b.size.y);b=ArtFixtureGeometry.Bounds(lamp.transform);
                lamp.transform.position+=new Vector3(columnBounds.center.x-b.center.x,columnBounds.min.y+.65f-b.min.y,columnBounds.min.z-b.center.z);
                Transform saddle=null;
                foreach(float height in new[]{.65f,1.05f,.35f})
                {
                    b=ArtFixtureGeometry.Bounds(lamp.transform);
                    lamp.transform.position+=Vector3.up*(columnBounds.min.y+height-b.min.y);
                    if(ArtFixtureGeometry.TryMountLamp(lamp.transform,mount.transform,Vector3.back,out saddle))break;
                }
                if(!saddle){Destroy(lamp);Destroy(mount);continue;}
                saddle.SetParent(column,true);Destroy(mount);mounted++;
                foreach(var renderer in lamp.GetComponentsInChildren<Renderer>()){renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;}
            }
            // A different menu/tutorial assembly may have no usable column mesh.
            // Keep only rare authored lanterns, directly under a real overhead beam.
            var camera=Camera.main;
            if(camera)hanging.Sort((a,b)=>Mathf.Abs(a.position.x-camera.transform.position.x).CompareTo(Mathf.Abs(b.position.x-camera.transform.position.x)));
            if(mounted==0)foreach(var candidate in hanging)
            {
                if(pendants>=2)break;
                var bounds=ArtFixtureGeometry.Bounds(candidate);Transform beam=null;float nearest=3f;
                foreach(var possible in beams)
                {
                    var bb=ArtFixtureGeometry.Bounds(possible);
                    float d=Vector2.Distance(new Vector2(bounds.center.x,bounds.center.z),new Vector2(bb.center.x,bb.center.z));
                    if(bb.min.y>4.8f&&d<nearest){beam=possible;nearest=d;}
                }
                if(!beam)continue;
                var copy=Instantiate(candidate.gameObject,set.transform);copy.name="Редкий фонарь на короткой цепи под балкой";copy.SetActive(true);
                var chain=ArtFixtureGeometry.Named(copy.transform,"_Chain");
                if(!chain){Destroy(copy);continue;}
                var cb=chain.bounds;var scale=chain.transform.localScale;
                scale.y*=.20f/Mathf.Max(.001f,cb.size.y);scale.x*=1.6f;scale.z*=1.6f;chain.transform.localScale=scale;
                var cap=ArtFixtureGeometry.Named(copy.transform,"_Caps");cb=chain.bounds;
                if(cap)chain.transform.position+=Vector3.up*(cap.bounds.max.y-cb.min.y);
                bounds=ArtFixtureGeometry.Bounds(copy.transform);var top=ArtFixtureGeometry.Bounds(beam);
                copy.transform.position+=new Vector3(top.center.x-bounds.center.x,top.min.y-bounds.max.y,top.center.z-bounds.center.z);
                var robot=FindFirstObjectByType<RobotRig>();
                if(camera&&robot&&ForegroundFraming.ProjectBounds(camera,ArtFixtureGeometry.Bounds(copy.transform),out var lampRect)&&ForegroundFraming.ProjectBounds(camera,ArtFixtureGeometry.Bounds(robot.transform),out var robotRect))
                {
                    robotRect=Rect.MinMaxRect(robotRect.xMin-.025f,robotRect.yMin-.025f,robotRect.xMax+.025f,robotRect.yMax+.025f);
                    if(lampRect.Overlaps(robotRect)){Destroy(copy);continue;}
                }
                foreach(var renderer in copy.GetComponentsInChildren<Renderer>()){renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;}
                pendants++;
            }
            Debug.Log("[N3Lighting] "+SceneManager.GetActiveScene().name+": removed="+remove.Count+", wall lamps="+mounted+", short pendants="+pendants);
        }
    }
}
