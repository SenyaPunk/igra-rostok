using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    // Three overlapping brass stages follow the original forearm without moving its pivots.
    public sealed class RobotArmSleeves : MonoBehaviour
    {
        float _flash;
        public void Flash(){_flash=.28f;}
        Mesh _outlineMesh;Material _outlineMaterial,_brass;
        Transform _arm; Mesh _mesh; readonly Transform[] _sleeves=new Transform[3],_joints=new Transform[2]; Mesh _jointMesh;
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
            _mesh=filter.sharedMesh;
            _brass=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Латунь сегментной руки"};
            _brass.SetColor("_BaseColor",new Color(.83f,.57f,.20f));_brass.SetFloat("_Metallic",.65f);_brass.SetFloat("_Smoothness",.55f);
            foreach(var f in GetComponentsInChildren<MeshFilter>(true))if(f.name=="RST_Gripper_wrist_ball")_jointMesh=f.sharedMesh;
            if(_jointMesh)for(int i=0;i<2;i++) {
                var go=new GameObject("Шарнир сегментной руки "+i,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(transform,false);
                go.GetComponent<MeshFilter>().sharedMesh=_jointMesh;go.GetComponent<MeshRenderer>().sharedMaterial=_brass;
                go.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;_joints[i]=go.transform;
            }
            for(int i=0;i<3;i++)
            {
                var go=new GameObject("Короткая секция руки "+i,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(transform,false);
                go.GetComponent<MeshFilter>().sharedMesh=_mesh;go.GetComponent<MeshRenderer>().sharedMaterial=_brass;
                go.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;_sleeves[i]=go.transform;
            }
        }
        void OnDestroy(){if(_outlineMesh)Destroy(_outlineMesh);if(_outlineMaterial)Destroy(_outlineMaterial);if(_brass)Destroy(_brass);}
        void LateUpdate() { RefreshGeometry(); }
        public void RefreshGeometry()
        {
            _flash=Mathf.Max(0,_flash-Time.unscaledDeltaTime);
            if(_outlineMaterial)_outlineMaterial.SetColor("_BaseColor",_flash>0?new Color(1f,.72f,.32f):new Color(.13f,.24f,.21f));
            if(!_arm||!_mesh)return;
            for(int i=0;i<3;i++)
            {
                var sleeve=_sleeves[i];var b=_mesh.bounds;
                sleeve.position=_arm.TransformPoint(new Vector3(b.center.x,Mathf.Lerp(b.min.y,b.max.y,(i+.5f)/3f),b.center.z));
                sleeve.rotation=_arm.rotation;var scale=_arm.lossyScale;
                // Preserve the animated rod length; only thicken its three overlapping sections.
                float diameter=.095f-i*.012f;
                sleeve.localScale=new Vector3(diameter/Mathf.Max(.001f,b.size.x),scale.y*.37f/transform.lossyScale.y,diameter/Mathf.Max(.001f,b.size.z));
                sleeve.position-=sleeve.TransformVector(b.center);
            }
            if(_jointMesh)for(int i=0;i<2;i++) {
                var joint=_joints[i];var b=_mesh.bounds;var jb=_jointMesh.bounds;
                joint.position=_arm.TransformPoint(new Vector3(b.center.x,Mathf.Lerp(b.min.y,b.max.y,(i+1)/3f),b.center.z));
                joint.rotation=_arm.rotation;joint.localScale=Vector3.one*(.105f/Mathf.Max(jb.size.x,Mathf.Max(jb.size.y,jb.size.z)));
                joint.position-=joint.TransformVector(jb.center);
            }
        }
    }
}
