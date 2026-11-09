// N3 standalone fallback. Remove this file when merging N2 HintIcons.cs.
// Public members match N2's WorldHintIcon; a cheap vector line is drawn without a UI document.
using UnityEngine;
using UnityEngine.Rendering;
namespace Rostok.UI.Hints
{
    public static class HintIcons
    {
        public const string Hook="hook", Grip="grip", GateBand="gate_band", Water="water", Gust="gust";
    }
    public sealed class WorldHintIcon : MonoBehaviour
    {
        public Transform Target;
        public string Icon=HintIcons.Hook;
        public Vector3 Offset=Vector3.up*.6f;
        public float ReferenceDistance=12,Size=64;
        public bool Visible=true;
        LineRenderer _line;
        Material _material;
        void Start()
        {
            var go=new GameObject("HintIcons.Hook: временная векторная иконка");go.transform.SetParent(transform,false);_line=go.AddComponent<LineRenderer>();
            _material=new Material(Shader.Find("Universal Render Pipeline/Unlit"));_material.color=new Color(.91f,.75f,.36f);
            _line.sharedMaterial=_material;_line.useWorldSpace=false;_line.positionCount=20;_line.startWidth=_line.endWidth=.028f;_line.numCapVertices=3;_line.numCornerVertices=3;
            _line.shadowCastingMode=ShadowCastingMode.Off;_line.receiveShadows=false;
            if(Icon==HintIcons.GateBand)
            {
                _line.positionCount=12;
                Vector3[] points={new Vector3(-.25f,-.16f,0),new Vector3(-.25f,.16f,0),new Vector3(.25f,.16f,0),new Vector3(.25f,-.16f,0),new Vector3(-.25f,-.16f,0),new Vector3(-.08f,-.16f,0),new Vector3(-.08f,.16f,0),new Vector3(.08f,.16f,0),new Vector3(.08f,-.16f,0),new Vector3(.08f,0,0),new Vector3(-.22f,0,0),new Vector3(.22f,0,0)};
                for(int i=0;i<points.Length;i++)_line.SetPosition(i,points[i]);
            }
            else if(Icon==HintIcons.Water)
            {
                _line.positionCount=33;
                for(int i=0;i<33;i++){float a=i*Mathf.PI*2/32;float wide=.16f*(.55f+.45f*Mathf.Sin(a));_line.SetPosition(i,new Vector3(Mathf.Cos(a)*wide,Mathf.Sin(a)*.23f,0));}
            }
            else if(Icon==HintIcons.Grip)
            {
                _line.positionCount=11;
                Vector3[] points={new Vector3(-.23f,.22f,0),new Vector3(-.23f,-.03f,0),new Vector3(-.1f,-.18f,0),new Vector3(-.05f,-.09f,0),new Vector3(-.12f,.02f,0),new Vector3(0,.12f,0),new Vector3(.12f,.02f,0),new Vector3(.05f,-.09f,0),new Vector3(.1f,-.18f,0),new Vector3(.23f,-.03f,0),new Vector3(.23f,.22f,0)};
                for(int i=0;i<points.Length;i++)_line.SetPosition(i,points[i]);
            }
            else
            {
                _line.SetPosition(0,new Vector3(-.1f,.28f,0));_line.SetPosition(1,new Vector3(.016f,.28f,0));_line.SetPosition(2,new Vector3(.016f,.11f,0));
                for(int i=3;i<20;i++){float a=Mathf.Lerp(90,340,(i-3f)/16)*Mathf.Deg2Rad;_line.SetPosition(i,new Vector3(.016f+Mathf.Cos(a)*.134f,-.02f+Mathf.Sin(a)*.134f,0));}
            }
        }
        void LateUpdate(){if(!_line)return;_line.enabled=Visible&&Target;if(Target)_line.transform.position=Target.position+Offset+Vector3.back*.08f;}
        void OnDestroy(){if(_material)Destroy(_material);}
    }
}
