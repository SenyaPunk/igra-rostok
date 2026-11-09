using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay
{
    /// <summary>One route presentation for lessons and levels: permanent trail, local walls, touch flash.</summary>
    public sealed class CorridorView : MonoBehaviour
    {
        // Retained so existing scenes and level builders keep their serialized references.
        public GameObject DotPrefab;
        public LineRenderer TopEdge, BottomEdge, TopGlow, BottomGlow;
        public MeshFilter Fill;
        public float DotSpacing = .45f;
        public float Depth;
        public System.Func<float,float> HalfHeightAt;
        public float HighlightX=float.PositiveInfinity;
        readonly System.Collections.Generic.List<LineRenderer> _turnArrows=new System.Collections.Generic.List<LineRenderer>();

        const int Bands = 7; // fill, two glows, two edges, trail glow, dashed trail
        Mesh _ribbon;
        Material _material;
        FlightRoute _route;
        DifficultyLevel _mode;
        bool _always, _shown, _outside;
        float _halfHeight, _speed, _x, _y, _touchX, _touchTime;
        bool _touchTop;
        Vector3 _origin;
        float[] _samples;
        Color[] _colors;
        CorridorAlpha[] _alphas;
        static readonly Color Mint = new Color(.44f, .83f, .69f);
        static readonly Color Amber = new Color(1f, .57f, .12f);

        public float LocalEdgeAlpha => CorridorReveal.EdgeTarget(_route, _x, _x, _y,
            _halfHeight - FlightModel.RobotRadius, _speed, _mode, _always);
        public float TouchSecondsRemaining => _touchTime;

        public void Hide()
        {
            foreach(var arrow in _turnArrows)if(arrow)arrow.enabled=false;
            _shown = false;
            if (TopEdge) TopEdge.enabled = false;
            if (BottomEdge) BottomEdge.enabled = false;
            if (TopGlow) TopGlow.enabled = false;
            if (BottomGlow) BottomGlow.enabled = false;
            if (Fill) Fill.gameObject.SetActive(false);
        }

        public void Show(FlightRoute route, float halfHeight, Vector3 origin)
        {
            var settings = RostokApp.Instance.Settings;
            Show(route, halfHeight, origin, settings.Difficulty, settings.Accessibility.ShowCorridor);
        }

        public void Show(FlightRoute route, float halfHeight, Vector3 origin, DifficultyLevel mode,
            bool alwaysVisible = false, bool firstDelivery = false, float forwardSpeed = 0f)
        {
            _mode = mode; _speed = forwardSpeed > 0f ? forwardSpeed : DifficultyProfile.For(mode).ForwardSpeed;
            _always = alwaysVisible || firstDelivery;
            _x = 0; _y = route.CenterAt(0); _touchTime = 0; _outside = false;
            Draw(route, halfHeight, origin);
        }

        public void ShowPreview(FlightRoute route, float halfHeight, Vector3 origin)
        {
            if (_shown && ReferenceEquals(_route, route) && Mathf.Abs(_halfHeight - halfHeight) < .0001f && _origin == origin && _always) return;
            _mode = DifficultyLevel.Gentle; _speed = 1.4f; _always = true;
            _x = 0; _y = route.CenterAt(0);
            Draw(route, halfHeight, origin);
        }

        void Draw(FlightRoute route, float halfHeight, Vector3 origin)
        {
            Hide(); _route = route; _halfHeight = halfHeight; _origin = origin;
            if (!Fill || !TopEdge) return;
            if (!_material)
            {
                _material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "Corridor vertex tint" };
                _material.SetColor("_BaseColor",Color.white);_material.SetFloat("_Surface",1);_material.SetFloat("_Blend",0);
                _material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);_material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                _material.SetInt("_ZWrite",0);_material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");_material.renderQueue=3001;
                _material.SetInt("_Cull", (int)CullMode.Off);
                var renderer = Fill.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            }
            int steps = Mathf.Max(2, Mathf.CeilToInt(route.Length / .18f));
            int count = steps + 1;
            _samples = new float[count]; _alphas = new CorridorAlpha[count];
            var vertices = new Vector3[count * 2 * Bands];
            _colors = new Color[vertices.Length];
            var triangles = new System.Collections.Generic.List<int>(steps * 6 * Bands);
            for (int band = 0; band < Bands; band++)
            {
                float offset = band == 1 || band == 3 ? halfHeight : band == 2 || band == 4 ? -halfHeight : 0;
                float width = band == 0 ? halfHeight * 2 : band <= 2 ? .065f : band <= 4 ? .025f : band == 5 ? .13f : .045f;
                float z = band == 0 ? .06f : band <= 2 ? .03f : band >= 5 ? -.015f : 0;
                for (int i = 0; i < count; i++)
                {
                    float x = route.Length * i / steps;
                    _samples[i] = x;
                    float localHalf=HalfHeightAt?.Invoke(x)??halfHeight;
                    float localOffset=band==1||band==3?localHalf:band==2||band==4?-localHalf:0f;
                    float localWidth=band==0?localHalf*2:width;
                    var center = origin + new Vector3(x, route.CenterAt(x) + localOffset, Depth + z);
                    int v = (band * count + i) * 2;
                    vertices[v] = Fill.transform.InverseTransformPoint(center + Vector3.up * localWidth * .5f);
                    vertices[v + 1] = Fill.transform.InverseTransformPoint(center - Vector3.up * localWidth * .5f);
                    if (i == steps || (band >= 5 && i % 3 == 2)) continue;
                    triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 1);
                    triangles.Add(v + 2); triangles.Add(v + 3); triangles.Add(v + 1);
                }
            }
            for (int i = 0; i < count; i++) _alphas[i] = new CorridorAlpha(TargetAt(_samples[i]));
            if (!_ribbon) { _ribbon = new Mesh { name = "Flight corridor and pollen trail" }; _ribbon.MarkDynamic(); }
            _ribbon.Clear(); _ribbon.vertices = vertices; _ribbon.SetTriangles(triangles, 0); _ribbon.RecalculateBounds();
            Fill.sharedMesh = _ribbon; Fill.gameObject.SetActive(true); _shown = true;
            BuildTurnArrows();
            UpdateFlight(_x, _y, 0);
        }

        float TargetAt(float x) => CorridorReveal.EdgeTarget(_route, x, _x, _y,
            _halfHeight - FlightModel.RobotRadius, _speed, _mode, _always);

        /// <summary>Coordinates are route-local. Call once per simulation step; dt=0 preserves a paused flash.</summary>
        public void UpdateFlight(float x, float y, float dt)
        {
            _x = x; _y = y;
            if (!_shown) return;
            _touchTime = Mathf.Max(0, _touchTime - dt);
            foreach(var arrow in _turnArrows)if(arrow){float dx=arrow.transform.position.x-_origin.x-x;arrow.enabled=dx>=-.3f&&dx<=_speed*2f;}
            int count = _samples.Length;
            for (int i = 0; i < count; i++)
            {
                float sx = _samples[i];
                float edge = _alphas[i].Step(TargetAt(sx), dt);
                if(HighlightX-_x<=_speed*4f && Mathf.Abs(sx-HighlightX)<1.8f)edge=Mathf.Max(edge,.8f);
                float flash = _touchTime > 0 ? 1f - CorridorReveal.SmoothStep(.45f, 1.4f, Mathf.Abs(sx - _touchX)) : 0;
                // Flash lasts 0.4 s, with a short fade on release.
                flash *= Mathf.Min(1, _touchTime / .08f);
                for (int band = 0; band < Bands; band++)
                {
                    float touch = band == 0 || (band == 1 || band == 3 ? _touchTop : !_touchTop) ? flash : 0;
                    float alpha = Mathf.Max(edge, touch * .8f);
                    if (band == 0) alpha *= .13f;
                    else if (band <= 2) alpha *= .65f;
                    else if (band >= 5) alpha = CorridorReveal.TrailAlpha(sx, _x, _speed, _mode) * (band == 5 ? .22f : 1f);
                    var color = band <= 2 && band>0 ? Color.Lerp(new Color(.06f,.20f,.17f),Amber,touch) : band>=3 && band<=4 ? Color.Lerp(new Color(.91f,.98f,.79f),Amber,touch) : Mint;
                    color.a = alpha;
                    int v = (band * count + i) * 2;
                    _colors[v] = _colors[v + 1] = color;
                }
            }
            _ribbon.colors = _colors;
        }

        void BuildTurnArrows() {
            foreach(var old in _turnArrows)if(old)Destroy(old.gameObject);_turnArrows.Clear();
            var points=_route.Points;
            for(int i=1;i<points.Count;i++) {
                var a=points[i-1];var b=points[i];if(Mathf.Abs(b.y-a.y)<.3f)continue;
                float x=a.x+.35f,y=_route.CenterAt(x),direction=Mathf.Sign(b.y-a.y);
                foreach(float side in new[]{-1f,1f}) {
                    var go=new GameObject("Стрелка поворота");go.transform.SetParent(transform,false);go.transform.position=_origin+new Vector3(x,y+side*_halfHeight,Depth-.04f);
                    var line=go.AddComponent<LineRenderer>();line.sharedMaterial=_material;line.useWorldSpace=false;line.positionCount=3;line.widthMultiplier=.055f;
                    line.startColor=line.endColor=new Color(.93f,.94f,.73f,.9f);
                    line.SetPosition(0,new Vector3(-.20f,-direction*.12f,0));line.SetPosition(1,new Vector3(.12f,direction*.15f,0));line.SetPosition(2,new Vector3(-.20f,direction*.28f,0));
                    _turnArrows.Add(line);
                }
            }
        }

        public void NotifyTouch(float x, float y)
        {
            _touchX = x; _touchTop = y >= _route.CenterAt(x); _touchTime = .4f;
        }

        // Compatibility for level clients; a contact onset flashes once, not for the entire blocked period.
        public void SetOutside(bool outside)
        {
            if (outside && !_outside && _route != null) NotifyTouch(_x, _y);
            _outside = outside;
        }

        void OnDestroy()
        {
            if (_ribbon) Destroy(_ribbon);
            if (_material) Destroy(_material);
        }
    }
}
