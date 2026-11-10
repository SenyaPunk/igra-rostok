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
        public const float BottomLimit=.25f, TopLimit=.25f, SideLimit=.18f, Parallax=1.9f;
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
        static readonly Rect[] EdgeBands={new Rect(0,0,1,BottomLimit),new Rect(0,1-TopLimit,1,TopLimit),new Rect(0,BottomLimit,SideLimit,1-BottomLimit-TopLimit),new Rect(1-SideLimit,BottomLimit,SideLimit,1-BottomLimit-TopLimit)};
        static readonly Rect[] SideBands={new Rect(0,0,SideLimit,1),new Rect(1-SideLimit,0,SideLimit,1)};
        readonly List<Color> _colors=new List<Color>();
        readonly List<Vector4> _clipRects=new List<Vector4>();
        readonly List<VisualElement> _uiRoots=new List<VisualElement>();
        readonly List<Vector3> _vertices=new List<Vector3>();readonly List<Vector2> _uv=new List<Vector2>();readonly List<int> _indices=new List<int>();
        readonly Mesh[] _meshes=new Mesh[2];readonly MeshRenderer[] _renderers=new MeshRenderer[2];
        readonly List<VisualElement> _ui=new List<VisualElement>();
        Renderer[] _mechanics;LevelController _controller;LevelWorldView _world;LevelSpec _spec;
        Camera _camera;Material _material;float _refreshUi,_passageSpan;bool _modal;

        public void Configure(LevelWorldView world,LevelSpec spec,DifficultyProfile profile,Transform mechanics)
        {
            _world=world;_spec=spec;_camera=world.SceneCamera;DecorationOverlay.Attach(_camera);
            _controller=FindFirstObjectByType<LevelController>();
            _mechanics=mechanics.GetComponentsInChildren<Renderer>(true);
            _passageSpan=Mathf.Max(.75f,profile.ForwardSpeed*.95f);
            _points.Clear();int count=Mathf.Max(3,Mathf.RoundToInt(spec.Route.Length/Mathf.Max(1f,profile.ForwardSpeed*4.5f)));
            for(int i=0;i<count;i++)_points.Add(spec.Route.Length*(i+.48f)/count);
            if(!_material)
            {
                var template=Resources.Load<Material>("Foreground/Framing");
                if(!template){enabled=false;Debug.LogError("Foreground framing material missing");return;}
                _material=new Material(template){name="Размытый передний план: общий материал"};
                _approvedAtlas=template.GetTexture("_BaseMap");_wateringAtlas=_approvedAtlas;
                for(int i=0;i<2;i++)
                {
                    var go=new GameObject("Редкий размытый силуэт "+i,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(transform,false);go.layer=DecorationOverlay.Layer;
                    _meshes[i]=new Mesh{name="Только безопасные края кадра"};_meshes[i].MarkDynamic();go.GetComponent<MeshFilter>().sharedMesh=_meshes[i];
                    var r=_renderers[i]=go.GetComponent<MeshRenderer>();r.sharedMaterial=_material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;r.allowOcclusionWhenDynamic=false;r.enabled=false;
                }
            }
            // RC7 review: the cropped PNG still reads as a dark floor stain.
            // Retain the assets, but withhold this optional decorative pass.
            Opacity=0;_refreshUi=0;enabled=false;
        }
        void LateUpdate()=>Refresh(Time.unscaledDeltaTime);
        public void Refresh(float dt)
        {
            if(!enabled||!_world||!_camera||!_material)return;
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
                // Camera is already smoothed by FollowCamera.LateUpdate (order 0).
                // Positions remain continuous; live blockers only fade the sprite, never move it.
                float point=_world.Point(_points[i],0).x;
                float sx=.5f+(point-_camera.transform.position.x)/width*Parallax;
                float passage=Mathf.Abs(_world.Robot.transform.position.x-point);
                if(passage>_passageSpan)continue;
                float passageAlpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(_passageSpan*.70f,_passageSpan,passage));
                bool hanging=(i%2)==1;
                int kind=hanging?3:_spec.Id=="water-channels"?1:_spec.Id=="greenhouse-heart"?2:(i%3==1?2:0);
                float aspect=kind==0?.98f:kind==1?.90f:1.1f;
                float h=.60f,w=h*aspect/_camera.aspect;
                Rect rect=new Rect(sx-w*.5f,hanging?.75f:-.35f,w,h);
                Rect visible=Intersection(rect,new Rect(0,0,1,1));
                if(visible.width<=0||visible.height<=0)continue;
                float actorFade=passageAlpha;
                // Clip only the blocked pixels; a small HUD label must not hide the
                // entire lens-close object. Each resulting tile has a soft inward edge.
                BuildTiles(rect,_protected,_tiles,_scratch);
                // Never leave a detached patch over the floor after excluding a station.
                _tiles.RemoveAll(t=>t.xMin>.00001f&&t.xMax<.99999f&&t.yMin>.00001f&&t.yMax<.99999f);
                if(_tiles.Count==0||actorFade<.001f)continue;

                var renderer=_renderers[slot];var mesh=_meshes[slot];slot++;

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
            _colors.Clear();_clipRects.Clear();
            foreach(var tile in _tiles)
            {
                int k=_vertices.Count;
                AddVertex(tile.xMin,tile.yMin,rect,kind,alpha,depth,tile);AddVertex(tile.xMax,tile.yMin,rect,kind,alpha,depth,tile);
                AddVertex(tile.xMax,tile.yMax,rect,kind,alpha,depth,tile);AddVertex(tile.xMin,tile.yMax,rect,kind,alpha,depth,tile);
                _indices.Add(k);_indices.Add(k+1);_indices.Add(k+2);_indices.Add(k);_indices.Add(k+2);_indices.Add(k+3);
            }
            mesh.Clear();mesh.SetVertices(_vertices);mesh.SetUVs(0,_uv);mesh.SetColors(_colors);mesh.SetUVs(1,_clipRects);mesh.SetTriangles(_indices,0);mesh.RecalculateBounds();
        }
        void AddVertex(float x,float y,Rect rect,int kind,float alpha,float depth,Rect tile)
        {
            _vertices.Add(transform.InverseTransformPoint(_camera.ViewportToWorldPoint(new Vector3(x,y,depth))));
            var uv=new Vector2((x-rect.xMin)/rect.width,(y-rect.yMin)/rect.height);
            _uv.Add(new Vector2((kind%2+uv.x)*.5f,(1-kind/2+uv.y)*.5f));_colors.Add(new Color(x,y,1,alpha));_clipRects.Add(new Vector4(tile.xMin,tile.yMin,tile.xMax,tile.yMax));
        }
        void OnDisable(){foreach(var r in _renderers)if(r)r.enabled=false;VisibleCount=VisibleTriangles=WateringVisibleCount=0;VisibleCoverage=WateringCoverage=0;_visibleTiles.Clear();}
        void OnDestroy(){foreach(var mesh in _meshes)if(mesh)Destroy(mesh);if(_material)Destroy(_material);}
    }
}
