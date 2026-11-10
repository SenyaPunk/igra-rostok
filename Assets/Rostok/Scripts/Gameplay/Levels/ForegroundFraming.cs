using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Two small baked kit silhouettes. No render targets, scene blur or gameplay transforms.</summary>
    [DefaultExecutionOrder(900)]
    public sealed class ForegroundFraming : MonoBehaviour
    {
        public const float BottomLimit=.18f, SideLimit=.12f, Parallax=1.75f;
        public bool Suppressed { get; set; }
        public bool WateringForegroundEnabled { get; set; }=true;
        public int WateringVisibleCount { get; private set; }
        public float WateringCoverage { get; private set; }
        Texture _approvedAtlas,_wateringAtlas;
        public int VisibleCount { get; private set; }
        public int VisibleTriangles { get; private set; }
        public int ProtectedRectCount=>_protected.Count;
        public float VisibleCoverage { get; private set; }
        public float Opacity { get; private set; }
        public IReadOnlyList<float> RoutePoints=>_points;
        public IReadOnlyList<Rect> VisibleTiles=>_visibleTiles;
        public IReadOnlyList<Rect> ProtectedRects=>_protected;
        readonly List<float> _points=new List<float>();
        readonly List<Rect> _protected=new List<Rect>(),_actorRects=new List<Rect>(),_tiles=new List<Rect>(),_scratch=new List<Rect>(),_visibleTiles=new List<Rect>();
        static readonly Rect[] EdgeBands={new Rect(0,0,1,BottomLimit),new Rect(0,BottomLimit,SideLimit,1-BottomLimit),new Rect(1-SideLimit,BottomLimit,SideLimit,1-BottomLimit)};
        static readonly Rect[] SideBands={new Rect(0,0,SideLimit,1),new Rect(1-SideLimit,0,SideLimit,1)};
        readonly List<Color> _colors=new List<Color>();
        readonly List<VisualElement> _uiRoots=new List<VisualElement>();
        readonly List<Vector3> _vertices=new List<Vector3>();readonly List<Vector2> _uv=new List<Vector2>();readonly List<int> _indices=new List<int>();
        readonly Mesh[] _meshes=new Mesh[2];readonly MeshRenderer[] _renderers=new MeshRenderer[2];
        readonly List<VisualElement> _ui=new List<VisualElement>();
        Renderer[] _mechanics;LevelController _controller;LevelWorldView _world;LevelSpec _spec;
        Camera _camera;Material _material;float _refreshUi;bool _modal;

        public void Configure(LevelWorldView world,LevelSpec spec,DifficultyProfile profile,Transform mechanics)
        {
            _world=world;_spec=spec;_camera=world.SceneCamera;
            _controller=FindFirstObjectByType<LevelController>();
            _mechanics=mechanics.GetComponentsInChildren<Renderer>(true);
            _points.Clear();int count=Mathf.Max(3,Mathf.CeilToInt(spec.Route.Length/14f));
            for(int i=0;i<count;i++)_points.Add(spec.Route.Length*(i+.48f)/count);
            if(!_material)
            {
                var template=Resources.Load<Material>("Foreground/Framing");
                if(!template){enabled=false;Debug.LogError("Foreground framing material missing");return;}
                _material=new Material(template){name="Размытый передний план: общий материал"};
                _approvedAtlas=template.GetTexture("_BaseMap");_wateringAtlas=Resources.Load<Texture2D>("Foreground/WateringAtlas");
                for(int i=0;i<2;i++)
                {
                    var go=new GameObject("Редкий размытый силуэт "+i,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(transform,false);
                    _meshes[i]=new Mesh{name="Только безопасные края кадра"};_meshes[i].MarkDynamic();go.GetComponent<MeshFilter>().sharedMesh=_meshes[i];
                    var r=_renderers[i]=go.GetComponent<MeshRenderer>();r.sharedMaterial=_material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;r.enabled=false;
                }
            }
            Opacity=0;_refreshUi=0;enabled=true;
        }
        void LateUpdate()=>Refresh(Time.unscaledDeltaTime);
        public void Refresh(float dt)
        {
            if(!_world||!_camera||!_material)return;
            bool waterers=WateringForegroundEnabled&&_spec.Id=="water-channels"&&_wateringAtlas;
            var atlas=waterers?_wateringAtlas:_approvedAtlas;
            if(_material.GetTexture("_BaseMap")!=atlas)_material.SetTexture("_BaseMap",atlas);
            GatherProtected();
            bool outsideRoom=_controller&&_controller.enabled&&!_controller.IsPlaying;
            bool interaction=_world.InteractionCameraActive||(_world.FollowCamera&&_world.FollowCamera.InteractionBlend>.001f);
            Opacity=Mathf.MoveTowards(Opacity,Suppressed||_modal||interaction||outsideRoom?0f:1f,Mathf.Max(0,dt)/.4f);
            // The interaction request hides the pass immediately; restoration has a long fade.
            bool hidden=Suppressed||interaction||_modal||outsideRoom;
            _material.SetFloat("_Opacity",hidden?0:Opacity*.98f);
            VisibleCount=VisibleTriangles=WateringVisibleCount=0;VisibleCoverage=WateringCoverage=0;_visibleTiles.Clear();
            float depth=Mathf.Max(1f,_camera.WorldToViewportPoint(_world.Point(0,0)).z);
            float width=2*depth*Mathf.Tan(_camera.fieldOfView*.5f*Mathf.Deg2Rad)*_camera.aspect;
            int slot=0;
            for(int i=0;i<_points.Count&&slot<2;i++)
            {
                float passage=Mathf.Abs(_world.Robot.transform.position.x-_world.Point(_points[i],0).x);
                if(passage>3.2f)continue;
                float passageAlpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.25f,3.2f,passage));
                float sx=.5f+(_world.Point(_points[i],0).x-_camera.transform.position.x)/width*Parallax;
                // Broad shelves or the waterer pass below the play area. A vine is
                // considered only if that bottom strip has no free rectangle.
                int kind=_spec.Id=="water-channels"?1:0;
                const float h=.28f,w=.64f;
                Rect rect=new Rect(sx-w*.5f,-.06f,w,h);
                if(rect.xMax<0||rect.xMin>1)continue;
                BuildTiles(rect,_protected,_tiles,_scratch);
                // Fit the entire baked object inside one free edge rectangle. Mapping a
                // huge sprite across subtracted holes left only unrecognisable fragments.
                float imageAspect=waterers&&kind==1?1.15f:kind==1?2f:2.1f;
                Rect fit;float area=FitTile(imageAspect,.18f,out fit);
                // If floor-level stations consume the bottom strip, a hanging vine can
                // enter from an upper side edge. It follows the same route/parallax point.
                if(area==0&&(sx<.22f||sx>.78f))
                {
                    kind=2;imageAspect=.72f;
                    BuildTiles(new Rect(sx-w*.5f,.68f,w,.32f),_protected,_tiles,_scratch,true);
                    area=FitTile(imageAspect,.32f,out fit);
                }
                if(area<=0)continue;
                var renderer=_renderers[slot];var mesh=_meshes[slot];slot++;
                _tiles.Clear();_tiles.Add(fit);rect=fit;
                // Actual edge tiles are already subtracted from live robot, station,
                // corridor and HUD bounds. A large offscreen sprite must not fade as a
                // whole merely because its invisible middle overlaps an actor.
                float actorFade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.075f,.115f,fit.height))*passageAlpha;
                WriteMesh(mesh,rect,kind,actorFade,depth*.48f);
                renderer.enabled=!hidden&&Opacity>.001f&&actorFade>.001f&&_indices.Count>0;
                if(renderer.enabled)
                {
                    VisibleCount++;if(waterers&&kind==1)WateringVisibleCount++;VisibleTriangles+=_indices.Count/3;_visibleTiles.AddRange(_tiles);
                    foreach(var tile in _tiles){float coverage=tile.width*tile.height*actorFade;VisibleCoverage+=coverage;if(waterers&&kind==1)WateringCoverage+=coverage;}
                }
            }
            while(slot<2)_renderers[slot++].enabled=false;
        }

        float FitTile(float aspect,float maxHeight,out Rect fit)
        {
            fit=new Rect();float area=0;
            foreach(var tile in _tiles)
            {
                bool bottom=tile.yMin<.0001f;bool edge=bottom||tile.xMin<.0001f||tile.xMax>.9999f;if(!edge)continue;
                float h=Mathf.Min(maxHeight,Mathf.Min(tile.height,tile.width*_camera.aspect/aspect));
                float w=h*aspect/_camera.aspect;
                if(h<.085f||w<.035f)continue;
                if(w*h>area){area=w*h;fit=new Rect(tile.center.x-w*.5f,tile.yMin,w,h);}
            }
            return area;
        }

        void GatherProtected()
        {
            _protected.Clear();_actorRects.Clear();_modal=false;
            AddBounds(_world.RobotCameraBounds,.035f,true);
            if(_world.InteractionSubjectBounds.size.sqrMagnitude>.001f)AddBounds(_world.InteractionSubjectBounds,.035f,true);
            foreach(var r in _mechanics)
            {
                if(!r||!r.enabled||!r.gameObject.activeInHierarchy)continue;
                var b=r.bounds;
                // Skip only whole-room atmosphere/ribbons. Stations, moving lids, petals and their rings remain live bounds.
                if(b.size.x>12f||b.size.sqrMagnitude<.00001f||r.name.Contains("тень")||r.name.Contains("Тень")||r is ParticleSystemRenderer)continue;
                AddBounds(b,.018f,true);
            }
            // Project the full live corridor mesh height, including expanded station pockets.
            // An extra 20cm and viewport margin keep the blurred edge outside its silhouette.
            float depth=_camera.WorldToViewportPoint(_world.Point(0,0)).z;
            var left=_camera.ViewportToWorldPoint(new Vector3(-.05f,.5f,depth));var right=_camera.ViewportToWorldPoint(new Vector3(1.05f,.5f,depth));
            float begin=Mathf.Max(0,left.x-_world.transform.position.x),end=Mathf.Min(_spec.Route.Length,right.x-_world.transform.position.x);
            for(float x=begin;x<end;x+=.65f)
            {
                float next=Mathf.Min(end,x+.65f),a=_spec.Route.CenterAt(x),b=_spec.Route.CenterAt(next);
                float radius=Mathf.Max(_spec.CorridorHalfHeightAt(x),_spec.CorridorHalfHeightAt(next))+.20f;
                AddBounds(new Bounds(_world.Point((x+next)*.5f,(a+b)*.5f),new Vector3(next-x,Mathf.Abs(a-b)+radius*2,.12f)),.012f,false);
            }
            if(Time.unscaledTime>=_refreshUi||_ui.Count==0)
            {
                _refreshUi=Time.unscaledTime+.5f;_uiRoots.Clear();
                foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                    if(doc.rootVisualElement!=null)_uiRoots.Add(doc.rootVisualElement);
            }
            // Traverse live roots every frame: newly shown toasts/cards are protected immediately.
            _ui.Clear();foreach(var root in _uiRoots)if(root.panel!=null)CollectUi(root);
            foreach(var e in _ui)
            {
                if(e.panel==null||!e.visible||e.resolvedStyle.display==DisplayStyle.None||!AncestorsVisible(e))continue;
                Rect b=e.worldBound;var root=e.panel.visualTree.worldBound;
                if(root.width<1||root.height<1||b.width<1||b.height<1)continue;
                var rect=new Rect((b.xMin-root.xMin)/root.width,1-(b.yMax-root.yMin)/root.height,b.width/root.width,b.height/root.height);
                if(rect.width>.65f&&rect.height>.35f)_modal=true;
                AddRect(rect,.014f,false);
            }
        }
        void CollectUi(VisualElement element)
        {
            bool text=element is TextElement t&&!string.IsNullOrEmpty(t.text);
            bool backing=element.resolvedStyle.backgroundColor.a>.2f&&!element.ClassListContains("scrim")&&!element.name.Contains("scrim");
            if(text||element is Button||element.ClassListContains("gauge")||backing)_ui.Add(element);
            foreach(var child in element.Children())CollectUi(child);
        }
        static bool AncestorsVisible(VisualElement e)
        {
            for(var p=e;p!=null;p=p.parent)if(!p.visible||p.resolvedStyle.display==DisplayStyle.None||p.resolvedStyle.opacity<.01f)return false;
            return true;
        }
        void AddBounds(Bounds bounds,float margin,bool actor)
        {
            if(ProjectBounds(_camera,bounds,out var rect))AddRect(rect,margin,actor);
        }
        void AddRect(Rect rect,float margin,bool actor)
        {
            rect=Rect.MinMaxRect(rect.xMin-margin,rect.yMin-margin,rect.xMax+margin,rect.yMax+margin);
            if(!rect.Overlaps(new Rect(0,0,1,1)))return;
            _protected.Add(rect);if(actor)_actorRects.Add(rect);
        }
        public static bool ProjectBounds(Camera camera,Bounds bounds,out Rect rect)
        {
            Vector2 min=new Vector2(float.MaxValue,float.MaxValue),max=new Vector2(float.MinValue,float.MinValue);bool front=false;
            for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            {
                var p=camera.WorldToViewportPoint(bounds.center+Vector3.Scale(bounds.extents,new Vector3(x,y,z)));
                if(p.z<=camera.nearClipPlane)continue;front=true;min=Vector2.Min(min,p);max=Vector2.Max(max,p);
            }
            rect=Rect.MinMaxRect(min.x,min.y,max.x,max.y);return front&&rect.Overlaps(new Rect(0,0,1,1));
        }
        public static void BuildTiles(Rect silhouette,IReadOnlyList<Rect> protectedRects,List<Rect> tiles,List<Rect> scratch,bool sidesOnly=false)
        {
            tiles.Clear();
            foreach(var edge in sidesOnly?SideBands:EdgeBands)
            {var r=Intersection(silhouette,edge);if(r.width>0&&r.height>0)tiles.Add(r);}
            foreach(var block in protectedRects)
            {
                scratch.Clear();foreach(var tile in tiles)Subtract(tile,block,scratch);
                tiles.Clear();tiles.AddRange(scratch);
                // Fail closed for an unexpectedly dense HUD/scene; never drop protection rectangles.
                if(tiles.Count>128){tiles.Clear();return;}
            }
        }
        static Rect Intersection(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Max(a.xMin,b.xMin),Mathf.Max(a.yMin,b.yMin),Mathf.Min(a.xMax,b.xMax),Mathf.Min(a.yMax,b.yMax));
        static void Subtract(Rect a,Rect b,List<Rect> output)
        {
            // Keep a subpixel gap: Rect stores width, so reconstructing xMax/yMax can round into a touching blocker.
            const float gap=.00001f;
            b=Rect.MinMaxRect(b.xMin-gap,b.yMin-gap,b.xMax+gap,b.yMax+gap);
            var cut=Intersection(a,b);if(cut.width<=0||cut.height<=0){output.Add(a);return;}
            AddTile(output,a.xMin,a.yMin,cut.xMin,a.yMax);AddTile(output,cut.xMax,a.yMin,a.xMax,a.yMax);
            AddTile(output,cut.xMin,a.yMin,cut.xMax,cut.yMin);AddTile(output,cut.xMin,cut.yMax,cut.xMax,a.yMax);
        }
        static void AddTile(List<Rect> output,float x0,float y0,float x1,float y1){if(x1-x0>.00001f&&y1-y0>.00001f)output.Add(Rect.MinMaxRect(x0,y0,x1,y1));}
        void WriteMesh(Mesh mesh,Rect rect,int kind,float alpha,float depth)
        {
            _vertices.Clear();_uv.Clear();_indices.Clear();
            _colors.Clear();
            foreach(var tile in _tiles)
            {
                int k=_vertices.Count;
                AddVertex(tile.xMin,tile.yMin,rect,kind,alpha,depth);AddVertex(tile.xMax,tile.yMin,rect,kind,alpha,depth);
                AddVertex(tile.xMax,tile.yMax,rect,kind,alpha,depth);AddVertex(tile.xMin,tile.yMax,rect,kind,alpha,depth);
                _indices.Add(k);_indices.Add(k+1);_indices.Add(k+2);_indices.Add(k);_indices.Add(k+2);_indices.Add(k+3);
            }
            mesh.Clear();mesh.SetVertices(_vertices);mesh.SetUVs(0,_uv);mesh.SetColors(_colors);mesh.SetTriangles(_indices,0);mesh.RecalculateBounds();
        }
        void AddVertex(float x,float y,Rect rect,int kind,float alpha,float depth)
        {
            _vertices.Add(transform.InverseTransformPoint(_camera.ViewportToWorldPoint(new Vector3(x,y,depth))));
            var uv=new Vector2((x-rect.xMin)/rect.width,(y-rect.yMin)/rect.height);
            _uv.Add(new Vector2((kind%2+uv.x)*.5f,(1-kind/2+uv.y)*.5f));_colors.Add(new Color(x,y,1,alpha));
        }
        void OnDisable(){foreach(var r in _renderers)if(r)r.enabled=false;VisibleCount=VisibleTriangles=WateringVisibleCount=0;VisibleCoverage=WateringCoverage=0;_visibleTiles.Clear();}
        void OnDestroy(){foreach(var mesh in _meshes)if(mesh)Destroy(mesh);if(_material)Destroy(_material);}
    }
}
