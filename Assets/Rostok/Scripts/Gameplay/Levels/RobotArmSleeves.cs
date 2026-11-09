using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    // Short overlapping sleeves use the robot's own bevelled forearm mesh and material.
    public sealed class RobotArmSleeves : MonoBehaviour
    {
        float _flash;
        public void Flash(){_flash=.28f;}
        Mesh _outlineMesh;Material _outlineMaterial;
        Transform _arm; Mesh _mesh; readonly Transform[] _sleeves=new Transform[3];
        void Start()
        {
            var rig=GetComponent<RobotRig>();var body=rig&&rig.Body?rig.Body:transform;
            var combine=new List<CombineInstance>();
            foreach(var f in GetComponentsInChildren<MeshFilter>(true))if(f.name.StartsWith("RST_Shell_",System.StringComparison.Ordinal)&&f.sharedMesh)
                combine.Add(new CombineInstance{mesh=f.sharedMesh,transform=body.worldToLocalMatrix*f.transform.localToWorldMatrix});
            if(combine.Count>0)
            {
                _outlineMesh=new Mesh{name="Общий тонкий контур корпуса"};_outlineMesh.CombineMeshes(combine.ToArray(),true,true);
                var vertices=_outlineMesh.vertices;var normals=_outlineMesh.normals;
                for(int i=0;i<vertices.Length;i++)vertices[i]+=normals[i]*.01f;
                _outlineMesh.vertices=vertices;_outlineMesh.RecalculateBounds();
                _outlineMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name="Мягкий тёмный контур Ростка"};_outlineMaterial.SetColor("_BaseColor",new Color(.13f,.24f,.21f));_outlineMaterial.SetInt("_Cull",1);
                var go=new GameObject("Тонкий контур резкого игрового плана",typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(body,false);
                go.GetComponent<MeshFilter>().sharedMesh=_outlineMesh;var edgeRenderer=go.GetComponent<MeshRenderer>();edgeRenderer.sharedMaterial=_outlineMaterial;edgeRenderer.shadowCastingMode=ShadowCastingMode.Off;edgeRenderer.receiveShadows=false;
            }

            foreach(var t in GetComponentsInChildren<Transform>(true))if(t.name=="RST_Gripper_forearm"){_arm=t;break;}
            if(!_arm)return;var filter=_arm.GetComponentInChildren<MeshFilter>();if(!filter)return;
            _mesh=filter.sharedMesh;var renderer=filter.GetComponent<MeshRenderer>();
            for(int i=0;i<3;i++)
            {
                var go=new GameObject("Короткая секция руки "+i,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(transform,false);
                go.GetComponent<MeshFilter>().sharedMesh=_mesh;go.GetComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
                go.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;_sleeves[i]=go.transform;
            }
        }
        void OnDestroy(){if(_outlineMesh)Destroy(_outlineMesh);if(_outlineMaterial)Destroy(_outlineMaterial);}
        void LateUpdate()
        {
            _flash=Mathf.Max(0,_flash-Time.unscaledDeltaTime);
            if(_outlineMaterial)_outlineMaterial.SetColor("_BaseColor",_flash>0?new Color(1f,.72f,.32f):new Color(.13f,.24f,.21f));
            if(!_arm||!_mesh)return;
            for(int i=0;i<3;i++)
            {
                var sleeve=_sleeves[i];var b=_mesh.bounds;
                sleeve.position=_arm.TransformPoint(new Vector3(b.center.x,Mathf.Lerp(b.min.y,b.max.y,(i+1)/4f),b.center.z));
                sleeve.rotation=_arm.rotation;var scale=_arm.lossyScale;
                // Broad collars divide a long single rod into three readable telescopic stages.
                sleeve.localScale=new Vector3(scale.x*(1.65f-i*.16f)/transform.lossyScale.x,scale.y*.19f/transform.lossyScale.y,scale.z*(1.65f-i*.16f)/transform.lossyScale.z);
                sleeve.position-=sleeve.TransformVector(b.center);
            }
        }
    }
}
