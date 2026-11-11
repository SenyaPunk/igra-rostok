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
        public ForegroundFraming Foreground { get; private set; }
        public GardenAtmosphere Atmosphere { get; private set; }
        public RobotCargoPresentation Cargo { get; private set; }
        public RoomDepthOfField DepthFocus { get; private set; }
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

            if(Robot&&!Robot.GetComponent<RobotArmSleeves>())Robot.gameObject.AddComponent<RobotArmSleeves>();
            if(Robot){Cargo=Robot.GetComponent<RobotCargoPresentation>();if(!Cargo)Cargo=Robot.gameObject.AddComponent<RobotCargoPresentation>();Cargo.Configure(Robot,SeedPrefab,SceneCamera);}
            ConfigureLevelCamera();
            float length = spec.Route.Length;
            bool seedHall = spec.Id == "seed-hall", channels = spec.Id == "water-channels", heart = spec.Id == "greenhouse-heart";
            MakeRoomLayout(spec, profile);
            if (heart) ArtMakeFinalPlant(spec.Flowers[spec.FinalFlowerIndex].X, spec.Flowers[spec.FinalFlowerIndex].Y);
            if (channels) ArtMakeWater(length, 24f);
            MakeRouteArt(spec, profile);
            MakeRobotContactShadow();
            for (int i = 0; !seedHall && i < spec.Seeds.Count; i++)
            {
                var s = spec.Seeds[i];
                var go = SeedPrefab ? Instantiate(SeedPrefab, Point(s.X, s.Y), Quaternion.identity, _mechanics) : Sphere("Семя", new Vector3(s.X,s.Y,0), Vector3.one * .18f,_modelPalette[2],_mechanics);
                _seeds.Add(go);
            }
            for (int i = 0; !seedHall && i < spec.Anchors.Count; i++) ArtMakeAnchor(spec.Anchors[i].X, spec.Anchors[i].Y);
            for (int i = 0; i < spec.Sluices.Count; i++) MakeGate(spec.Sluices[i].X, spec.Route.CenterAt(spec.Sluices[i].X), spec.CorridorHalfHeightAt(spec.Sluices[i].X));
            ArtMakeCapsuleStations();
            ArtMakeSprinklers();
            for (int i = 0; i < spec.Flowers.Count; i++)
                if (i != spec.FinalFlowerIndex) ArtMakeFlower(spec.Flowers[i].X, spec.Flowers[i].Y, i);
            if (!seedHall) ArtMakeGusts();
            ArtMakeWatering();
            // Striped decorative waterfall removed after owner review.
            BuildUXMarkers();
            QuietBackground();
            if(!Foreground){var framing=new GameObject("Передний план: отдельные точки маршрута");framing.transform.SetParent(transform,false);Foreground=framing.AddComponent<ForegroundFraming>();}
            Foreground.Configure(this,spec,profile,_mechanics);
            if(!Atmosphere){var atmosphere=new GameObject("Атмосфера комнаты");atmosphere.transform.SetParent(transform,false);Atmosphere=atmosphere.AddComponent<GardenAtmosphere>();}
            Atmosphere.Configure(SceneCamera,spec.Id,this);
            if(!DepthFocus){var focus=new GameObject("Глубина комнаты: Gaussian High");focus.transform.SetParent(transform,false);DepthFocus=focus.AddComponent<RoomDepthOfField>();DepthFocus.Configure(SceneCamera,transform);}
            DepthFocus.enabled=true;
            AuditArtSupports();
            BatchSection(_scenery.gameObject);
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
            ArtSyncCapsuleStations(sim,dt);
            ArtSyncGates(sim,dt);

            ArtSync(sim,dt);
            SyncSceneArt(sim);
            SyncUXMarkers(sim);
            // No decorative waterfall or proximity spray across the flight path.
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
            _quietMaterials.Clear();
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
            // Keep the authored glass, water and warm lamp cores legible after palette batching.
            string sourceName = source.name.ToLowerInvariant();
            if (sourceName.Contains("glass") || sourceName.Contains("water"))
            {
                mapped = SceneTransparent("Стекло набора / " + source.name,
                    sourceName.Contains("water") ? new Color(.16f,.66f,.69f,.42f) : new Color(.62f,.88f,.84f,.17f));
                _materialRemap.Add(source,mapped); return mapped;
            }
            if (sourceName.Contains("emiss") || sourceName.Contains("glow"))
            {
                mapped = Mat("Свет фонаря",new Color(1f,.86f,.48f));
                mapped.EnableKeyword("_EMISSION");mapped.SetColor("_EmissionColor",new Color(1f,.65f,.2f)*1.1f);
                _materialRemap.Add(source,mapped);return mapped;
            }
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
            var collider=go.GetComponent<Collider>();if(collider){if(Application.isPlaying)Destroy(collider);else DestroyImmediate(collider);}var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;return go;
        }
        void BatchSection(GameObject section)
        {
            MergeSceneMeshes(section);
        }

        void Clear()
        {
            if(Foreground)Foreground.enabled=false;
            ArtClearCapsuleStations();
            ClearRobotReactions();
            ArtClear();
            ClearArtSupports();
            ClearSceneArt();
            if(_scenery)Destroy(_scenery.gameObject);if(_mechanics)Destroy(_mechanics.gameObject);
            _anchors.Clear();_seeds.Clear();_gates.Clear();_flowers.Clear();
            foreach(var m in _ownedMaterials)if(m)Destroy(m);_ownedMaterials.Clear();foreach(var mesh in _ownedMeshes)if(mesh)Destroy(mesh);_ownedMeshes.Clear();
        }
        void OnDestroy(){ArtClearCapsuleStations();ClearRobotReactions();ArtClear();ClearSceneArt();foreach(var m in _ownedMaterials)if(m)Destroy(m);foreach(var mesh in _ownedMeshes)if(mesh)Destroy(mesh);}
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
            world.SeedsBackdrop=world.PaintedBackground;
            world.WaterBackdrop=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Art/Backgrounds/level-02-water.png");
            world.HeartBackdrop=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Art/Backgrounds/level-03-heart.png");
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
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{Root+"Scenes/Level.unity",Root+"Scenes/MainMenu.unity",Root+"Scenes/Tutorial.unity"},locationPathName=target,target=BuildTarget.StandaloneLinux64,options=BuildOptions.None});
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new Exception("Level capture build failed: "+report.summary.result);
            Debug.Log("[RostokLevels] Capture player: "+target);
        }
    }
#endif
}
