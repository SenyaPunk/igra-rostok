using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        public Texture2D SeedsBackdrop, WaterBackdrop, HeartBackdrop;
        Transform _paintedBackdrop, _routeArt, _contactShadow;
        public CorridorView Corridor { get; private set; }
        Material _contactShadowMaterial;
        public void SetRouteVisible(bool visible) { if (_routeArt) _routeArt.gameObject.SetActive(visible); }
        VolumeProfile _roomProfile;
        readonly Dictionary<Material, Material> _quietMaterials = new Dictionary<Material, Material>();
        Material SceneTransparent(string name, Color color)
        {
            var m = new Material(TransparentTemplate) { name = name };
            m.SetColor("_BaseColor", color); m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0); m.SetInt("_Cull", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
            _ownedMaterials.Add(m); return m;
        }

        void ClearSceneArt()
        {
            if(!_roomProfile)return;
            foreach(var component in _roomProfile.components)if(component)Destroy(component);
            Destroy(_roomProfile);_roomProfile=null;
        }

        void MakeSceneArt(bool channels, bool heart)
        {
            var backdrop = channels ? WaterBackdrop : heart ? HeartBackdrop : SeedsBackdrop;
            if (!backdrop) backdrop = PaintedBackground;
            var distantShader=Shader.Find("Rostok/DistantBackdrop");
            var material = distantShader ? new Material(distantShader) : new Material(BackgroundTemplate);
            material.name="Нарисованная оранжерея: только дальний план";
            if (material.HasProperty("_FocusGrade")) material.SetVector("_FocusGrade", new Vector4(.25f, .83f, 1f, 0f));
            material.SetTexture("_BaseMap", backdrop); if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor", Color.white); _ownedMaterials.Add(material);
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(go.GetComponent<Collider>());
            go.name = "Живописные арки и сад"; go.transform.SetParent(_mechanics, false);
            go.transform.localPosition = new Vector3(10,7,29); go.transform.localScale = new Vector3(90,50.6f,1);
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
            _paintedBackdrop = go.transform;
            // Only the painted garden (z=29) is softened by its own shader.
            // No translucent layer is placed in front of architecture or gameplay.
            var volume = new GameObject("Цвет комнаты").AddComponent<Volume>(); volume.transform.SetParent(_mechanics,false);
            volume.isGlobal=true; volume.priority=10; _roomProfile=ScriptableObject.CreateInstance<VolumeProfile>(); volume.sharedProfile=_roomProfile;
            var adjust=_roomProfile.Add<ColorAdjustments>(true); adjust.postExposure.Override(channels ? -.38f : -.08f);
            adjust.colorFilter.Override(channels ? new Color(.97f,.99f,1f) : heart ? new Color(1,.97f,.92f) : new Color(1,.99f,.96f));
            adjust.contrast.Override(channels ? 3f : 5f); adjust.saturation.Override(8f);
            if(RenderSettings.sun)
            {
                RenderSettings.sun.intensity=channels ? 1.85f : heart ? 2.05f : 2.1f;
                RenderSettings.sun.color=channels?new Color(.75f,.89f,1):heart?new Color(1,.91f,.76f):new Color(1,.98f,.96f);
                RenderSettings.sun.transform.rotation=Quaternion.Euler(heart ? 24f : 38f, heart ? -58f : -32f, 0);
            }
            RenderSettings.ambientSkyColor=channels?new Color(.65f,.8f,.9f):heart?new Color(.82f,.79f,.7f):new Color(.78f,.84f,.78f);
            RenderSettings.ambientEquatorColor=channels?new Color(.53f,.7f,.77f):heart?new Color(.76f,.72f,.6f):new Color(.74f,.76f,.7f);
            RenderSettings.ambientGroundColor=new Color(.3f,.4f,.29f);
        }

        void QuietBackground()
        {
            if (!_scenery) return;
            // Scenery and mechanics can share the same source palette. Replace only the
            // scenery's references, before batching, rather than modifying shared colours.
            foreach (var renderer in _scenery.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (!source) continue;
                    if (!_quietMaterials.TryGetValue(source, out var quiet))
                    {
                        quiet = new Material(source) { name = "Мягкий фон / " + source.name };
                        foreach (string property in new[] { "_BaseColor", "baseColorFactor", "_Color" })
                            if (source.HasProperty(property)) quiet.SetColor(property, RoomColorFocus.Background(source.GetColor(property)));
                        if (source.HasProperty("_EmissionColor")) quiet.SetColor("_EmissionColor", source.GetColor("_EmissionColor") * .55f);
                        if (source.HasProperty("_Smoothness")) quiet.SetFloat("_Smoothness", Mathf.Min(.26f, source.GetFloat("_Smoothness")));
                        _ownedMaterials.Add(quiet);
                        _quietMaterials.Add(source, quiet);
                        _quietMaterials.Add(quiet, quiet);
                    }
                    materials[i] = quiet;
                }
                renderer.sharedMaterials = materials;
            }
        }

        void MakeRouteArt(LevelSpec spec, DifficultyProfile profile)
        {
            _routeArt = new GameObject("Лётный коридор").transform;
            _routeArt.SetParent(_mechanics, false);
            Corridor = _routeArt.gameObject.AddComponent<CorridorView>();
            Corridor.Depth = .25f;
            Corridor.HalfHeightAt=spec.CorridorHalfHeightAt;
            // CorridorView owns geometry and vertex colours; this disabled renderer supplies its material template.
            var edge = new GameObject("Материал коридора").AddComponent<LineRenderer>();
            edge.transform.SetParent(_routeArt, false);
            edge.sharedMaterial = SceneTransparent("Коридор", Color.white);
            edge.enabled = false;
            Corridor.TopEdge = edge;
            var fill = new GameObject("Коридор и тропа", typeof(MeshFilter), typeof(MeshRenderer));
            fill.transform.SetParent(_routeArt, false);
            Corridor.Fill = fill.GetComponent<MeshFilter>();
            Corridor.Show(spec.Route, profile.CorridorHalfHeight, _origin, spec.Difficulty,
                Rostok.Runtime.RostokApp.Instance.Settings.Accessibility.ShowCorridor, forwardSpeed: profile.ForwardSpeed);
        }

        public void UpdateCorridor(LevelSimulation simulation, float dt)
            => Corridor?.UpdateFlight(simulation.Flight.X, simulation.Flight.Y, dt);

        public void NotifyCorridorTouch(float x, float y) => Corridor?.NotifyTouch(x, y);

        void MakeRobotContactShadow()
        {
            if(Robot)foreach(var robotRenderer in Robot.GetComponentsInChildren<Renderer>(true))robotRenderer.shadowCastingMode=ShadowCastingMode.Off;
            const int segments=32;var vertices=new Vector3[segments+1];var colors=new Color[segments+1];var triangles=new int[segments*3];
            colors[0]=Color.white;
            for(int i=0;i<segments;i++)
            {
                float a=i*Mathf.PI*2/segments;vertices[i+1]=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));colors[i+1]=new Color(1,1,1,0);
                triangles[i*3]=0;triangles[i*3+1]=i+1;triangles[i*3+2]=(i+1)%segments+1;
            }
            var mesh=new Mesh{name="Мягкая контактная тень"};mesh.vertices=vertices;mesh.colors=colors;mesh.triangles=triangles;mesh.RecalculateNormals();_ownedMeshes.Add(mesh);
            _contactShadowMaterial=SceneTransparent("Контактная тень Ростка",new Color(.07f,.16f,.11f,.3f));
            var go=new GameObject("Тень непосредственно под Ростком");go.transform.SetParent(_mechanics,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=_contactShadowMaterial;renderer.shadowCastingMode=ShadowCastingMode.Off;_contactShadow=go.transform;
            go.SetActive(false);
        }

        void SyncSceneArt(LevelSimulation sim)
        {
            float x=SceneCamera ? SceneCamera.transform.position.x-transform.position.x+9 : sim.Flight.X+9;
            if(_paintedBackdrop){var p=_paintedBackdrop.localPosition;p.x=x;_paintedBackdrop.localPosition=p;}
            UpdateCorridor(sim, 0f);
            if(_contactShadow)
            {
                float low=Mathf.Clamp01((2.2f-sim.Flight.Y)/1.6f);_contactShadow.gameObject.SetActive(low>0);
                _contactShadow.localPosition=new Vector3(sim.Flight.X,.02f,0);_contactShadow.localScale=new Vector3(.65f+(1-low)*.3f,1,.38f+(1-low)*.2f);
                _contactShadowMaterial.SetColor("_BaseColor",new Color(.07f,.16f,.11f,.3f*low));
            }
        }

        // Merge opaque architecture in 16m sections. Culling remains local and each visible
        // section costs one draw per palette colour, independent of the number of window parts.
        void MergeSceneMeshes(GameObject section)
        {
            var groups=new Dictionary<int,Dictionary<Material,List<CombineInstance>>>();
            var sources=new List<MeshRenderer>();
            foreach(var filter in section.GetComponentsInChildren<MeshFilter>())
            {
                var r=filter.GetComponent<MeshRenderer>(); if(!r || !r.enabled || !filter.sharedMesh || !filter.sharedMesh.isReadable)continue;
                int cell=Mathf.FloorToInt((r.bounds.center.x-transform.position.x)/16f);
                if(!groups.TryGetValue(cell,out var byMaterial)){byMaterial=new Dictionary<Material,List<CombineInstance>>();groups.Add(cell,byMaterial);}
                var mats=r.sharedMaterials;
                for(int i=0;i<filter.sharedMesh.subMeshCount && i<mats.Length;i++)
                {
                    var mat=mats[i];if(!mat)continue;
                    if(!byMaterial.TryGetValue(mat,out var list)){list=new List<CombineInstance>();byMaterial.Add(mat,list);}
                    list.Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=i,transform=section.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix});
                }
                sources.Add(r);
            }
            foreach(var cell in groups)foreach(var group in cell.Value)
            {
                var mesh=new Mesh{name="Оранжерея: секция "+cell.Key+" / "+group.Key.name,indexFormat=IndexFormat.UInt32};
                mesh.CombineMeshes(group.Value.ToArray(),true,true);_ownedMeshes.Add(mesh);
                var go=new GameObject(mesh.name);go.transform.SetParent(section.transform,false);go.isStatic=true;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=group.Key;r.shadowCastingMode=ShadowCastingMode.Off; r.receiveShadows=false;
            }
            foreach(var r in sources)r.enabled=false;
            Debug.Log("[LevelWorld] Merged "+sources.Count+" authored renderers into "+groups.Count+" local sections.");
        }
    }
}
