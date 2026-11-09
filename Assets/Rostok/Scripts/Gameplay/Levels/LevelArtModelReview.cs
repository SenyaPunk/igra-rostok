using System;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        // Only used by the explicit N3 inspection command. All four specimens share camera,
        // illumination, palette mapping and a ground plane; size normalisation is recorded.
        public GameObject CreateModelComparison(Transform subject, string[] referenceIds, bool plants, float subjectYaw = 0f)
        {
            if (!subject) throw new ArgumentNullException(nameof(subject));
            var row = new GameObject("N3 model comparison: shared studio");
            var specimen = Instantiate(subject.gameObject, row.transform);
            specimen.name = "N3 assembly";
            foreach (var behaviour in specimen.GetComponentsInChildren<MonoBehaviour>()) behaviour.enabled = false;
            foreach (var line in specimen.GetComponentsInChildren<LineRenderer>()) line.enabled = false;
            PlaceReviewSpecimen(specimen, 0, subjectYaw);
            for (int i = 0; i < referenceIds.Length; i++)
            {
                var kit = Model(referenceIds[i], plants, row.transform, Vector3.zero, 1f);
                if (!kit) throw new InvalidOperationException("Missing comparison reference " + referenceIds[i]);
                if (referenceIds[i] == "30-lamp-wall")
                {
                    var mount = new GameObject("Wall lantern mounted on kit column").transform; mount.SetParent(row.transform, false);
                    var column = Model("12-column-tall", false, mount, Vector3.zero, 1f);
                    column.transform.Rotate(0,180,0);
                    var chainSource=Model("29-lamp-hanging",false,null,Vector3.zero,1f);
                    ArtFixtureGeometry.AddLampLink(kit.transform,chainSource);Destroy(chainSource);
                    kit.transform.SetParent(mount, true);kit.transform.localPosition=Vector3.up*2.6f;
                    var saddle=ArtFixtureGeometry.MountLamp(kit.transform,column.transform,Vector3.back);
                    _ownedMeshes.Add(saddle.GetComponent<MeshFilter>().sharedMesh);
                    PlaceReviewSpecimen(mount.gameObject, i + 1, 0);
                }
                else PlaceReviewSpecimen(kit, i + 1, 0);
            }
            Box("Shared ivory studio floor", new Vector3(6.9f,-.13f,0), new Vector3(22,.2f,9), _cream, row.transform);
            if (_scenery) _scenery.gameObject.SetActive(false);
            if (_mechanics) _mechanics.gameObject.SetActive(false);
            if (Robot) Robot.gameObject.SetActive(false);
            if (FollowCamera) FollowCamera.enabled = false;
            if (SceneCamera)
            {
                SceneCamera.transform.position = new Vector3(6.9f,4.1f,-15.8f);
                SceneCamera.transform.rotation = Quaternion.LookRotation(new Vector3(6.9f,1.4f,0)-SceneCamera.transform.position);
                SceneCamera.fieldOfView=34f;
                SceneCamera.backgroundColor=new Color(.54f,.62f,.58f);
            }
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if(light.type==LightType.Directional){light.color=new Color(1f,.97f,.91f);light.intensity=2f;light.transform.rotation=Quaternion.Euler(40,-30,0);light.shadows=LightShadows.None;}
            RenderSettings.ambientSkyColor = new Color(.72f,.78f,.76f);
            RenderSettings.ambientEquatorColor = new Color(.56f,.62f,.57f);
            return row;
        }
        void PlaceReviewSpecimen(GameObject go, int column, float yaw)
        {
            go.transform.localRotation=Quaternion.Euler(0,yaw-18f,0);
            var bounds=ReviewBounds(go);
            float factor=Mathf.Min(3.35f/Mathf.Max(.01f,bounds.size.y),3.8f/Mathf.Max(.01f,bounds.size.x));
            go.transform.localScale*=factor;
            bounds=ReviewBounds(go);
            go.transform.position+=new Vector3(column*4.6f-bounds.center.x,-bounds.min.y,-bounds.center.z);
        }
        static Bounds ReviewBounds(GameObject go)
        {
            bool found=false;var result=new Bounds();
            foreach(var renderer in go.GetComponentsInChildren<Renderer>())
                if(renderer.enabled&&!(renderer is LineRenderer))
                {if(!found){result=renderer.bounds;found=true;}else result.Encapsulate(renderer.bounds);}
            return result;
        }
    }
}
