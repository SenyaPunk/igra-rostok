using System;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.UI;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace Rostok.Gameplay.Levels
{
    /// <summary>Непрерывный 3D-декор всего маршрута. Неподвижные части объединяются по секциям.</summary>
    public sealed class LevelWorldView : MonoBehaviour
    {
        public GameObject RobotPrefab, SeedPrefab;
        public MenuSign SignPrefab;
        public GameObject[] EnvironmentModels, PlantModels;
        public string[] EnvironmentModelIds, PlantModelIds;
        public Material WaterMaterial;
        public RobotRig Robot;
        public FollowCamera FollowCamera;
        public Camera SceneCamera;
        public SignMenu LevelSigns;

        readonly List<Transform> _anchors = new List<Transform>();
        readonly List<GameObject> _seeds = new List<GameObject>();
        readonly List<Transform> _gates = new List<Transform>();
        readonly List<GameObject> _jets = new List<GameObject>();
        readonly List<Transform> _flowers = new List<Transform>();
        readonly List<Material> _ownedMaterials = new List<Material>();
        readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        Transform _scenery, _mechanics, _water, _finalCrown;
        LevelSpec _spec;
        Material _brass, _sage, _cream, _dark, _mint, _blue, _petal, _glass;
        Material[] _modelPalette;
        readonly Dictionary<Material,Material> _materialRemap=new Dictionary<Material,Material>();
        GameObject _watering;
        LineRenderer _waterStream;
        Vector3 _origin;

        public Vector3 Point(float x, float y) => _origin + new Vector3(x, y, 0f);
        public Transform AnchorTarget(int index) => index >= 0 && index < _anchors.Count ? _anchors[index] : null;

        public void Build(LevelSpec spec, DifficultyProfile profile)
        {
            Clear();
            _spec = spec; _origin = transform.position;
            MakeMaterials();
            _scenery = new GameObject("Непрерывное окружение").transform; _scenery.SetParent(transform, false);
            _mechanics = new GameObject("Механики").transform; _mechanics.SetParent(transform, false);
            if (!Robot && RobotPrefab) Robot = Instantiate(RobotPrefab).GetComponent<RobotRig>();
            if (Robot) Robot.transform.position = Point(0, spec.Route.CenterAt(0));
            if (!FollowCamera && Camera.main) FollowCamera = Camera.main.GetComponent<FollowCamera>();
            if (!SceneCamera && FollowCamera) SceneCamera = FollowCamera.GetComponent<Camera>();
            if (FollowCamera) FollowCamera.Follow(Point(0, spec.Route.CenterAt(0)));

            float length = spec.Route.Length;
            bool channels = spec.Id == "water-channels", heart = spec.Id == "greenhouse-heart";
            // Camera sees roughly 22m. An extra 24m at either end covers its entire frustum.
            const float margin = 24f;
            Box("Пол", new Vector3(length / 2, -.18f, 1), new Vector3(length + margin * 2, .28f, 9), _cream, _scenery);
            Box("Мягкий задний план", new Vector3(length / 2, 5f, 10), new Vector3(length + margin * 2, 20, .2f), heart ? _dark : _sage, _scenery);
            Box("Цоколь", new Vector3(length / 2, .5f, 4.4f), new Vector3(length + margin * 2, 1.2f, .3f), _sage, _scenery);
            Box("Потолочная балка", new Vector3(length / 2, 8.5f, 4), new Vector3(length + margin * 2, .15f, .2f), _brass, _scenery);
            Box("Передний край", new Vector3(length / 2, -.03f, -2.4f), new Vector3(length + margin * 2, .32f, .22f), _dark, _scenery);
            for (float x = -margin; x <= length + margin; x += 8f)
            {
                var section = new GameObject("Секция " + x.ToString("0")).transform; section.SetParent(_scenery, false);
                Model("12-column-tall", false, section, new Vector3(x, 0, 4.1f), 2.15f);
                Model("13-beam-horizontal", false, section, new Vector3(x, 8.1f, 4.1f), 1.5f);
                Model("15-window-wall", false, section, new Vector3(x + 2, 1.3f, 4.5f), 1.3f);
                Model("42-vine-garland", false, section, new Vector3(x + 1.5f, 7.8f, 4), 1.3f);
                if (channels)
                {
                    Model("22-planter-round", true, section, new Vector3(x + 4, 0, 3), .85f);
                    Model("12-fern-rosette", true, section, new Vector3(x + 4, .1f, 3), 1.1f);
                    Model("29-lamp-hanging", false, section, new Vector3(x + 3, 7.4f, 1.6f), 1f);
                }
                else if (heart)
                {
                    Model("11-shrub-flowering", true, section, new Vector3(x + 3.8f, 0, 3.3f), 1.4f);
                    Model("20-hanging-pot-flowers", true, section, new Vector3(x + 2, 7.3f, 2.8f), .85f);
                    Model("24-lavender-cluster", true, section, new Vector3(x + 6, .1f, 3.2f), 1.1f);
                }
                else
                {
                    Model("32-seed-shelf", false, section, new Vector3(x + 3.7f, 0, 3.4f), 1.15f);
                    Model("22-planter-round", true, section, new Vector3(x + 6.4f, 0, 2.6f), .9f);
                    Model("05-lily-cream", true, section, new Vector3(x + 6.4f, .15f, 2.6f), 1.1f);
                }
                // Low, dark silhouettes soften the front edge without covering the flight corridor.
                Model("12-fern-rosette", true, section, new Vector3(x + 5, -.15f, -2.6f), .6f, true);

            }
            Model("14-greenhouse-arch", false, _scenery, new Vector3(-4, 0, 4.1f), 1.8f);
            Model("14-greenhouse-arch", false, _scenery, new Vector3(length + 5, 0, 4.1f), 1.8f);
            Model("21-dock-start", false, _scenery, new Vector3(-.8f, 0, .3f), .85f);
            Model("23-seed-receiver", false, _scenery, new Vector3(spec.FinishX + .8f, spec.FinishY - 1f, .1f), .85f);
            if (heart)
            {
                Model("23-planter-box", true, _scenery, new Vector3(length + .7f, 0, 2.7f), 2f);
                MakeFinalPlant(length + .8f, spec.FinishY);
            }
            if (channels) MakeWater(length, margin);
            // One batch family across the route allows repeated authored colors to merge.
            // StaticBatchingUtility retains each original renderer's bounds for culling.
            BatchSection(_scenery.gameObject);
            RouteLine(spec, profile);
            for (int i = 0; i < spec.Seeds.Count; i++)
            {
                var s = spec.Seeds[i];
                var go = SeedPrefab ? Instantiate(SeedPrefab, Point(s.X, s.Y), Quaternion.identity, _mechanics) : Sphere("Семя", new Vector3(s.X,s.Y,0), Vector3.one * .18f,_mint,_mechanics);
                _seeds.Add(go);
            }
            for (int i = 0; i < spec.Anchors.Count; i++) MakeAnchor(spec.Anchors[i].X, spec.Anchors[i].Y);
            for (int i = 0; i < spec.Sluices.Count; i++) MakeGate(spec.Sluices[i].X, spec.Route.CenterAt(spec.Sluices[i].X), profile.CorridorHalfHeight);
            for (int i = 0; i < spec.Sprinklers.Count; i++)
            {
                var s = spec.Sprinklers[i];
                var holder = new GameObject("Поливалка " + (i + 1)).transform; holder.SetParent(_mechanics, false); holder.localPosition = new Vector3(s.X,0,0);
                Box("Сопло", new Vector3(0,.25f,0), new Vector3(s.Width + .2f,.2f,.45f), _brass,holder);
                var jet = Box("Струя", new Vector3(0,s.JetHeight / 2,0), new Vector3(s.Width,s.JetHeight,.12f), _blue,holder);
                _jets.Add(jet);
            }
            for (int i = 0; i < spec.Flowers.Count; i++)
            {
                var f = spec.Flowers[i]; var root = new GameObject("Цветок " + (i + 1)).transform; root.SetParent(_mechanics, false); root.localPosition = new Vector3(f.X, f.Y, .15f);
                Sphere("Серединка",Vector3.zero,Vector3.one*.32f,_brass,root);
                for(int p=0;p<6;p++) { float a=p*Mathf.PI/3; Sphere("Лепесток", new Vector3(Mathf.Cos(a)*.3f,Mathf.Sin(a)*.3f,0),new Vector3(.38f,.25f,.18f),_petal,root); }
                Box("Стебель",new Vector3(0,-f.Y/2,.25f),new Vector3(.07f,f.Y,.07f),_sage,root);
                _flowers.Add(root);
            }
            foreach (var gust in spec.Gusts) ForceMarker(gust.StartX,gust.EndX,spec.Route.CenterAt(gust.StartX),gust.Strength > 0 ? "↑" : "↓",_cream);
            foreach (var current in spec.Currents) ForceMarker(current.StartX,current.EndX,spec.Route.CenterAt(current.StartX),current.Drift > 0 ? "↑" : "↓",_blue);
            _watering = new GameObject("Струя полива"); _watering.transform.SetParent(_mechanics, false); _waterStream=_watering.AddComponent<LineRenderer>();
            _waterStream.sharedMaterial=_blue; _waterStream.startWidth=.045f; _waterStream.endWidth=.09f; _waterStream.positionCount=2; _watering.SetActive(false);
            if (!LevelSigns && SignPrefab)
            {
                LevelSigns = new GameObject("Таблички уровней").AddComponent<SignMenu>();
                LevelSigns.transform.SetParent(transform, false); LevelSigns.Robot=Robot; LevelSigns.SignPrefab=SignPrefab; LevelSigns.Spacing=1.15f;
                LevelSigns.Top=new GameObject("Top").transform; LevelSigns.Top.SetParent(LevelSigns.transform, false); LevelSigns.Top.position=Point(5.1f,4.9f);
                // No pointer component: the level menu is navigated only by muscle signals.
            }
        }

        public void Sync(LevelSimulation sim, float dt)
        {
            if (_spec == null) return;
            for(int i=0;i<_seeds.Count && i<sim.Flight.Seeds.Count;i++) _seeds[i].SetActive(!sim.Flight.Seeds[i].Collected);
            for(int i=0;i<_gates.Count;i++)
            {
                float target=sim.SluiceOpen[i] ? 1f:0f;
                var gate=_gates[i]; var p=gate.localPosition; p.y=Mathf.Lerp(p.y,target*(_spec.Profile.CorridorHalfHeight*2+.8f),1f-Mathf.Exp(-dt*4)); gate.localPosition=p;
            }
            for(int i=0;i<_jets.Count;i++) _jets[i].SetActive(_spec.Sprinklers[i].IsOn(sim.Time));
            for(int i=0;i<_flowers.Count;i++)
            {
                var flower=_flowers[i]; bool opened=_spec.Flowers[i].IsOpen(sim.Time); float size=sim.FlowerWatered[i] ? 1.2f:opened ? 1f:.5f;
                flower.localScale=Vector3.Lerp(flower.localScale,Vector3.one*size,1f-Mathf.Exp(-dt*6));
            }
            if(_finalCrown)
            {
                float target=.8f+.035f*sim.CurrentCommandIndex;
                _finalCrown.localScale=Vector3.Lerp(_finalCrown.localScale,Vector3.one*target,1f-Mathf.Exp(-dt*3f));
                _finalCrown.localRotation=Quaternion.Euler(0,0,Mathf.Sin(sim.Time*.7f)*2f);
            }
            _watering.SetActive(sim.Mode==LevelMode.Watering);
            if (_watering.activeSelf)
            {
                Vector3 from=Point(sim.Flight.X+.25f,sim.Flight.Y-.1f), to=from+Vector3.right*.9f+Vector3.down*.3f;
                float nearest=2f;
                foreach(var f in _spec.Flowers) { float d=Vector2.Distance(new Vector2(f.X,f.Y),new Vector2(sim.Flight.X,sim.Flight.Y)); if(d<nearest) { nearest=d;to=Point(f.X,f.Y); } }
                _waterStream.SetPosition(0,from);_waterStream.SetPosition(1,to);
            }
        }

        void MakeFinalPlant(float x,float y)
        {
            var root=new GameObject("Сердце оранжереи: большое растение").transform;root.SetParent(_scenery,false);root.localPosition=new Vector3(x,0,1.1f);
            var stem=new GameObject("Живой стебель").AddComponent<LineRenderer>();stem.transform.SetParent(root,false);stem.useWorldSpace=false;stem.sharedMaterial=_sage;stem.startWidth=.16f;stem.endWidth=.09f;stem.positionCount=13;
            for(int i=0;i<13;i++){float h=y*i/12f;stem.SetPosition(i,new Vector3(Mathf.Sin(h*1.1f)*.1f,h,0));}
            for(int i=0;i<5;i++)
            {
                float h=.75f+i*.57f;float side=i%2==0?1:-1;
                var leaf=Sphere("Лист большого растения",new Vector3(side*.3f,h,0),new Vector3(.9f,.24f,.14f),i%2==0?_modelPalette[1]:_modelPalette[2],root);
                leaf.transform.localRotation=Quaternion.Euler(0,0,side*25);
            }
            _finalCrown=new GameObject("Раскрывающийся венчик").transform;_finalCrown.SetParent(_mechanics,false);_finalCrown.localPosition=new Vector3(x,y+.15f,1f);_finalCrown.localScale=Vector3.one*.8f;
            Sphere("Сердцевина",Vector3.zero,new Vector3(.5f,.5f,.28f),_brass,_finalCrown);
            for(int i=0;i<8;i++)
            {
                float a=i*Mathf.PI/4;
                var petal=Sphere("Лепесток сердца",new Vector3(Mathf.Cos(a)*.53f,Mathf.Sin(a)*.53f,.04f),new Vector3(.72f,.36f,.16f),i%2==0?_petal:_cream,_finalCrown);
                petal.transform.localRotation=Quaternion.Euler(0,0,a*Mathf.Rad2Deg);
            }
            CombinePlantCrown(_finalCrown);
        }
        void CombinePlantCrown(Transform crown)
        {
            var groups=new Dictionary<Material,List<CombineInstance>>();var parts=new List<GameObject>();
            foreach(var filter in crown.GetComponentsInChildren<MeshFilter>())
            {
                var renderer=filter.GetComponent<MeshRenderer>();if(!renderer || !filter.sharedMesh)continue;
                if(!groups.TryGetValue(renderer.sharedMaterial,out var group)){group=new List<CombineInstance>();groups.Add(renderer.sharedMaterial,group);}
                group.Add(new CombineInstance{mesh=filter.sharedMesh,transform=crown.worldToLocalMatrix*filter.transform.localToWorldMatrix});parts.Add(filter.gameObject);
            }
            foreach(var group in groups)
            {
                var mesh=new Mesh{name="Венчик: объединённые лепестки"};mesh.CombineMeshes(group.Value.ToArray(),true,true);_ownedMeshes.Add(mesh);
                var go=new GameObject("Цветок сердца");go.transform.SetParent(crown,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=group.Key;renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            foreach(var part in parts)Destroy(part);
        }
        void MakeAnchor(float x,float y)
        {
            var root=new GameObject("Латунный крюк").transform; root.SetParent(_mechanics,false);root.localPosition=new Vector3(x,y,.05f);
            Box("Подвес",new Vector3(0,.7f,.15f),new Vector3(.06f,1.1f,.06f),_brass,root);
            // Open U-shaped hook: a claw can visibly meet its lower lip.
            var line=new GameObject("Крюк").AddComponent<LineRenderer>();line.transform.SetParent(root,false);line.useWorldSpace=false;line.sharedMaterial=_brass;line.startWidth=line.endWidth=.075f;line.positionCount=14;
            for(int j=0;j<14;j++) { float a=Mathf.Lerp(40,300,j/13f)*Mathf.Deg2Rad;line.SetPosition(j,new Vector3(Mathf.Cos(a)*.22f,Mathf.Sin(a)*.22f,0)); }
            var target=new GameObject("Захват клешни").transform;target.SetParent(root,false);target.localPosition=new Vector3(-.16f,-.13f,-.1f);_anchors.Add(target);
        }
        void MakeGate(float x,float y,float halfHeight)
        {
            var root=new GameObject("Шлюз").transform;root.SetParent(_mechanics,false);root.localPosition=new Vector3(x,y,0);
            Box("Левая стойка",new Vector3(-.17f,0,.45f),new Vector3(.12f,halfHeight*2+.6f,.2f),_brass,root);
            Box("Верх",new Vector3(0,halfHeight+.3f,.1f),new Vector3(.45f,.15f,.7f),_brass,root);
            var moving=new GameObject("Створка").transform;moving.SetParent(root,false);
            Box("Створка стекло",new Vector3(0,0,0),new Vector3(.1f,halfHeight*2,.45f),_blue,moving);
            for(float h=-halfHeight;h<halfHeight;h+=.38f) Box("Латунная планка",new Vector3(-.04f,h,-.24f),new Vector3(.13f,.07f,.12f),_brass,moving);
            _gates.Add(moving);
        }
        void ForceMarker(float from,float to,float y,string arrow,Material material)
        {
            // Thin parallel ribbons show the extent and direction without obscuring the robot.
            for(int i=0;i<3;i++)
            {
                var l=new GameObject("Линия потока").AddComponent<LineRenderer>();l.transform.SetParent(_mechanics,false);l.sharedMaterial=material;l.startWidth=l.endWidth=.025f;l.positionCount=9;
                for(int j=0;j<9;j++) { float x=Mathf.Lerp(from,to,j/8f);l.SetPosition(j,Point(x,y+(i-1)*.45f+Mathf.Sin(j*.9f)*.16f)+Vector3.forward*.5f); }
            }
        }
        void MakeWater(float length,float margin)
        {
            var material=WaterMaterial ? WaterMaterial:_blue;
            _water=Box("Вода каналов",new Vector3(length/2,.03f,.6f),new Vector3(length+margin*2,.035f,3.4f),material,_scenery).transform;
            Box("Берег канала",new Vector3(length/2,.04f,2.4f),new Vector3(length+margin*2,.18f,.2f),_cream,_scenery);
        }
        void RouteLine(LevelSpec spec,DifficultyProfile profile)
        {
            int count=Mathf.CeilToInt(spec.Route.Length/.5f)+1;
            foreach(int direction in new[]{-1,1})
            {
                var edge=new GameObject(direction>0?"Верх коридора":"Низ коридора").AddComponent<LineRenderer>();edge.transform.SetParent(_mechanics,false);edge.sharedMaterial=_mint;edge.startWidth=edge.endWidth=.022f;edge.positionCount=count;
                for(int i=0;i<count;i++) {float x=Mathf.Min(spec.Route.Length,i*.5f);edge.SetPosition(i,Point(x,spec.Route.CenterAt(x)+profile.CorridorHalfHeight*direction)+Vector3.forward*.3f);}
            }
            // A single mesh of tiny discs keeps the whole guide route to one draw call.
            var vertices=new List<Vector3>();var triangles=new List<int>();
            for(float x=.8f;x<spec.Route.Length;x+=.8f)
            {
                int k=vertices.Count;var c=new Vector3(x,spec.Route.CenterAt(x),.5f);float r=.025f;
                vertices.Add(c+new Vector3(-r,-r,0));vertices.Add(c+new Vector3(r,-r,0));vertices.Add(c+new Vector3(r,r,0));vertices.Add(c+new Vector3(-r,r,0));
                triangles.AddRange(new[]{k,k+2,k+1,k,k+3,k+2});
            }
            var mesh=new Mesh{name="Точки маршрута"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();_ownedMeshes.Add(mesh);
            var go=new GameObject("Точки маршрута");go.transform.SetParent(_mechanics,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=_mint;
        }
        void MakeMaterials()
        {
            _brass=Mat("Латунь",new Color(.63f,.43f,.17f),.65f,.55f);_sage=Mat("Шалфей",new Color(.28f,.43f,.33f));
            _cream=Mat("Камень",new Color(.67f,.64f,.49f));_dark=Mat("Тень листьев",new Color(.12f,.23f,.19f));
            _mint=Mat("Путь",new Color(.65f,.86f,.7f));_blue=Mat("Вода",new Color(.22f,.62f,.7f),.2f,.85f);
            _petal=Mat("Цветы",new Color(.9f,.62f,.56f));_glass=Mat("Стекло",new Color(.62f,.75f,.65f));
            var colors=new[]{new Color(.08f,.22f,.14f),new Color(.25f,.43f,.3f),new Color(.45f,.65f,.42f),new Color(.65f,.77f,.45f),new Color(.63f,.43f,.17f),new Color(.83f,.65f,.28f),new Color(.8f,.78f,.59f),new Color(.96f,.93f,.76f),new Color(.43f,.31f,.16f),new Color(.57f,.27f,.18f),new Color(.25f,.18f,.12f),new Color(.96f,.95f,.86f),new Color(.9f,.62f,.56f),new Color(.63f,.51f,.7f),new Color(.22f,.62f,.7f),new Color(.62f,.75f,.65f)};
            _modelPalette=new Material[colors.Length];for(int i=0;i<colors.Length;i++)_modelPalette[i]=Mat("Палитра окружения "+i,colors[i],i==4 || i==5?.55f:0,.4f);
            _materialRemap.Clear();
        }
        Material Mat(string title,Color color,float metallic=0,float smooth=.35f)
        {
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=title};material.color=color;material.SetFloat("_Metallic",metallic);material.SetFloat("_Smoothness",smooth);material.enableInstancing=true;_ownedMaterials.Add(material);return material;
        }
        GameObject Model(string name,bool plant,Transform parent,Vector3 position,float scale,bool foreground=false)
        {
            var models=plant?PlantModels:EnvironmentModels;var ids=plant?PlantModelIds:EnvironmentModelIds;GameObject prefab=null;
            if(models!=null)for(int i=0;i<models.Length;i++)if(models[i] && ((ids!=null && i<ids.Length && ids[i]==name) || models[i].name==name)){prefab=models[i];break;}
            if(!prefab)return null;
            var go=Instantiate(prefab,parent);go.name=name;go.transform.localPosition=position;go.transform.localScale=Vector3.one*scale;
            foreach(var r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode=ShadowCastingMode.Off;
                var materials=r.sharedMaterials;for(int i=0;i<materials.Length;i++)materials[i]=foreground?_dark:PaletteMaterial(materials[i]);r.sharedMaterials=materials;
            }
            return go;
        }
        Material PaletteMaterial(Material source)
        {
            if(!source)return _cream;if(_materialRemap.TryGetValue(source,out var mapped))return mapped;
            Color color=source.HasProperty("baseColorFactor")?source.GetColor("baseColorFactor"):source.HasProperty("_BaseColor")?source.GetColor("_BaseColor"):source.HasProperty("_Color")?source.GetColor("_Color"):Color.white;
            int best=0;float distance=float.PositiveInfinity;
            for(int i=0;i<_modelPalette.Length;i++)
            {
                var target=_modelPalette[i].color;float d=(color.r-target.r)*(color.r-target.r)+(color.g-target.g)*(color.g-target.g)+(color.b-target.b)*(color.b-target.b);
                if(d<distance){distance=d;best=i;}
            }
            mapped=_modelPalette[best];_materialRemap.Add(source,mapped);return mapped;
        }
        GameObject Box(string title,Vector3 p,Vector3 scale,Material material,Transform parent) => Shape(PrimitiveType.Cube,title,p,scale,material,parent);
        GameObject Sphere(string title,Vector3 p,Vector3 scale,Material material,Transform parent) => Shape(PrimitiveType.Sphere,title,p,scale,material,parent);
        GameObject Shape(PrimitiveType type,string title,Vector3 p,Vector3 scale,Material material,Transform parent)
        {
            var go=GameObject.CreatePrimitive(type);go.name=title;go.transform.SetParent(parent,false);go.transform.localPosition=p;go.transform.localScale=scale;
            var collider=go.GetComponent<Collider>();if(collider)Destroy(collider);var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;return go;
        }
        void BatchSection(GameObject section)
        {
            foreach(var t in section.GetComponentsInChildren<Transform>()) t.gameObject.isStatic=true;
            try
            {
                StaticBatchingUtility.Combine(section);
                int total=0,batched=0;foreach(var renderer in section.GetComponentsInChildren<Renderer>()){total++;if(renderer.isPartOfStaticBatch)batched++;}
                Debug.Log("[LevelWorld] Static batching: "+batched+"/"+total+" renderers, shared palette="+(_modelPalette?.Length??0));
            }
            catch(Exception e){Debug.LogWarning("[LevelWorld] Static batch unavailable: "+e.Message);}
        }
        void Clear()
        {
            if(_scenery)Destroy(_scenery.gameObject);if(_mechanics)Destroy(_mechanics.gameObject);
            _anchors.Clear();_seeds.Clear();_gates.Clear();_jets.Clear();_flowers.Clear();
            foreach(var m in _ownedMaterials)if(m)Destroy(m);_ownedMaterials.Clear();foreach(var mesh in _ownedMeshes)if(mesh)Destroy(mesh);_ownedMeshes.Clear();
        }
        void OnDestroy(){foreach(var m in _ownedMaterials)if(m)Destroy(m);foreach(var mesh in _ownedMeshes)if(mesh)Destroy(mesh);}
    }

#if UNITY_EDITOR
    /// <summary>Builds only the new Level scene; existing scenes and shared generated art are untouched.</summary>
    public static class LevelSceneBuilder
    {
        const string Root="Assets/Rostok/";
        [MenuItem("Rostok/Levels/Build level scene")]
        public static void BuildLevel()
        {
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=new GameObject("Камера уровня").AddComponent<Camera>();camera.tag="MainCamera";camera.clearFlags=CameraClearFlags.SolidColor;camera.fieldOfView=35;camera.nearClipPlane=.1f;camera.farClipPlane=65;camera.backgroundColor=new Color(.48f,.62f,.5f);camera.allowHDR=true;camera.allowMSAA=true;
            camera.gameObject.AddComponent<AudioListener>();
            var urpType=Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if(urpType!=null){var data=camera.gameObject.AddComponent(urpType);urpType.GetProperty("renderPostProcessing")?.SetValue(data,true);}
            var follow=camera.gameObject.AddComponent<FollowCamera>();follow.Offset=new Vector3(3.2f,.25f,-14f);follow.BaseY=3.8f;follow.VerticalFollow=.12f;camera.transform.position=new Vector3(3.2f,4.05f,-14f);
            var sun=new GameObject("Тёплый свет").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.8f;sun.color=new Color(1,.93f,.8f);sun.transform.rotation=Quaternion.Euler(35,-30,0);sun.shadows=LightShadows.Soft;RenderSettings.sun=sun;
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.7f,.82f,.72f);RenderSettings.ambientEquatorColor=new Color(.55f,.65f,.49f);RenderSettings.ambientGroundColor=new Color(.2f,.3f,.22f);RenderSettings.fog=false;
            var volumeType=Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
            if(volumeType!=null){var volume=new GameObject("Оранжерея: постобработка").AddComponent(volumeType);volumeType.GetProperty("isGlobal")?.SetValue(volume,true);var profile=AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(Root+"Art/Generated/GreenhouseVolume.asset");volumeType.GetField("sharedProfile")?.SetValue(volume,profile);}
            var go=new GameObject("Уровень");go.AddComponent<UiRoot>();var controller=go.AddComponent<LevelController>();var world=go.AddComponent<LevelWorldView>();controller.World=world;world.SceneCamera=camera;world.FollowCamera=follow;
            world.RobotPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Robot.prefab");world.SeedPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Seed.prefab");world.SignPrefab=AssetDatabase.LoadAssetAtPath<MenuSign>(Root+"Prefabs/MenuSign.prefab");
            world.EnvironmentModels=LoadModels("Environment");world.PlantModels=LoadModels("Plants");
            world.EnvironmentModelIds=Array.ConvertAll(world.EnvironmentModels,m=>System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(m)));
            world.PlantModelIds=Array.ConvertAll(world.PlantModels,m=>System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(m)));
            const string materialPath=Root+"Art/Levels/CanalWater.mat";
            var water=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            var shader=Shader.Find("Rostok/CanalWater");
            if(!water && shader){water=new Material(shader);AssetDatabase.CreateAsset(water,materialPath);}world.WaterMaterial=water;
            EditorSceneManager.SaveScene(scene,Root+"Scenes/Level.unity");
            var scenes=new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);if(!scenes.Exists(s=>s.path==Root+"Scenes/Level.unity"))scenes.Add(new EditorBuildSettingsScene(Root+"Scenes/Level.unity",true));EditorBuildSettings.scenes=scenes.ToArray();
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.StandaloneLinux64,true);PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.Android,true);
            AssetDatabase.SaveAssets();ValidateLevel();Debug.Log("[RostokLevels] Built Level scene with imported environment references.");
        }
        [Serializable] sealed class SceneAudit
        {
            public int missingScripts,missingMaterials,environmentModels,plantModels,modelRenderers;
            public int coverageMarginMeters=24,staticPaletteMaterials=16;
            public string routeCoverage="Floor and backdrop cover -24 to route.Length+24; runtime sections every8m, shared static batch family, per-renderer culling; roof at8.5m.";
            public string[] dependencies;
        }
        public static void ValidateLevel()
        {
            var world=UnityEngine.Object.FindFirstObjectByType<LevelWorldView>();
            if(!world || !world.RobotPrefab || !world.SeedPrefab || !world.SignPrefab)throw new Exception("Level scene is missing required prefab references.");
            int missing=0, materials=0;
            foreach(var root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                missing+=GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                foreach(var r in t.GetComponents<Renderer>())foreach(var material in r.sharedMaterials)if(!material || !material.shader || material.shader.name=="Hidden/InternalErrorShader")materials++;
            }
            int modelRenderers=0;
            foreach(var model in new List<GameObject>(world.EnvironmentModels)){foreach(var r in model.GetComponentsInChildren<Renderer>(true)){modelRenderers++;foreach(var material in r.sharedMaterials)if(!material || !material.shader || material.shader.name=="Hidden/InternalErrorShader")materials++;}}
            foreach(var model in world.PlantModels){foreach(var r in model.GetComponentsInChildren<Renderer>(true)){modelRenderers++;foreach(var material in r.sharedMaterials)if(!material || !material.shader || material.shader.name=="Hidden/InternalErrorShader")materials++;}}
            if(missing>0 || materials>0)throw new Exception("Level scene validation: missing scripts="+missing+", materials="+materials);
            var path="Builds/levels-scene-audit.json";System.IO.Directory.CreateDirectory("Builds");
            var audit=new SceneAudit{missingScripts=missing,missingMaterials=materials,environmentModels=world.EnvironmentModels.Length,plantModels=world.PlantModels.Length,modelRenderers=modelRenderers,dependencies=AssetDatabase.GetDependencies(Root+"Scenes/Level.unity")};
            string json=JsonUtility.ToJson(audit,true);
            System.IO.File.WriteAllText(path,json);Debug.Log("[RostokLevels] Scene audit saved: "+path);
        }
        static GameObject[] LoadModels(string folder)
        {
            var result=new List<GameObject>();foreach(var guid in AssetDatabase.FindAssets("",new[]{Root+"Art/Models/"+folder})) {var path=AssetDatabase.GUIDToAssetPath(guid);if(!path.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))continue;var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(model)result.Add(model);}return result.ToArray();
        }
        public static void BuildCapturePlayer()
        {
            BuildLevel();
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-rostokLevelsBuild");string target=i>=0 && i+1<args.Length?args[i+1]:"/tmp/rostok-levels-build/RostokLevels";
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{Root+"Scenes/Level.unity"},locationPathName=target,target=BuildTarget.StandaloneLinux64,options=BuildOptions.Development});
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new Exception("Level capture build failed: "+report.summary.result);
            Debug.Log("[RostokLevels] Capture player: "+target);
        }
    }
#endif
}
