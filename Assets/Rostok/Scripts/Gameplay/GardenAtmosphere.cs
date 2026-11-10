using System.Collections;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.Gameplay.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    /// <summary>Two bounded unlit systems; no collision, lights, trails or noise modules.</summary>
    [DefaultExecutionOrder(1100)]
    public sealed class GardenAtmosphere : MonoBehaviour
    {
        public static bool EffectsEnabled { get=>PlayerPrefs.GetInt("Rostok.DecorativeEffects",1)!=0;set{PlayerPrefs.SetInt("Rostok.DecorativeEffects",value?1:0);PlayerPrefs.Save();} }
        public bool Suppressed,Manual;
        public float Tailwind;
        public int LiveCount { get; private set; }
        public int VisibleCount { get; private set; }
        public int Budget=>Economy?48:96;
        public string Theme { get; private set; }
        public ParticleSystem Ambient=>_ambient;
        public ParticleSystem Responses=>_responses;
        ParticleSystem _ambient,_responses;Camera _camera;LevelWorldView _world;RobotRig _robot;
        readonly ParticleSystem.Particle[] _buffer=new ParticleSystem.Particle[128];
        readonly List<Rect> _safe=new List<Rect>(),_uiSafe=new List<Rect>();
        Renderer[] _stations;readonly List<VisualElement> _roots=new List<VisualElement>();
        float _clock,_emit,_refresh;Material _material;
        bool Economy=>RostokApp.Instance&&RostokApp.Instance.Graphics.ActiveQuality==GraphicsQualityLevel.Economy;
        public bool Allowed=>EffectsEnabled&&!(RostokApp.Instance&&RostokApp.Instance.Settings.Accessibility.ReduceMotion)&&!Suppressed;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded+=OnScene;OnScene(SceneManager.GetActiveScene(),LoadSceneMode.Single);
        }
        static void OnScene(Scene scene,LoadSceneMode mode)
        {
            if(scene.name!="MainMenu"&&scene.name!="Tutorial")return;
            var go=new GameObject("Спокойная пыль в лучах");go.AddComponent<GardenAtmosphere>().StartCoroutine(WaitForCamera(go,scene.name));
        }
        static IEnumerator WaitForCamera(GameObject go,string theme)
        {yield return null;yield return null;if(go&&Camera.main)go.GetComponent<GardenAtmosphere>().Configure(Camera.main,theme,null);}
        public void Configure(Camera camera,string theme,LevelWorldView world)
        {
            if(_ambient)Destroy(_ambient.gameObject);if(_responses)Destroy(_responses.gameObject);
            _camera=camera;_world=world;Theme=theme;_stations=world?world.transform.Find("Механики")?.GetComponentsInChildren<Renderer>(true):null;_robot=FindFirstObjectByType<RobotRig>();
            _material=Resources.Load<Material>("Atmosphere/GardenParticles");
            if(!_material){enabled=false;return;}
            _ambient=Make("Медленные частицы атмосферы",72);_responses=Make("Короткий мягкий отклик",24);
            Debug.Log($"[RostokAtmosphere] theme={Theme} allowed={Allowed} effects={EffectsEnabled} economy={Economy} budget={Budget}");
        }
        ParticleSystem Make(string name,int max)
        {
            var go=new GameObject(name);go.transform.SetParent(transform,false);var ps=go.AddComponent<ParticleSystem>();
            var main=ps.main;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;main.startLifetime=8;main.startSpeed=0;main.maxParticles=max;main.loop=true;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=_material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV,ParticleSystemVertexStream.Custom1X});
            // The atlas selector is carried in Custom1.x, updated alongside our small fixed buffer.
            var data=ps.customData;data.enabled=true;data.SetMode(ParticleSystemCustomData.Custom1,ParticleSystemCustomDataMode.Vector);data.SetVectorComponentCount(ParticleSystemCustomData.Custom1,1);
            ps.Play();return ps;
        }
        void LateUpdate(){if(!Manual)Advance(Time.unscaledDeltaTime);}
        public void Advance(float dt)
        {
            if(!_camera||!_ambient)return;_clock+=dt;VisibleCount=0;
            if(!Allowed){_ambient.Clear();_responses.Clear();LiveCount=0;return;}
            Protect();
            var am=_ambient.main;am.maxParticles=Economy?36:72;var rm=_responses.main;rm.maxParticles=Economy?12:24;
            _emit+=dt*(Economy?4.5f:9f);
            while(_emit>=1){_emit-=1;SpawnAmbient();}
            Filter(_ambient,dt);Filter(_responses,dt);LiveCount=_ambient.particleCount+_responses.particleCount;
        }
        void Protect()
        {
            _safe.Clear();_uiSafe.Clear();
            if(_world)
            {
                var robotBounds=_world.RobotCameraBounds;robotBounds.Expand(new Vector3(1.5f,1.2f,.2f));
                if(ForegroundFraming.ProjectBounds(_camera,robotBounds,out var safeRobot))_safe.Add(safeRobot);
                if(_stations!=null)foreach(var renderer in _stations)
                {
                    if(!renderer||!renderer.enabled||!renderer.gameObject.activeInHierarchy)continue;
                    var b=renderer.bounds;if(b.size.x>12||b.size.sqrMagnitude<.00001f||renderer.name.Contains("тень")||renderer.name.Contains("Тень")||renderer is ParticleSystemRenderer)continue;
                    if(ForegroundFraming.ProjectBounds(_camera,b,out var station))_safe.Add(station);
                }
            }
            if(Time.unscaledTime>=_refresh||_roots.Count==0)
            {_refresh=Time.unscaledTime+1;_roots.Clear();foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))_roots.Add(doc.rootVisualElement);}
            foreach(var root in _roots)if(root!=null&&root.panel!=null)ProtectUi(root,root.panel.visualTree.worldBound);
            var robot=_robot;
            if(robot&&ForegroundFraming.ProjectBounds(_camera,new Bounds(robot.transform.position,Vector3.one*1.4f),out var rb))_safe.Add(rb);
        }
        void ProtectUi(VisualElement e,Rect root)
        {
            if(!e.visible||e.resolvedStyle.display==DisplayStyle.None||e.resolvedStyle.opacity<.01f)return;
            if((e is TextElement t&&!string.IsNullOrEmpty(t.text))||e is Button||e.ClassListContains("gauge"))
            {var b=e.worldBound;var rect=new Rect(b.x/root.width,1-b.yMax/root.height,b.width/root.width,b.height/root.height);_safe.Add(rect);_uiSafe.Add(rect);}
            foreach(var c in e.Children())ProtectUi(c,root);
        }
        bool Clear(Vector3 position,float radius)
        {
            var p=_camera.WorldToViewportPoint(position);if(p.z<=0||p.x<0||p.x>1||p.y<0||p.y>1)return false;
            var rect=new Rect(p.x-radius,p.y-radius,radius*2,radius*2);foreach(var b in _safe)if(rect.Overlaps(b))return false;return true;
        }
        bool ResponseClear(Vector3 position)
        {
            var p=_camera.WorldToViewportPoint(position);if(p.z<=0||p.x<0||p.x>1||p.y<0||p.y>1)return false;
            var r=new Rect(p.x-.014f,p.y-.014f,.028f,.028f);foreach(var b in _uiSafe)if(r.Overlaps(b))return false;return true;
        }
        void SpawnAmbient()
        {
            Vector3 p=Vector3.zero;float y=0;bool found=false;
            for(int attempt=0;attempt<8;attempt++)
            {
                float x=Random.Range(.03f,.97f);y=Random.value<.6f?Random.Range(.03f,.25f):Random.Range(.73f,.98f);
                float depth=_world?Mathf.Abs(_camera.transform.position.z-_world.transform.position.z)+2f:Random.Range(8f,12f);
                p=_camera.ViewportToWorldPoint(new Vector3(x,y,depth));if(Clear(p,.014f)){found=true;break;}
            }
            if(!found)return;

            int type;Color color;Vector3 velocity;
            if(Theme=="seed-hall"){type=Random.value<.06f?2:Random.value<.55f?0:1;color=new Color(1,.91f,.7f,.34f);velocity=new Vector3(.09f,-.035f,0);}
            else if(Theme=="water-channels"){type=y<.3f?(Random.value<.5f?4:5):3;color=new Color(.66f,.86f,.92f,.3f);velocity=new Vector3(.018f,type==4?.1f:-.08f,0);}
            else if(Theme=="greenhouse-heart"){type=Random.value<.5f?5:6;color=type==6?new Color(1,.65f,.56f,.37f):new Color(1,.87f,.48f,.34f);velocity=new Vector3(.045f,type==6?-.11f:.025f,0);}
            else{type=7;color=new Color(1,.91f,.72f,.24f);velocity=new Vector3(.024f,.035f,0);}
            Emit(_ambient,p,velocity,type,type==2?.40f:type==0?.34f:type==6?.27f:.20f,color,Random.Range(6f,10f));
        }
        public void Burst(Vector3 at,string action)
        {
            if(!Allowed||!_responses)return;
            Protect();int count=Economy?5:10;int type=action=="water"?3:action=="gate"?7:5;
            for(int i=0;i<count;i++)Emit(_responses,at+Random.insideUnitSphere*.25f,new Vector3(Random.Range(-.16f,.16f),Random.Range(.05f,.22f),0),action=="water"&&i>=count-2?6:type,.055f,action=="seed"?new Color(1,.85f,.45f,.45f):new Color(.62f,.85f,1,.36f),.7f);
        }
        void Emit(ParticleSystem ps,Vector3 p,Vector3 v,int type,float size,Color color,float life)
        {
            var ep=new ParticleSystem.EmitParams{position=p,velocity=v,startSize=size,startLifetime=life,startColor=color,rotation=Random.Range(0,360),randomSeed=(uint)(type+1)};ps.Emit(ep,1);
        }
        readonly List<Vector4> _custom=new List<Vector4>(128);
        void Filter(ParticleSystem ps,float dt)
        {
            int n=ps.GetParticles(_buffer);_custom.Clear();
            for(int i=0;i<n;i++)
            {
                var p=_buffer[i];
                if(ps==_ambient) {
                    var v=p.velocity;float target=Tailwind>.01f?1.5f*Tailwind:.05f;
                    v.x=Mathf.Lerp(v.x,target,1f-Mathf.Exp(-dt*3f));p.velocity=v;
                }
                p.rotation+=dt*(p.randomSeed==3?12:6);float fade=Mathf.Min(p.remainingLifetime/.7f,(p.startLifetime-p.remainingLifetime)/.7f);
                float a=(ps==_responses?ResponseClear(p.position):Clear(p.position,.013f))?Mathf.Clamp01(fade):0;
                var c=p.startColor;c.a=(byte)(a*(ps==_ambient?158:116));p.startColor=c;if(c.a>10)VisibleCount++;_buffer[i]=p;_custom.Add(new Vector4(p.randomSeed-1,0,0,0));
            }
            ps.SetParticles(_buffer,n);ps.SetCustomParticleData(_custom,ParticleSystemCustomData.Custom1);
        }
    }
}
