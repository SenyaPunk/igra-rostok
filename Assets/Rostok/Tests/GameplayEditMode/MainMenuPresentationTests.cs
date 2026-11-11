using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Rostok.Gameplay;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class MainMenuPresentationTests
    {
        [TestCase(1.33333f)] [TestCase(1.77778f)] [TestCase(2.33333f)]
        public void FramingMovesSceneRightWithoutAccumulatingOffset(float aspect)
        {
            var go = new GameObject("menu framing test");
            Material material = null;
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.aspect = aspect;
                camera.fieldOfView = 35f;
                go.transform.position = new Vector3(.4f, 2.55f, -9f);
                Vector3 point = new Vector3(2.65f, 3f, 0f);
                float before = camera.WorldToViewportPoint(point).x;
                var presentation = go.AddComponent<MainMenuPresentation>();
                typeof(MainMenuPresentation).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(presentation, null);
                material = presentation.EdgeMaterial;
                for (int i = 0; i < 30; i++) presentation.RefreshFraming();
                Assert.That(camera.WorldToViewportPoint(point).x - before, Is.EqualTo(.05f).Within(.0001f));
            }
            finally { if (material) Object.DestroyImmediate(material); Object.DestroyImmediate(go); }
        }

        [TestCase("RostokMobileRenderer")] [TestCase("RostokEconomyRenderer")]
        public void BothQualityRenderersHaveExactlyOneMenuEdgePass(string name)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Rostok/Art/Generated/" + name + ".asset");
            Assert.That(renderer.rendererFeatures.OfType<MenuEdgeRendererFeature>().Count(), Is.EqualTo(1));
            var shader = Resources.Load<Shader>("MenuEdgeBlur");
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
        }

        [Test]
        public void GameplayCameraGetsSameEdgesWithoutChangingFollowFraming()
        {
            var go = new GameObject("gameplay edge blur test");
            Material material = null;
            try
            {
                go.AddComponent<Camera>();
                go.transform.position = new Vector3(5, 3, -9);
                var follow = go.AddComponent<FollowCamera>();
                typeof(FollowCamera).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(follow, null);
                var effect = go.GetComponent<CameraEdgeBlur>();
                Assert.That(effect, Is.Not.Null);
                material = effect.EdgeMaterial;
                Assert.That(material.GetVector("_MenuEdgeParams"), Is.EqualTo(new Vector4(8f, 3.5f, .72f, 1f)));
                Assert.That(go.GetComponent<MainMenuPresentation>(), Is.Null);
                follow.Snap(new Vector3(12, 2, 0));
                Vector3 expected = go.transform.position;
                for (int i = 0; i < 30; i++) { effect.RefreshParameters(); follow.Advance(1f / 60f); }
                Assert.That(Vector3.Distance(go.transform.position, expected), Is.LessThan(.0001f), "RGB blur must not move a gameplay camera.");
            }
            finally { if (material) Object.DestroyImmediate(material); Object.DestroyImmediate(go); }
        }

        [Test]
        public void ShaderPreservesCenterAndBlursEdgesWithSeparateRgbChannels()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Pixel verification requires a graphics device.");
            const int width = 384, height = 216;
            var source = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            var material = new Material(Resources.Load<Shader>("MenuEdgeBlur"));
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            var command = new CommandBuffer { name = "Menu RGB pixel check" };
            try
            {
                var pixels = new Color[width * height];
                for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                    pixels[y * width + x] = ((x / 4) & 1) == 0 ? Color.white : new Color(.05f, .05f, .05f, 1f);
                source.SetPixels(pixels); source.Apply();
                material.SetTexture("_BlitTexture", source);
                material.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
                material.SetVector("_MenuEdgePixelSize", new Vector4(1f / width, 1f / height, (float)width / height, 0));
                material.SetVector("_MenuEdgeParams", new Vector4(8f, 3.5f, .72f, 1f));
                command.SetRenderTarget(target);
                command.SetViewport(new Rect(0, 0, width, height));
                command.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3);
                Graphics.ExecuteCommandBuffer(command);
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, width, height), 0, 0); readback.Apply();
                float centerError = 0f, edgeDifference = 0f, channelSpread = 0f;
                for (int y = height / 3; y < 2 * height / 3; y++) for (int x = 0; x < width; x++)
                {
                    var actual = readback.GetPixel(x, y);
                    // Vertical stripes are independent of the backend's texture-coordinate Y orientation.
                    float expected = pixels[y * width + x].r;
                    if (x > width / 3 && x < 2 * width / 3) centerError = Mathf.Max(centerError, Mathf.Abs(actual.r - expected));
                    if (x < width / 20)
                    {
                        edgeDifference = Mathf.Max(edgeDifference, Mathf.Abs(actual.r - expected));
                        channelSpread = Mathf.Max(channelSpread, Mathf.Abs(actual.r - actual.b));
                    }
                }
                Assert.That(centerError, Is.LessThan(.02f), "The center must remain sharp and unchanged.");
                Assert.That(edgeDifference, Is.GreaterThan(.15f), "The outer edge must actually soften, not only tint.");
                Assert.That(channelSpread, Is.GreaterThan(.05f), "The edge must have visible RGB separation.");
            }
            finally
            {
                command.Release(); RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(source); Object.DestroyImmediate(material); Object.DestroyImmediate(readback);
            }
        }

        internal static void SaveCameraPreview(Camera camera, string name)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            string preview = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/" + name + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(preview));
            var target = RenderTexture.GetTemporary(1660, 750, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(1660, 750, TextureFormat.RGB24, false);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            float oldAspect = camera.aspect;
            var menu = camera.GetComponent<MainMenuPresentation>();
            var effect = camera.GetComponent<CameraEdgeBlur>();
            try
            {
                camera.targetTexture = target;
                camera.aspect = 1660f / 750f;
                if (menu) menu.RefreshFraming();
                effect.RefreshParameters();
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1660, 750), 0, 0); image.Apply();
                File.WriteAllBytes(preview, image.EncodeToPNG());
                Assert.That(new FileInfo(preview).Length, Is.GreaterThan(10000), "Save a real render for visual inspection.");
            }
            finally
            {
                camera.targetTexture = oldTarget; camera.aspect = oldAspect;
                RenderTexture.active = oldActive;
                if (menu) menu.RefreshFraming();
                effect.RefreshParameters();
                RenderTexture.ReleaseTemporary(target); Object.Destroy(image);
            }
        }

        [UnityTest]
        public IEnumerator MenuTutorialAndEveryRoomShareRgbBlurWithoutSharingMenuFraming()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("MainMenu");
            RostokApp.Instance.Graphics.SetDiagnosticOverride(Rostok.Core.GraphicsQualityLevel.High);
            yield return new WaitForSecondsRealtime(2f);
            var presentation = Camera.main.GetComponent<MainMenuPresentation>();
            Assert.That(presentation && presentation.EdgeMaterial, Is.True);
            SaveCameraPreview(Camera.main, "main-menu-rgb-preview");
            yield return SceneManager.LoadSceneAsync("Tutorial");
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(Camera.main.GetComponent<MainMenuPresentation>(), Is.Null, "The composition shift must remain menu-only.");
            Assert.That(Camera.main.GetComponent<CameraEdgeBlur>().EdgeMaterial, Is.Not.Null);
            SaveCameraPreview(Camera.main, "tutorial-rgb-preview");
            foreach (string room in new[] { "seed-hall", "water-channels", "greenhouse-heart" })
            {
                LevelSession.Open(room);
                yield return new WaitForSecondsRealtime(.7f);
                Assert.That(Camera.main.GetComponent<MainMenuPresentation>(), Is.Null);
                var effect = Camera.main.GetComponent<CameraEdgeBlur>();
                Assert.That(effect && effect.isActiveAndEnabled && effect.EdgeMaterial, Is.True, room);
                SaveCameraPreview(Camera.main, room + "-rgb-preview");
                RostokApp.Instance.Graphics.SetDiagnosticOverride(Rostok.Core.GraphicsQualityLevel.Economy);
                yield return null;
                Assert.That(effect.EdgeMaterial.GetVector("_MenuEdgeParams"), Is.EqualTo(new Vector4(8f, 3.5f, .72f, 1f)));
                SaveCameraPreview(Camera.main, room + "-rgb-economy-preview");
                RostokApp.Instance.Graphics.SetDiagnosticOverride(Rostok.Core.GraphicsQualityLevel.High);
            }
            Rostok.UI.Hints.HintOverlay.Active?.Finish();
            yield return null;
            yield return new ExitPlayMode();
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
