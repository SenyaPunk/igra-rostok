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
        static Material _halo, _dot, _sparkle, _edge, _corridorFill, _seedHalo, _background, _haze;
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
            Debug.Log("[Rostok] BuildAll complete: MainMenu=0 Tutorial=1 Level=2, High/Economy URP profiles, 26 imported GLBs.");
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
            RostokQualityBuild.Configure();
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
            _edge.SetColor("_BaseColor", Color.white);
            _edge.SetFloat("_Surface", 1); _edge.SetFloat("_Blend", 0);
            _edge.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); _edge.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _edge.SetInt("_ZWrite", 0); _edge.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); _edge.renderQueue = 3000;
            _edge = Save(_edge, Generated + "CorridorEdge.mat");
            // A dedicated surface shader keeps the ribbon visible on both camera-facing
            // windings; the particle shader used for its edges can cull the filled mesh.
            _corridorFill = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "CorridorFill" };
            _corridorFill.SetColor("_BaseColor", new Color(.44f, .83f, .69f, .20f));
            _corridorFill.SetFloat("_Surface", 1f);
            _corridorFill.SetFloat("_Blend", 0f);
            _corridorFill.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            _corridorFill.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _corridorFill.SetInt("_ZWrite", 0);
            _corridorFill.SetInt("_Cull", (int)CullMode.Off);
            _corridorFill.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _corridorFill.renderQueue = 2999;
            _corridorFill = Save(_corridorFill, Generated + "CorridorFill.mat");
            _haze = new Material(_edge) { name = "GreenhouseHaze" };
            _haze.SetColor("_BaseColor", new Color(.58f, .69f, .58f, .22f));
            _haze = Save(_haze, Generated + "GreenhouseHaze.mat");
            _seedHalo = Glow("SeedHalo", "halo", new Color(1.5f, 1.15f, .5f, .32f));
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
        {
            var module = Model("Environment", file, parent, new Vector3(x,y,z), Vector3.one * scale, yaw);
            if (file == "16-wall-base" || file == "12-column-tall" || file == "14-greenhouse-arch") PlaceModuleOnFloor(module, 0f);
            return module;
        }

        static void PlaceModuleOnFloor(GameObject module, float floorY)
        {
            var renderers = module.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("No geometry: " + module.name);
            float bottom = renderers.Min(r => r.bounds.min.y);
            module.transform.position += Vector3.up * (floorY - bottom);
        }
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
            rv.PodTiltAxis = Vector3.right; rv.WristAxis = Vector3.forward; rv.FingerAxis = Vector3.forward;
            rv.FingerOpenDeg = 26f; rv.FingerClosedDeg = -6f; rv.MaxReachDeg = 125f; rv.MaxReachExtension = .24f;
            // Body width is 1m in source extras; recenter the imported geometry around the flight origin.
            var bounds = new Bounds(); bool first = true;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds); }
            model.transform.position -= bounds.center;
            rv.CelebrateSparks = MakeCelebrateSparks(go.transform);
            _robot = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "Robot.prefab"); Object.DestroyImmediate(go);

            go = new GameObject("Seed");
            var seedModel = Model("Environment", "26-seed-pickup", go.transform, new Vector3(0,-.18f,0), Vector3.one * 1.3f);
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
            var seedGlow = Quad("Seed soft halo", go.transform, new Vector3(0f, 0f, .12f), .8f, _seedHalo);
            seedGlow.AddComponent<Billboard>();
            go.AddComponent<SeedSpin>();
            var light = go.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1,.7f,.28f); light.intensity = .55f; light.range = 1.1f; light.shadows = LightShadows.None;
            _seed = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "Seed.prefab"); Object.DestroyImmediate(go);
            go = Quad("RouteDot", null, Vector3.zero, .12f, _dot); go.AddComponent<Billboard>();
            _routeDot = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "RouteDot.prefab"); Object.DestroyImmediate(go);
        }

        static ParticleSystem MakeCelebrateSparks(Transform parent)
        {
            // One small soft dot and one additive URP material for the whole effect.
            var dot = new Texture2D(32, 32, TextureFormat.RGBA32, false) { name = "PollenSoftDot", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[32 * 32];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float r = new Vector2((x - 15.5f) / 15.5f, (y - 15.5f) / 15.5f).magnitude;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - r), 2f);
                    pixels[y * 32 + x] = new Color(1f, 1f, 1f, alpha);
                }
            dot.SetPixels(pixels); dot.Apply();
            dot = Save(dot, Generated + "PollenSoftDot.asset");
            var material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "CelebratePollen" };
            material.SetTexture("_BaseMap", dot); material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f); material.SetFloat("_Blend", 2f);
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); material.SetInt("_DstBlend", (int)BlendMode.One);
            material.SetInt("_SrcBlendAlpha", (int)BlendMode.One); material.SetInt("_DstBlendAlpha", (int)BlendMode.One);
            material.SetInt("_ZWrite", 0); material.SetInt("_Cull", (int)CullMode.Off);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); material.renderQueue = 3000;
            material = Save(material, Generated + "CelebratePollen.mat");

            var sparks = new GameObject("CelebrateSparks").AddComponent<ParticleSystem>();
            sparks.transform.SetParent(parent, false); sparks.transform.localPosition = new Vector3(0f, .05f, 0f);
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.loop = false; main.playOnAwake = false; main.duration = .35f;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 36;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.65f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.45f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(.025f, .055f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1.8f, 1.35f, .38f), new Color(.65f, 1.6f, 1.15f));
            main.gravityModifier = .15f;
            var emission = sparks.emission; emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28), new ParticleSystem.Burst(.18f, 8) });
            var shape = sparks.shape; shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .34f; shape.randomDirectionAmount = .3f;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(.9f, .12f), new GradientAlphaKey(.7f, .55f), new GradientAlphaKey(0f, 1f) });
            var color = sparks.colorOverLifetime; color.enabled = true; color.color = fade;
            var size = sparks.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, .15f));
            var collision = sparks.collision; collision.enabled = false;
            var particleLights = sparks.lights; particleLights.enabled = false;
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material; renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            return sparks;
        }

        static Camera CommonScene(string name, Vector3 cameraPosition)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>(); camera.tag = "MainCamera";
            camera.transform.position = cameraPosition; camera.transform.rotation = Quaternion.identity;
            camera.fieldOfView = 35; camera.nearClipPlane = .1f; camera.farClipPlane = 100;
            camera.allowHDR = true; camera.allowMSAA = true; camera.backgroundColor = new Color(238f/255f,242f/255f,226f/255f);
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
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = _reflections; RenderSettings.reflectionIntensity = .9f;
            var volume = new GameObject("Greenhouse post processing").AddComponent<Volume>(); volume.isGlobal = true; volume.sharedProfile = _volume;
            var backdrop = Quad("Greenhouse background", null, new Vector3(13,5,29), 1, _background);
            backdrop.transform.localScale = new Vector3(name == "Tutorial" ? 126f : 90f,42,1);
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
            BuildTutorialConservatory();
            var set = GameObject.Find("Conservatory corridor").transform;
            set.name = "Conservatory corner";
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
            var signs = MakeSignMenu("SignMenu", new Vector3(2.65f,4.45f,0), robot.GetComponent<RobotRig>());
            menu.Signs = signs;
            var spot = new GameObject("SettingsRobotSpot").transform; spot.position = new Vector3(2.4f,2.5f,0); menu.SettingsRobotSpot = spot;
            FinalizeConservatoryFixtures(set);
            // Keep the foreground garden outside the full vertical stack of world-space
            // menu signs, including the lowest sign in the narrow 4:3 viewport.
            foreach (Transform fixture in set)
            {
                bool foreground=fixture.name.Contains(" foreground");
                if(foreground&&fixture.position.x>=-1f&&fixture.position.x<=10.5f){fixture.position+=Vector3.left*14f;continue;}
                if (!fixture.name.StartsWith("Посадка", StringComparison.Ordinal)) continue;
                var bounds=Rostok.Gameplay.Levels.ArtFixtureGeometry.Bounds(fixture);
                if(bounds.min.z<0f && bounds.max.x>1f && bounds.min.x<9f)fixture.position+=Vector3.left*14f;
            }
            AuditFittings(set, "menu");
            RostokTutorialGeometryAudit.Validate(set, Camera.main, true);
            ValidateScene("MainMenu");
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Root + "Scenes/MainMenu.unity");
        }

        static void AuditFittings(Transform set, string name)
        {
            var report = Rostok.Gameplay.Levels.LevelWorldView.AuditSceneSupports(set, "Builds/Reports/N3-"+name+"-supports.json");
            if (report.failed != 0) throw new InvalidOperationException(name+": unsupported fixtures="+report.failed);
        }

        static void FinalizeConservatoryFixtures(Transform set)
        {
            var parts = set.Cast<Transform>().ToArray();
            foreach (var part in parts)
            {
                bool hanging = part.name == "29-lamp-hanging" || part.name.Contains("hanging-pot") || part.name == "42-vine-garland";
                if (!hanging) continue;
                var bounds = Rostok.Gameplay.Levels.ArtFixtureGeometry.Bounds(part);
                // Keep authored chains below the continuous lintel; add a visible extension.
                part.position += Vector3.up*(5.1f-bounds.max.y);
                bounds = Rostok.Gameplay.Levels.ArtFixtureGeometry.Bounds(part);
                var fixture = new GameObject("Подвес: "+part.name).transform; fixture.SetParent(set,false);
                part.SetParent(fixture,true);
                float z = bounds.center.z, x = bounds.center.x;
                if(x>44.1f)
                {
                    bool existing=set.Cast<Transform>().Any(t=>t.name=="12-column-tall"&&Mathf.Abs(t.position.x-x)<.1f);
                    if(!existing)Env("12-column-tall",set,x,0,3.5f,1.36f);
                }
                float beamZ = (z+3.5f)*.5f, span = Mathf.Abs(3.5f-z)+.25f;
                var beam = Env("13-beam-horizontal",set,x,5.35f,beamZ,1,90);
                beam.transform.localScale = new Vector3(span/3.9868f,.65f,.7f);
                // A kit beam connects each pendant's depth to the lintel over real columns.
                float[] xs = part.name == "42-vine-garland" ? new[]{bounds.min.x+.12f,bounds.max.x-.12f} : new[]{x};
                foreach (float sx in xs)
                {
                    var top = new Vector3(sx,5.43f,z);
                    var bottom = new Vector3(sx,5.08f,z);
                    AddChain(fixture, bottom, top);
                }
            }
            // Pair each rooted plant with a real tub or planting bench; no bare elevated stems.
            string[] plants = {"03-daisy-white","05-lily-cream","11-shrub-flowering","12-fern-rosette","24-lavender-cluster"};
            foreach (var plant in parts)
            {
                if (!plants.Contains(plant.name)) continue;
                var b = Rostok.Gameplay.Levels.ArtFixtureGeometry.Bounds(plant);
                Transform support = null; float nearest = .8f;
                foreach (Transform candidate in set)
                {
                    if (!candidate.name.Contains("planter") && candidate.name != "31-planting-bench") continue;
                    var c = Rostok.Gameplay.Levels.ArtFixtureGeometry.Bounds(candidate);
                    float d = Vector2.Distance(new Vector2(b.center.x,b.center.z),new Vector2(c.center.x,c.center.z));
                    if (d < nearest) { support = candidate; nearest = d; }
                }
                if (!support) support = Plant("22-planter-round",set,b.center.x,0,b.center.z,Mathf.Clamp(b.size.y*.45f,.8f,1.6f)).transform;
                var sb = Rostok.Gameplay.Levels.ArtFixtureGeometry.Bounds(support);
                plant.position += new Vector3(sb.center.x-b.center.x,sb.max.y-b.min.y-.045f,sb.center.z-b.center.z);
                // Rooted assembly is audited through its grounded tub/bench.
                var assembly = support.parent != set ? support.parent : new GameObject("Посадка в кадке / на столе").transform;
                if (assembly.parent != set) assembly.SetParent(set,false);
                support.SetParent(assembly,true); plant.SetParent(assembly,true);
            }
        }

        static void AddChain(Transform parent, Vector3 bottom, Vector3 top)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Art/Models/Environment/29-lamp-hanging.glb");
            var chainSource = source.GetComponentsInChildren<MeshRenderer>(true).First(r=>r.name.EndsWith("_Chain",StringComparison.Ordinal));
            var link = new GameObject("Видимая латунная цепь к балке",typeof(MeshFilter),typeof(MeshRenderer));
            link.transform.SetParent(parent,false);
            link.GetComponent<MeshFilter>().sharedMesh=chainSource.GetComponent<MeshFilter>().sharedMesh;
            link.GetComponent<MeshRenderer>().sharedMaterials=chainSource.sharedMaterials;
            var b=link.GetComponent<MeshRenderer>().bounds;
            link.transform.localScale=new Vector3(.55f,(top.y-bottom.y)/b.size.y,.55f);
            b=link.GetComponent<MeshRenderer>().bounds;
            link.transform.position+=new Vector3(bottom.x-b.center.x,bottom.y-b.min.y,bottom.z-b.center.z);
        }

        static LineRenderer Edge(string name, Transform parent)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var l = go.AddComponent<LineRenderer>(); l.sharedMaterial = _edge; l.startWidth = l.endWidth = .022f;
            l.startColor = l.endColor = new Color(.44f,.83f,.69f,.7f); l.numCornerVertices = 4; l.positionCount = 0; l.enabled = false;
            l.shadowCastingMode = ShadowCastingMode.Off; return l;
        }

        // The widest supported viewport is 2400 / 1080. At z=3.9 the 35-degree
        // camera sees a half-width of 11.14m. For camera centres x=2.8..29.7,
        // a 20% overscan needs x=-10.57..43.07; our modules cover -15..47m.
        // The start dock is deliberately absent: its cropped rim read as a UI artefact.
        static void BuildTutorialConservatory()
        {
            var set = new GameObject("Conservatory corridor").transform;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(.62f, .71f, .59f);
            RenderSettings.fogStartDistance = 10f;
            RenderSettings.fogEndDistance = 70f;
            for (int x = -14; x <= 46; x += 2)
            {
                // Two deeper rows retain the authored tiles without an exposed floor edge.
                for (int z = 0; z <= 3; z += 3)
                {
                    var tile = Env("01-floor-tile", set, x, -.14f, z);
                    tile.transform.localScale = new Vector3(1f, 1f, 1.5f);
                }
                Env("02-floor-border", set, x, -.19f, -1.45f);
                Env("16-wall-base", set, x, 0f, 3.8f);
                int bay = (x + 14) / 2;
                // Window assets include a cream sill at their origin. Stacking them at
                // transom height or stretching a plinth creates unsupported masonry.
                // Every bay now rises from the continuous plinth to the overhead beam.
                var window = Env("15-window-wall", set, x, 1f, 3.9f);
                window.transform.localScale = new Vector3(1f, 1.8f, 1f);
                if (bay % 6 == 0) Env("31-planting-bench", set, x, 0f, 2.9f);
                if (bay % 6 == 2)
                {
                    Env("32-seed-shelf", set, x, 0f, 3.15f, 1.15f);
                    Plant("11-shrub-flowering", set, x - .45f, .1f, 2.65f, 2f);
                }
                if (x % 4 == 0)
                {
                    Env("12-column-tall", set, x, 0f, 3.5f, 1.36f);
                    Env("29-lamp-hanging", set, x + 1f, 4.3f, 1.5f);
                    Env("42-vine-garland", set, x + 1f, 5.1f, 3.2f);
                    string planter = bay % 3 == 0 ? "23-planter-box" : "22-planter-round";
                    Plant(planter, set, x + .9f, -.03f, 2.35f, 1.3f);
                    Plant(bay % 3 == 0 ? "11-shrub-flowering" : "24-lavender-cluster",
                        set, x + .9f, .4f, 2.35f, 2.05f);
                    Plant("03-daisy-white", set, x + 1f, 1.05f, 3.25f, 1.25f);
                }
                else
                {
                    Plant("12-fern-rosette", set, x - .15f, .02f, 1.8f, 1.6f);
                    Plant("05-lily-cream", set, x + .6f, .02f, 2.15f, 1.25f);
                }
            }
            // The authored beam is 3.9868m long: a slight overlap closes each 4m
            // joint and extends the lintel beyond both camera-visible ends of the wall.
            for (int x = -10; x <= 42; x += 4)
            {
                var beam = Env("13-beam-horizontal", set, x, 5.35f, 3.5f);
                beam.transform.localScale = new Vector3(1.01f, 1f, 1f);
            }
            for (int x = -10; x <= 42; x += 8)
            {
                Env("14-greenhouse-arch", set, x, 0f, 4.2f, 1.2f);
                string hanging = x % 3 == 0 ? "20-hanging-pot-flowers"
                    : x % 3 == 1 ? "21-hanging-pot-fern" : "19-hanging-pot-ivy";
                Plant(hanging, set, x + .4f, 5.25f, 1.9f, 1.1f);
            }
            // A perpendicular wall and arch close the distant delivery end. The scenery
            // continues beyond it so no naked backdrop can enter at either screen edge.
            for (int z = 0; z <= 4; z += 2)
            {
                Env("16-wall-base", set, 37f, 0f, z, 1f, 90f);
                var endWindow = Env("15-window-wall", set, 37f, 1f, z, 1f, 90f);
                endWindow.transform.localScale = new Vector3(1f, 1.8f, 1f);
            }
            Env("14-greenhouse-arch", set, 36.8f, 0f, 1.9f, 1.2f, 90f);
            Env("32-seed-shelf", set, 34.5f, 0f, 2.8f, 1.3f, -12f);
            Plant("23-planter-box", set, 34.4f, 0f, 1.9f, 1.8f);
            Plant("11-shrub-flowering", set, 34.4f, .65f, 1.9f, 2.5f);
            AddConservatoryHaze(set);
            // Large, shaded leaves close to the lens form a readable foreground layer.
            // Their upper silhouettes stay below the station robot's playable area.
            var shaded = new System.Collections.Generic.Dictionary<Material, Material>();
            for (float x = -10f; x <= 44f; x += 5.5f)
            {
                ShadeForeground(Plant("22-planter-round", set, x, -.15f, -.9f, 1.8f), shaded);
                ShadeForeground(Plant("12-fern-rosette", set, x, .43f, -.9f, 3f), shaded);
                ShadeForeground(Plant("11-shrub-flowering", set, x + .75f, -.05f, -.7f, 2f), shaded);
            }
        }

        static void ShadeForeground(GameObject plant, System.Collections.Generic.Dictionary<Material, Material> shaded)
        {
            plant.name += " foreground";
            foreach (var renderer in plant.GetComponentsInChildren<MeshRenderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var original = materials[i];
                    if (!original) continue;
                    if (!shaded.TryGetValue(original, out var dark))
                    {
                        dark = new Material(original) { name = "Foreground_" + original.name };
                        foreach (var property in new[] { "_BaseColor", "baseColorFactor", "_Color" })
                            if (dark.HasProperty(property))
                            {
                                var tint = dark.GetColor(property);
                                dark.SetColor(property, new Color(tint.r * .34f, tint.g * .42f, tint.b * .34f, tint.a));
                            }
                        dark = Save(dark, Generated + dark.name + ".mat");
                        shaded[original] = dark;
                    }
                    materials[i] = dark;
                }
                renderer.sharedMaterials = materials;
            }
        }

        static void AddConservatoryHaze(Transform parent)
        {
            // Vertex alpha creates a soft band around the wall / painted-background join.
            float[] heights = { 4.35f, 4.9f, 5.5f, 6.15f, 7.1f };
            float[] alpha = { 0f, .45f, 1f, .55f, 0f };
            var vertices = new Vector3[heights.Length * 2];
            var colors = new Color[vertices.Length];
            var triangles = new int[(heights.Length - 1) * 6];
            for (int row = 0; row < heights.Length; row++)
            {
                vertices[row * 2] = new Vector3(-15f, heights[row], 3.1f);
                vertices[row * 2 + 1] = new Vector3(47f, heights[row], 3.1f);
                colors[row * 2] = colors[row * 2 + 1] = new Color(1f, 1f, 1f, alpha[row]);
                if (row == heights.Length - 1) continue;
                int t = row * 6, v = row * 2;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            var mesh = new Mesh { name = "GreenhouseHazeBand", vertices = vertices, colors = colors, triangles = triangles };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mesh = Save(mesh, Generated + "GreenhouseHazeBand.asset");
            var haze = new GameObject("Soft wall to background transition", typeof(MeshFilter), typeof(MeshRenderer));
            haze.transform.SetParent(parent, false);
            haze.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = haze.GetComponent<MeshRenderer>(); renderer.sharedMaterial = _haze;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        }

        static void BuildTutorial()
        {
            var camera = CommonScene("Tutorial", new Vector3(2.8f,3.8f,-12f));
            var follow = camera.gameObject.AddComponent<FollowCamera>(); follow.Offset = new Vector3(2.8f,0,-12f); follow.BaseY = 3.8f; follow.VerticalFollow = 0;
            var ui = UI("Level"); var level = ui.gameObject.AddComponent<TutorialController>();
            BuildTutorialConservatory();
            var robot = (GameObject)PrefabUtility.InstantiatePrefab(_robot); robot.transform.position = new Vector3(0,2.4f,0);
            level.Robot = robot.GetComponent<RobotRig>(); level.Camera = follow; level.SeedPrefab = _seed; level.CarriedSeedPrefab = _carriedSeed;
            level.DifficultySigns = MakeSignMenu("DifficultySigns", new Vector3(33f,3.65f,-1f), null);
            var marker = Quad("TargetMarker",null,new Vector3(0,3.6f,-.15f),1.2f,_halo); marker.AddComponent<Billboard>(); level.TargetMarker = marker.transform;
            var corridor = new GameObject("Corridor").AddComponent<CorridorView>(); corridor.Depth = .25f;
            corridor.DotPrefab = _routeDot;
            corridor.TopEdge = Edge("TopEdge",corridor.transform); corridor.BottomEdge = Edge("BottomEdge",corridor.transform);
            corridor.TopGlow = Edge("TopGlow",corridor.transform); corridor.BottomGlow = Edge("BottomGlow",corridor.transform);
            var fill = new GameObject("Soft mint corridor", typeof(MeshFilter), typeof(MeshRenderer)); fill.transform.SetParent(corridor.transform, false);
            corridor.Fill = fill.GetComponent<MeshFilter>(); fill.GetComponent<MeshRenderer>().sharedMaterial = _corridorFill;
            fill.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            fill.GetComponent<MeshRenderer>().receiveShadows = false;
            level.Corridor = corridor;
            var receiver = new GameObject("Receiver"); receiver.transform.position = new Vector3(26.9f,1.7f,0);
            receiver.transform.SetParent(GameObject.Find("Conservatory corridor").transform, true);
            var receiverModel = Env("23-seed-receiver",receiver.transform,0,0,0,.8f);
            var pedestal = Env("11-column-short", receiver.transform, 0, -1.7f, 0);
            var pedestalBounds = Rostok.Gameplay.Levels.ArtFixtureGeometry.Bounds(pedestal.transform);
            pedestal.transform.localScale = new Vector3(2.4f, 1.7f/pedestalBounds.size.y, 2.4f);
            PlaceModuleOnFloor(pedestal, 0);
            Rostok.Gameplay.Levels.ArtFixtureGeometry.SeatReceiver(receiverModel.transform, pedestal.transform);
            var stand = receiver.AddComponent<Rostok.Gameplay.Levels.ReceiverPedestalSupport>();
            stand.ReceiverModel=receiverModel.transform;stand.Pedestal=pedestal.transform;stand.Refresh();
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
            FinalizeConservatoryFixtures(GameObject.Find("Conservatory corridor").transform);
            AuditFittings(GameObject.Find("Conservatory corridor").transform, "tutorial");
            RostokTutorialGeometryAudit.Validate(setRoot: GameObject.Find("Conservatory corridor").transform, camera: camera);
            ValidateScene("Tutorial");
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Root + "Scenes/Tutorial.unity");
        }

        static SignMenu MakeSignMenu(string name, Vector3 topPosition, RobotRig robot)
        {
            var menu = new GameObject(name).AddComponent<SignMenu>();
            menu.gameObject.AddComponent<MenuSignPointerInput>();
            var top = new GameObject("Top").transform; top.SetParent(menu.transform, false); top.position = topPosition;
            menu.Top = top; menu.SignPrefab = _sign; menu.Spacing = 1.02f; menu.Robot = robot;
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
