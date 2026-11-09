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
    public sealed partial class LevelWorldView : MonoBehaviour
    {
        public GameObject RobotPrefab, SeedPrefab;
        public MenuSign SignPrefab;
        public GameObject[] EnvironmentModels, PlantModels;
        public string[] EnvironmentModelIds, PlantModelIds;
        public Material WaterMaterial;
        public Texture2D PaintedBackground;
        public Material BackgroundTemplate, TransparentTemplate;
        public RobotRig Robot;
        public FollowCamera FollowCamera;
        public Camera SceneCamera;
        public SignMenu LevelSigns;

        readonly List<Transform> _anchors = new List<Transform>();
        readonly List<GameObject> _seeds = new List<GameObject>();
        readonly List<Transform> _gates = new List<Transform>();
        readonly List<Transform> _flowers = new List<Transform>();
        readonly List<Material> _ownedMaterials = new List<Material>();
        readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        Transform _scenery, _mechanics, _water;
        LevelSpec _spec;
        Material _brass, _sage, _cream, _dark, _blue, _petal;
        Material[] _modelPalette;
        readonly Dictionary<Material,Material> _materialRemap=new Dictionary<Material,Material>();
        GameObject _watering;
        Vector3 _origin;

        public Vector3 Point(float x, float y) => _origin + new Vector3(x, y, 0f);
        public Transform AnchorTarget(int index) => index >= 0 && index < _anchors.Count ? _anchors[index] : null;

        public void Build(LevelSpec spec, DifficultyProfile profile)
        {
            if(Robot){Robot.SetReachTarget(null);Robot.Grip(false);}
            Clear();
            _spec = spec; _origin = transform.position;
            MakeMaterials();
            _scenery = new GameObject("Непрерывное окружение").transform; _scenery.SetParent(transform, false);
            _mechanics = new GameObject("Механики").transform; _mechanics.SetParent(transform, false);
            if (!Robot && RobotPrefab) Robot = Instantiate(RobotPrefab).GetComponent<RobotRig>();
            if (Robot) { Robot.transform.localScale=Vector3.one*.7f; Robot.transform.position = Point(0, spec.Route.CenterAt(0)); }
            if (!FollowCamera && Camera.main) FollowCamera = Camera.main.GetComponent<FollowCamera>();
            if (!SceneCamera && FollowCamera) SceneCamera = FollowCamera.GetComponent<Camera>();
            if (FollowCamera) FollowCamera.Follow(Point(0, spec.Route.CenterAt(0)));

            float length = spec.Route.Length;
            bool channels = spec.Id == "water-channels", heart = spec.Id == "greenhouse-heart";
            // Camera sees roughly 22m. An extra 24m at either end covers its entire frustum.
            const float margin = 24f;
            Box("Пол", new Vector3(length / 2, -.18f, 1), new Vector3(length + margin * 2, .28f, 9), _cream, _scenery);
            MakeSceneArt(channels, heart);

            Box("Потолочная балка", new Vector3(length / 2, 8.5f, 4), new Vector3(length + margin * 2, .15f, .2f), _brass, _scenery);
            Box("Передний край", new Vector3(length / 2, -.03f, -2.4f), new Vector3(length + margin * 2, .32f, .22f), _dark, _scenery);
            for (float x = -margin; x <= length + margin; x += 2f)
            {
                var section = new GameObject("Пролёт " + x.ToString("0")).transform; section.SetParent(_scenery, false);
                int bay=Mathf.RoundToInt((x+margin)/2),slot=bay%5,landmark=(bay/5)%4;
                bool gardenOpening=(landmark==0 || landmark==2) && slot<=2;
                // Quiet, broad limestone paving replaces the high-frequency checkerboard.
                if(bay%2==0)Box("Шов каменной плиты",new Vector3(x,-.032f,.6f),new Vector3(.022f,.012f,7.8f),_modelPalette[6],section);
                if(!gardenOpening)
                {
                    Model("16-wall-base", false, section, new Vector3(x, 0, 4.5f), 1f);
                    var window=Model("15-window-wall",false,section,new Vector3(x,1,4.6f),1f);
                    if(window)window.transform.localScale=new Vector3(1f,2.5f,1f);
                }
                if(bay%4==0 && !gardenOpening)
                {
                    Model("12-column-tall",false,section,new Vector3(x,0,4.2f),1.8f);
                    Model("13-beam-horizontal",false,section,new Vector3(x+2,7.05f,4.2f),1f);
                    Model("42-vine-garland",false,section,new Vector3(x+2,6.85f,4f),1.15f);
                    Model("29-lamp-hanging",false,section,new Vector3(x+1,6.3f,2.5f),.95f);
                }
                if(slot==1)
                {
                    if(landmark==0 || landmark==2)
                    {
                        Model("14-greenhouse-arch",false,section,new Vector3(x,0,4.8f),1.55f);
                        Model("42-vine-garland",false,section,new Vector3(x,6.8f,4.4f),1.5f);
                        if(landmark==2)
                        {
                            Model("22-planter-round",true,section,new Vector3(x+1.9f,0,3.2f),3.2f);
                            Model(channels?"12-fern-rosette":"11-shrub-flowering",true,section,new Vector3(x+1.9f,.55f,3.2f),channels?4.5f:4f);
                        }
                    }
                    else if(landmark==1)
                    {
                        Model("32-seed-shelf",false,section,new Vector3(x,0,3.6f),1.9f);
                        for(int shelf=0;shelf<3;shelf++)Model(shelf==1?"23-planter-box":"22-planter-round",true,section,new Vector3(x+(shelf%2==0?-.65f:.55f),.55f+shelf*.85f,3.25f),1.25f);
                        Model("21-hanging-pot-fern",true,section,new Vector3(x+2.2f,5.8f,3.4f),2.3f);
                    }
                    else
                    {
                        Model("31-planting-bench",false,section,new Vector3(x,0,3.3f),1.65f);
                        Model("23-planter-box",true,section,new Vector3(x,1.4f,3.1f),2f);
                        Model("22-planter-round",true,section,new Vector3(x+2.3f,0,3.1f),2.8f);
                        Model(heart?"24-lavender-cluster":"05-lily-cream",true,section,new Vector3(x+2.3f,.5f,3.1f),3.5f);
                        // An occasional maintenance ladder is a tall, recognisable landmark.
                        foreach(float side in new[]{-.38f,.38f})Box("Стойка садовой лестницы",new Vector3(x-2.1f+side,1.75f,3.95f),new Vector3(.075f,3.5f,.12f),_modelPalette[8],section);
                        for(int rung=0;rung<9;rung++)Box("Ступень садовой лестницы",new Vector3(x-2.1f,.25f+rung*.37f,3.92f),new Vector3(.8f,.065f,.13f),_brass,section);
                    }
                }
                if(bay%4==3)
                {
                    Model("22-planter-round",true,section,new Vector3(x,0,-2f),2.6f,true);
                    Model(bay%8==3?"12-fern-rosette":"11-shrub-flowering",true,section,new Vector3(x,.45f,-2f),bay%8==3?2.7f:2.3f,true);
                    Model("23-planter-box",true,section,new Vector3(x+2.5f,-.02f,-2.15f),1.5f,true);
                }
            }
            if(!heart) Model("23-seed-receiver", false, _scenery, new Vector3(spec.FinishX + .8f, spec.FinishY - 1f, .1f), .65f);
            if (heart)
            {
                Box("Каменный постамент живого сердца",new Vector3(length+.95f,.46f,1f),new Vector3(2.4f,.92f,1.8f),_cream,_scenery);
                Box("Латунная кромка постамента",new Vector3(length+.95f,.96f,1f),new Vector3(2.5f,.08f,1.9f),_brass,_scenery);
                ArtMakeFinalPlant(length + .8f, spec.FinishY);
            }
            if (channels) ArtMakeWater(length, margin);
            // One batch family across the route allows repeated authored colors to merge.
            // Each 16m section retains local bounds for frustum and shadow culling.
            BatchSection(_scenery.gameObject);
            MakeRouteArt(spec, profile);
            MakeRobotContactShadow();
            for (int i = 0; i < spec.Seeds.Count; i++)
            {
                var s = spec.Seeds[i];
                var go = SeedPrefab ? Instantiate(SeedPrefab, Point(s.X, s.Y), Quaternion.identity, _mechanics) : Sphere("Семя", new Vector3(s.X,s.Y,0), Vector3.one * .18f,_modelPalette[2],_mechanics);
                _seeds.Add(go);
            }
            for (int i = 0; i < spec.Anchors.Count; i++) ArtMakeAnchor(spec.Anchors[i].X, spec.Anchors[i].Y);
            for (int i = 0; i < spec.Sluices.Count; i++) MakeGate(spec.Sluices[i].X, spec.Route.CenterAt(spec.Sluices[i].X), profile.CorridorHalfHeight);
            ArtMakeSprinklers();
            for (int i = 0; i < spec.Flowers.Count; i++)
            {
                var f = spec.Flowers[i]; var root = new GameObject("Цветок " + (i + 1)).transform; root.SetParent(_mechanics, false); root.localPosition = new Vector3(f.X, f.Y, .15f);
                Sphere("Серединка",Vector3.zero,Vector3.one*.32f,_brass,root);
                for(int p=0;p<6;p++) { float a=p*Mathf.PI/3; Sphere("Лепесток", new Vector3(Mathf.Cos(a)*.3f,Mathf.Sin(a)*.3f,0),new Vector3(.38f,.25f,.18f),_petal,root); }
                Box("Стебель",new Vector3(0,-f.Y/2,.25f),new Vector3(.07f,f.Y,.07f),_sage,root);
                _flowers.Add(root);
            }
            ArtMakeGusts();
            ArtMakeWatering();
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
            ArtSyncGates(sim,dt);

            for(int i=0;i<_flowers.Count;i++)
            {
                var flower=_flowers[i]; bool opened=_spec.Flowers[i].IsOpen(sim.Time); float size=sim.FlowerWatered[i] ? 1.2f:opened ? 1f:.5f;
                flower.localScale=Vector3.Lerp(flower.localScale,Vector3.one*size,1f-Mathf.Exp(-dt*6));
            }
            ArtSync(sim,dt);
            SyncSceneArt(sim);
            ArtSyncWatering(sim);
        }

        void MakeMaterials()
        {
            _brass=Mat("Латунь",new Color(.76f,.56f,.24f),.55f,.65f);_sage=Mat("Шалфей",new Color(.28f,.43f,.33f));
            _cream=Mat("Камень",new Color(.79f,.77f,.63f));_dark=Mat("Тень листьев",new Color(.12f,.23f,.19f));
            _blue=Mat("Вода",new Color(.22f,.62f,.7f),.2f,.85f);
            _petal=Mat("Цветы",new Color(.9f,.62f,.56f));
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
            MergeSceneMeshes(section);
        }

        void Clear()
        {
            ArtClear();
            ClearSceneArt();
            if(_scenery)Destroy(_scenery.gameObject);if(_mechanics)Destroy(_mechanics.gameObject);
            _anchors.Clear();_seeds.Clear();_gates.Clear();_flowers.Clear();
            foreach(var m in _ownedMaterials)if(m)Destroy(m);_ownedMaterials.Clear();foreach(var mesh in _ownedMeshes)if(mesh)Destroy(mesh);_ownedMeshes.Clear();
        }
        void OnDestroy(){ArtClear();ClearSceneArt();foreach(var m in _ownedMaterials)if(m)Destroy(m);foreach(var mesh in _ownedMeshes)if(mesh)Destroy(mesh);}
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
            var camera=new GameObject("Камера уровня").AddComponent<Camera>();camera.tag="MainCamera";camera.clearFlags=CameraClearFlags.SolidColor;camera.fieldOfView=35;camera.nearClipPlane=.1f;camera.farClipPlane=100;camera.backgroundColor=new Color(.48f,.62f,.5f);camera.allowHDR=true;camera.allowMSAA=true;
            camera.gameObject.AddComponent<AudioListener>();
            var urpType=Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if(urpType!=null){var data=camera.gameObject.AddComponent(urpType);urpType.GetProperty("renderPostProcessing")?.SetValue(data,true);}
            var follow=camera.gameObject.AddComponent<FollowCamera>();follow.Offset=new Vector3(.9f,-.1f,-11.2f);follow.BaseY=3.3f;follow.VerticalFollow=.12f;camera.transform.position=new Vector3(.9f,3.2f,-11.2f);
            var sun=new GameObject("Тёплый свет").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=2.1f;sun.color=new Color(1,.93f,.8f);sun.transform.rotation=Quaternion.Euler(35,-30,0);sun.shadows=LightShadows.Soft;RenderSettings.sun=sun;
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.7f,.82f,.72f);RenderSettings.ambientEquatorColor=new Color(.55f,.65f,.49f);RenderSettings.ambientGroundColor=new Color(.2f,.3f,.22f);RenderSettings.fog=false;RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;RenderSettings.customReflectionTexture=AssetDatabase.LoadAssetAtPath<Cubemap>(Root+"Art/Generated/GreenhouseReflections.cubemap");RenderSettings.reflectionIntensity=.9f;
            var volumeType=Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
            if(volumeType!=null){var volume=new GameObject("Оранжерея: постобработка").AddComponent(volumeType);volumeType.GetProperty("isGlobal")?.SetValue(volume,true);var profile=AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(Root+"Art/Generated/GreenhouseVolume.asset");volumeType.GetField("sharedProfile")?.SetValue(volume,profile);}
            var go=new GameObject("Уровень");go.AddComponent<UiRoot>();var controller=go.AddComponent<LevelController>();var world=go.AddComponent<LevelWorldView>();controller.World=world;world.SceneCamera=camera;world.FollowCamera=follow;
            world.RobotPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Robot.prefab");world.SeedPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Seed.prefab");world.SignPrefab=AssetDatabase.LoadAssetAtPath<MenuSign>(Root+"Prefabs/MenuSign.prefab");
            world.PaintedBackground=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Art/Backgrounds/level-01-seeds.png");
            world.BackgroundTemplate=AssetDatabase.LoadAssetAtPath<Material>(Root+"Art/Generated/GreenhouseBackdrop.mat");
            const string transparentPath=Root+"Art/Levels/TranslucentArt.mat";
            var translucent=AssetDatabase.LoadAssetAtPath<Material>(transparentPath);
            if(!translucent)
            {
                translucent=new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")){name="TranslucentArt"};
                translucent.SetFloat("_Surface",1);translucent.SetFloat("_Blend",0);translucent.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);translucent.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                translucent.SetInt("_ZWrite",0);translucent.SetInt("_Cull",0);translucent.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");translucent.renderQueue=3000;
                AssetDatabase.CreateAsset(translucent,transparentPath);
            }
            world.TransparentTemplate=translucent;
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
            public string routeCoverage="Floor and backdrop cover -24 to route.Length+24; authored windows every2m, columns every8m, arches every24m; meshes merged per material in16m sections; painted background follows camera; roof at8.5m.";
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
            EditorUserBuildSettings.development=false;PlayerSettings.enableFrameTimingStats=true;
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{Root+"Scenes/Level.unity"},locationPathName=target,target=BuildTarget.StandaloneLinux64,options=BuildOptions.None});
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new Exception("Level capture build failed: "+report.summary.result);
            Debug.Log("[RostokLevels] Capture player: "+target);
        }
    }
#endif
}
