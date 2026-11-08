using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Rostok.Gameplay;
using Rostok.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Rostok.Editor
{
    /// <summary>Rebuilds the authored scenes from imported assets. No runtime geometry substitutes.</summary>
    public static class RostokSceneBuilder
    {
        const string Root = "Assets/Rostok/";
        const string Generated = Root + "Art/Generated/";
        const string Prefabs = Root + "Prefabs/";
        static UniversalRenderPipelineAsset _pipeline;
        static PanelSettings _panel;
        static VolumeProfile _volume;
        static Material _halo, _dot, _sparkle, _edge, _background;
        static Cubemap _reflections;
        static GameObject _robot, _seed, _carriedSeed, _routeDot;
        static MenuSign _sign;

        [MenuItem("Rostok/Rebuild all scenes")]
        public static void BuildAll()
        {
            foreach (var folder in new[] { Generated, Prefabs, Root + "Scenes/", Root + "Resources/UI/" }) Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            RostokBuild.ConfigureProject();
            var font = RostokFontSetup.ConfigureFonts();
            ConfigureRendering();
            ReimportModelsForUrp();
            MakeMaterials();
            MakePrefabs();
            _sign = RostokMenuSignBuilder.BuildMenuSignPrefab(font, Prefabs + "MenuSign.prefab");
            BuildMainMenu();
            BuildTutorial();
            RostokMobileBatching.Apply();
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(Root + "Scenes/MainMenu.unity", true),
                new EditorBuildSettingsScene(Root + "Scenes/Tutorial.unity", true)
            };
            Rostok.Gameplay.Levels.LevelSceneBuilder.BuildLevel();
            AssetDatabase.SaveAssets();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            DeterministicUnityYaml.Canonicalize(Root + "Scenes/MainMenu.unity");
            DeterministicUnityYaml.Canonicalize(Root + "Scenes/Tutorial.unity");
            AssetDatabase.Refresh();
            Debug.Log("[Rostok] BuildAll complete: MainMenu=0 Tutorial=1, URP HDR/MSAA4, 26 imported GLBs.");
        }

        static T Save<T>(T asset, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(asset, existing);
                Object.DestroyImmediate(asset);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static void ConfigureRendering()
        {
            var rd = ScriptableObject.CreateInstance<UniversalRendererData>();
            rd.name = "RostokMobileRenderer";
            rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            rd = Save(rd, Generated + "RostokMobileRenderer.asset");
            _pipeline = UniversalRenderPipelineAsset.Create(rd);
            _pipeline.name = "RostokMobilePipeline";
            _pipeline.supportsHDR = true;
            _pipeline.msaaSampleCount = 4;
            _pipeline.renderScale = 1f;
            _pipeline.shadowDistance = 32f;
            _pipeline.shadowCascadeCount = 2;
            _pipeline.mainLightShadowmapResolution = 2048;
            var pipelineSerialized = new SerializedObject(_pipeline);
            pipelineSerialized.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.PerPixel;
            pipelineSerialized.FindProperty("m_SoftShadowsSupported").boolValue = true;
            pipelineSerialized.ApplyModifiedPropertiesWithoutUndo();
            _pipeline.maxAdditionalLightsCount = 2;
            _pipeline = Save(_pipeline, Generated + "RostokMobilePipeline.asset");
            GraphicsSettings.defaultRenderPipeline = _pipeline;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = _pipeline;
            }
            QualitySettings.SetQualityLevel(0, false);
            _volume = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = _volume.Add<Bloom>(true);
            bloom.threshold.Override(.9f); bloom.intensity.Override(.8f);
            bloom.tint.Override(new Color(.86f, 1f, .93f)); bloom.scatter.Override(.65f);
            var tone = _volume.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var vignette = _volume.Add<Vignette>(true); vignette.intensity.Override(.12f); vignette.smoothness.Override(.4f);
            var color = _volume.Add<ColorAdjustments>(true);
            color.colorFilter.Override(new Color(1f, .98f, .92f)); color.saturation.Override(3f); color.postExposure.Override(.15f);
            // Volume components are subassets so their references survive editor/player serialization.
            var old = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Generated + "GreenhouseVolume.asset");
            if (old)
            {
                foreach (var c in _volume.components)
                {
                    var previous = old.components.FirstOrDefault(p => p.GetType() == c.GetType());
                    if (previous)
                    {
                        EditorUtility.CopySerialized(c, previous);
                        EditorUtility.SetDirty(previous);
                        Object.DestroyImmediate(c);
                    }
                    else { old.components.Add(c); AssetDatabase.AddObjectToAsset(c, old); }
                }
                _volume.components.Clear(); Object.DestroyImmediate(_volume); _volume = old;
                EditorUtility.SetDirty(old);
            }
            else
            {
                AssetDatabase.CreateAsset(_volume, Generated + "GreenhouseVolume.asset");
                foreach (var c in _volume.components) AssetDatabase.AddObjectToAsset(c, _volume);
            }
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.name = "RostokPanel";
            _panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Root + "Resources/UI/RostokTheme.tss");
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panel.referenceResolution = new Vector2Int(1920, 1080);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight; _panel.match = .5f; _panel.sortingOrder = 10;
            _panel = Save(_panel, Root + "Resources/UI/RostokPanel.asset");
        }

        static void ReimportModelsForUrp()
        {
            // glTFast caches the first detected render pipeline in the editor domain.
            // A fresh 3D project imports GLBs before BuildAll can assign URP. Reset its
            // own pipeline caches, then rebuild imported material subassets under URP.
            foreach (string name in new[] { "GLTFast.RenderPipelineUtils", "GLTFast.Materials.MaterialGenerator" })
            {
                var type = Type.GetType(name + ", glTFast", true);
                var reset = type.GetMethod("ResetStaticsOnLoad", BindingFlags.NonPublic | BindingFlags.Static);
                if (reset == null) throw new MissingMethodException(name, "ResetStaticsOnLoad");
                reset.Invoke(null, null);
            }
            foreach (var path in Directory.GetFiles(Root + "Art/Models", "*.glb", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.SaveAssets();
        }

        static Material Glow(string name, string texture, Color tint)
        {
            var shader = Shader.Find("Rostok/SoftGlow");
            if (!shader) throw new InvalidOperationException("SoftGlow shader was not imported");
            var m = new Material(shader) { name = name };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Art/UI/" + texture + ".png"));
            m.SetColor("_BaseColor", tint);
            return Save(m, Generated + name + ".mat");
        }

        static void MakeMaterials()
        {
            _halo = Glow("MintHalo", "halo", new Color(.5f, 1.5f, 1.15f, .9f));
            _halo.SetFloat("_Ring", 1f); EditorUtility.SetDirty(_halo);
            _dot = Glow("RouteDot", "route-dot", new Color(.8f, 1.5f, 1.15f, .65f));
            _sparkle = Glow("MintSparkle", "sparkle", new Color(.7f, 2f, 1.3f, 1f));
            _edge = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "CorridorEdge" };
            _edge.SetColor("_BaseColor", new Color(.7f, 1f, .8f, .32f));
            _edge.SetFloat("_Surface", 1); _edge.SetFloat("_Blend", 0);
            _edge.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); _edge.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _edge.SetInt("_ZWrite", 0); _edge.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); _edge.renderQueue = 3000;
            _edge = Save(_edge, Generated + "CorridorEdge.mat");
            _background = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "GreenhouseBackdrop" };
            _background.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Art/Backgrounds/level-01-seeds.png"));
            _background.SetColor("_BaseColor", new Color(.68f, .73f, .64f));
            _background = Save(_background, Generated + "GreenhouseBackdrop.mat");
            // A small diffuse studio reflection keeps the imported satin brass readable.
            // It is independent of camera position and costs no runtime reflection renders.
            var cube = new Cubemap(32, TextureFormat.RGBAHalf, false) { name = "GreenhouseReflections" };
            foreach (CubemapFace face in Enum.GetValues(typeof(CubemapFace)))
            {
                if ((int)face < 0 || (int)face > 5) continue;
                var pixels = new Color[32 * 32];
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                    {
                        float sky = face == CubemapFace.PositiveY ? 1f : face == CubemapFace.NegativeY ? 0f : 1f - y / 31f;
                        var tint = Color.Lerp(new Color(.3f,.38f,.24f), new Color(.95f,.96f,.81f), sky);
                        float softbox = Mathf.Pow(Mathf.Max(0, 1f - Mathf.Abs(x - 12f) / 13f), 4f) * .6f;
                        pixels[y * 32 + x] = tint * (1f + softbox);
                    }
                cube.SetPixels(pixels, face);
            }
            cube.Apply(false, false);
            _reflections = Save(cube, Generated + "GreenhouseReflections.cubemap");
        }

        static GameObject Model(string kind, string file, Transform parent, Vector3 pos, Vector3 scale, float yaw = 0)
        {
            var path = Root + "Art/Models/" + kind + "/" + file + ".glb";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) throw new InvalidOperationException("No imported GLB prefab: " + path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = file; go.transform.SetParent(parent, false); go.transform.localPosition = pos;
            go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return go;
        }

        static GameObject Env(string file, Transform parent, float x, float y, float z, float scale = 1, float yaw = 0)
            => Model("Environment", file, parent, new Vector3(x,y,z), Vector3.one * scale, yaw);
        static GameObject Plant(string file, Transform parent, float x, float y, float z, float scale = 1)
            => Model("Plants", file, parent, new Vector3(x,y,z), Vector3.one * scale);

        static GameObject Quad(string name, Transform parent, Vector3 pos, float scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = Vector3.one * scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static void MakePrefabs()
        {
            var go = new GameObject("Robot");
            var rv = go.AddComponent<RobotRig>();
            var model = Model("Robot", "Rostok_Robot_LOD0", go.transform, Vector3.zero, Vector3.one * .9f, 115f);
            rv.Body = model.transform; rv.Forward = Vector3.right;
            rv.PodTiltAxis = Vector3.right; rv.ShoulderAxis = Vector3.right; rv.FingerAxis = Vector3.forward;
            // Body width is 1m in source extras; recenter the imported geometry around the flight origin.
            var bounds = new Bounds(); bool first = true;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds); }
            model.transform.position -= bounds.center;
            _robot = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "Robot.prefab"); Object.DestroyImmediate(go);

            go = new GameObject("Seed");
            var seedModel = Model("Environment", "26-seed-pickup", go.transform, new Vector3(0,-.18f,0), Vector3.one);
            foreach (var renderer in seedModel.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                {
                    var material = new Material(source) { name = "Seed_" + source.name };
                    material.EnableKeyword("_EMISSIVE");
                    var amber = new Color(1.6f, .85f, .15f);
                    if (material.HasProperty("emissiveFactor")) material.SetColor("emissiveFactor", amber);
                    if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", amber);
                    return Save(material, Generated + material.name + ".mat");
                }).ToArray();
            }
            var carried = Object.Instantiate(go); carried.name = "CarriedSeed"; carried.transform.localScale = Vector3.one * .52f;
            _carriedSeed = PrefabUtility.SaveAsPrefabAsset(carried, Prefabs + "CarriedSeed.prefab"); Object.DestroyImmediate(carried);
            go.AddComponent<SeedSpin>();
            var light = go.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1,.7f,.28f); light.intensity = .55f; light.range = 1.1f; light.shadows = LightShadows.None;
            _seed = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "Seed.prefab"); Object.DestroyImmediate(go);
            go = Quad("RouteDot", null, Vector3.zero, .12f, _dot); go.AddComponent<Billboard>();
            _routeDot = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "RouteDot.prefab"); Object.DestroyImmediate(go);
        }

        static Camera CommonScene(string name, Vector3 cameraPosition)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>(); camera.tag = "MainCamera";
            camera.transform.position = cameraPosition; camera.transform.rotation = Quaternion.identity;
            camera.fieldOfView = 35; camera.nearClipPlane = .1f; camera.farClipPlane = 100;
            camera.allowHDR = true; camera.allowMSAA = true; camera.backgroundColor = new Color(.6f,.7f,.57f);
            camera.AdditionalCameraData().renderPostProcessing = true;
            camera.gameObject.AddComponent<AudioListener>();
            var light = new GameObject("Warm sun").AddComponent<Light>();
            light.type = LightType.Directional; light.transform.rotation = Quaternion.Euler(38,-32,0);
            light.color = new Color(1f,.91f,.72f); light.intensity = 2.1f; light.shadows = LightShadows.Soft;
            light.shadowBias = .03f; light.shadowNormalBias = .3f;
            RenderSettings.sun = light; RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.67f,.79f,.66f);
            RenderSettings.ambientEquatorColor = new Color(.72f,.7f,.54f);
            RenderSettings.ambientGroundColor = new Color(.24f,.35f,.24f);
            RenderSettings.ambientIntensity = 1; RenderSettings.fog = false;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflection = _reflections; RenderSettings.reflectionIntensity = .9f;
            var volume = new GameObject("Greenhouse post processing").AddComponent<Volume>(); volume.isGlobal = true; volume.sharedProfile = _volume;
            var backdrop = Quad("Greenhouse background", null, new Vector3(13,5,29), 1, _background);
            backdrop.transform.localScale = new Vector3(90,42,1);
            Debug.Log("[Rostok] Creating scene " + name);
            return camera;
        }

        static UiRoot UI(string name)
        {
            var go = new GameObject(name); var doc = go.AddComponent<UIDocument>(); doc.panelSettings = _panel;
            return go.AddComponent<UiRoot>();
        }

        static void BuildMainMenu()
        {
            CommonScene("MainMenu", new Vector3(.4f, 2.55f, -9f));
            var menu = UI("UI").gameObject.AddComponent<MainMenuScreen>();
            var set = new GameObject("Conservatory corner").transform;
            for (int x = -6; x <= 10; x += 2)
            {
                Env("01-floor-tile", set, x,-.16f,0); Env("01-floor-tile", set,x,-.16f,2);
                Env("02-floor-border", set,x,-.19f,-1.45f);
            }
            Env("14-greenhouse-arch",set,3.6f,0,4,1.22f);
            Env("15-window-wall",set,.25f,.8f,4.1f,1.75f);
            Env("15-window-wall",set,7,.8f,4.1f,1.75f);
            Env("12-column-tall",set,7.1f,0,3.6f,1.4f);
            Env("32-seed-shelf",set,6.2f,0,2.2f,1.3f,-12);
            Env("31-planting-bench",set,4.5f,0,2.5f,1.2f);
            Plant("19-hanging-pot-ivy",set,3.5f,5.35f,2,1.3f);
            Plant("20-hanging-pot-flowers",set,4.8f,5.6f,2.4f,1.15f);
            Plant("21-hanging-pot-fern",set,7.4f,5.1f,2,1.1f);
            Plant("24-lavender-cluster",set,5.4f,.03f,1.6f,1.25f);
            Plant("11-shrub-flowering",set,7.25f,.03f,1.7f,1.4f);
            Plant("12-fern-rosette",set,5.8f,.02f,-.9f,1.25f);
            Plant("03-daisy-white",set,4.8f,1.06f,2.5f,1.1f);
            Plant("05-lily-cream",set,6.9f,.03f,1.6f,1.3f);
            Plant("22-planter-round",set,5.45f,0,1.65f,1.2f);
            Plant("23-planter-box",set,7.2f,0,1.7f,1.1f);
            var robot = (GameObject)PrefabUtility.InstantiatePrefab(_robot); robot.transform.position = new Vector3(1.2f,3.95f,-.2f);
            var signs = MakeSignMenu("SignMenu", new Vector3(2.65f,4.3f,0), robot.GetComponent<RobotRig>());
            menu.Signs = signs;
            var spot = new GameObject("SettingsRobotSpot").transform; spot.position = new Vector3(2.4f,2.5f,0); menu.SettingsRobotSpot = spot;
            ValidateScene("MainMenu");
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Root + "Scenes/MainMenu.unity");
        }

        static LineRenderer Edge(string name, Transform parent)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var l = go.AddComponent<LineRenderer>(); l.sharedMaterial = _edge; l.startWidth = l.endWidth = .05f;
            l.startColor = l.endColor = new Color(.7f,1f,.85f,.45f); l.numCornerVertices = 4; l.positionCount = 0; l.enabled = false;
            l.shadowCastingMode = ShadowCastingMode.Off; return l;
        }

        static void BuildTutorial()
        {
            var camera = CommonScene("Tutorial", new Vector3(2.8f,3.8f,-12f));
            var follow = camera.gameObject.AddComponent<FollowCamera>(); follow.Offset = new Vector3(2.8f,0,-12f); follow.BaseY = 3.8f; follow.VerticalFollow = 0;
            var ui = UI("Level"); var level = ui.gameObject.AddComponent<TutorialController>();
            var set = new GameObject("Conservatory corridor").transform;
            for (int x = -4; x <= 32; x += 2)
            {
                Env("01-floor-tile",set,x,-.16f,0); Env("01-floor-tile",set,x,-.16f,2);
                Env("02-floor-border",set,x,-.19f,-1.45f);
                Env("16-wall-base",set,x,0,3.8f);
                var window = Env("15-window-wall",set,x,1,3.9f); window.transform.localScale = new Vector3(1,1.8f,1);
                if (x % 4 == 0)
                {
                    Env("12-column-tall",set,x,0,3.5f,1.36f);
                    Env("13-beam-horizontal",set,x,5.35f,3.5f);
                    Env("29-lamp-hanging",set,x+1,4.3f,1.5f);
                    Env("42-vine-garland",set,x+1,5.1f,3.2f);
                    Plant("24-lavender-cluster",set,x+.9f,0,2.5f,1.05f);
                    Plant("22-planter-round",set,x+.9f,-.03f,2.5f);
                    Plant("03-daisy-white",set,x+1,1.05f,3.25f,.75f);
                }
                else Plant("12-fern-rosette",set,x,.02f,2.2f,.9f);
            }
            for (int x = -2; x <= 30; x += 8) Env("14-greenhouse-arch",set,x,0,4.2f,1.2f);
            Plant("19-hanging-pot-ivy",set,-2,5.3f,1.9f);
            Plant("20-hanging-pot-flowers",set,10,5.4f,2.2f);
            Plant("21-hanging-pot-fern",set,22,5.4f,2.2f);
            Plant("11-shrub-flowering",set,-3.5f,0,2.1f,1.4f);
            Plant("23-planter-box",set,-3.5f,0,2.1f,1.2f);
            Plant("05-lily-cream",set,30,0,2.1f,1.2f);
            Env("31-planting-bench",set,-3.1f,0,3);
            Env("32-seed-shelf",set,31,0,3);
            Env("21-dock-start",set,-.8f,0,.2f,.85f);
            var robot = (GameObject)PrefabUtility.InstantiatePrefab(_robot); robot.transform.position = new Vector3(0,2.4f,0);
            level.Robot = robot.GetComponent<RobotRig>(); level.Camera = follow; level.SeedPrefab = _seed; level.CarriedSeedPrefab = _carriedSeed;
            level.DifficultySigns = MakeSignMenu("DifficultySigns", new Vector3(28.6f,4.1f,0), level.Robot);
            var marker = Quad("TargetMarker",null,new Vector3(0,3.6f,-.15f),1.2f,_halo); marker.AddComponent<Billboard>(); level.TargetMarker = marker.transform;
            var corridor = new GameObject("Corridor").AddComponent<CorridorView>(); corridor.Depth = .25f;
            corridor.DotPrefab = _routeDot; corridor.TopEdge = Edge("TopEdge",corridor.transform); corridor.BottomEdge = Edge("BottomEdge",corridor.transform); level.Corridor = corridor;
            var receiver = new GameObject("Receiver"); receiver.transform.position = new Vector3(26.9f,1.7f,0);
            var receiverModel = Env("23-seed-receiver",receiver.transform,0,0,0,.8f);
            var flower = Plant("05-lily-cream",receiver.transform,0,.25f,0,1.6f);
            var bloom = receiver.AddComponent<ReceiverBloom>(); bloom.Flower = flower.transform;
            var petals = receiverModel.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("PIVOT_Receiver_Petal_")).ToArray();
            bloom.PetalAxis = Vector3.forward;
            var particles = new GameObject("Mint sparkles").AddComponent<ParticleSystem>(); particles.transform.SetParent(receiver.transform,false); particles.transform.localPosition = new Vector3(0,.8f,0);
            var main = particles.main; main.playOnAwake = false; main.loop = false; main.duration = 1; main.startLifetime = .8f; main.startSpeed = 1.5f; main.startSize = .12f; main.startColor = new Color(.5f,1f,.8f);
            var emission = particles.emission; emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0,32) });
            var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .3f;
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = _sparkle; bloom.Sparks = particles; level.Receiver = receiver.transform;
            if (petals.Length != 4) throw new InvalidOperationException("Expected four receiver hinges, found " + petals.Length);
            foreach (var hinge in petals) Debug.Log("[Rostok] Receiver hinge " + hinge.name + " imported local rotation " + hinge.localEulerAngles);
            ValidateScene("Tutorial");
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Root + "Scenes/Tutorial.unity");
        }

        static SignMenu MakeSignMenu(string name, Vector3 topPosition, RobotRig robot)
        {
            var menu = new GameObject(name).AddComponent<SignMenu>();
            menu.gameObject.AddComponent<MenuSignPointerInput>();
            var top = new GameObject("Top").transform; top.SetParent(menu.transform, false); top.position = topPosition;
            menu.Top = top; menu.SignPrefab = _sign; menu.Spacing = 1.15f; menu.Robot = robot;
            return menu;
        }

        static void ValidateScene(string scene)
        {
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var renderer in renderers)
                foreach (var material in renderer.sharedMaterials)
                    if (!material || !material.shader || material.shader.name == "Hidden/InternalErrorShader" || material.shader.name.StartsWith("glTF/", StringComparison.Ordinal))
                        throw new InvalidOperationException(scene + ": missing material/shader on " + renderer.name);
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                    if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) != 0)
                        throw new InvalidOperationException(scene + ": missing script on " + transform.name);
            var shaders = renderers.SelectMany(r => r.sharedMaterials).Select(m => m.shader.name).Distinct().OrderBy(n => n);
            Debug.Log("[Rostok] Scene audit " + scene + ": renderers=" + renderers.Length + "; missing scripts/materials=0; shaders=" + string.Join(", ", shaders));
        }

        static UniversalAdditionalCameraData AdditionalCameraData(this Camera camera)
            => camera.GetUniversalAdditionalCameraData();
    }
}
