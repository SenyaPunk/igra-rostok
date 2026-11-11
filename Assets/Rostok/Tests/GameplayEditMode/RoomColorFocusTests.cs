using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class RoomColorFocusTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static object Field(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);

        [TestCase(.96f, .93f, .76f, 1f)]
        [TestCase(.83f, .65f, .28f, .4f)]
        [TestCase(.25f, .43f, .3f, .17f)]
        public void SceneryGetsQuieterWhileKeepingTransparency(float r, float g, float b, float alpha)
        {
            var original = new Color(r, g, b, alpha);
            Color quiet = RoomColorFocus.Background(original);
            Assert.That(quiet.grayscale, Is.LessThan(original.grayscale * .8f));
            Assert.That(Mathf.Max(quiet.r, quiet.g, quiet.b) - Mathf.Min(quiet.r, quiet.g, quiet.b),
                Is.LessThan(Mathf.Max(r, g, b) - Mathf.Min(r, g, b)));
            Assert.That(quiet.a, Is.EqualTo(alpha));
        }

        [Test]
        public void GradingClonesOnlySceneryAndPreservesSharedMechanicMaterials()
        {
            var root = new GameObject("room color separation test");
            var world = root.AddComponent<LevelWorldView>();
            var scenery = new GameObject("scenery").transform; scenery.SetParent(root.transform);
            var mechanics = new GameObject("mechanics").transform; mechanics.SetParent(root.transform);
            typeof(LevelWorldView).GetField("_scenery", Private).SetValue(world, scenery);
            typeof(LevelWorldView).GetField("_mechanics", Private).SetValue(world, mechanics);
            var source = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            source.color = new Color(.83f, .65f, .28f, .4f);
            source.EnableKeyword("_EMISSION");
            source.SetColor("_EmissionColor", new Color(2, 1, .2f));
            Color original = source.color, emission = source.GetColor("_EmissionColor");
            Renderer Cube(Transform parent)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); cube.transform.SetParent(parent);
                var renderer = cube.GetComponent<Renderer>(); renderer.sharedMaterial = source; return renderer;
            }
            var background = Cube(scenery); var second = Cube(scenery); var target = Cube(mechanics);
            try
            {
                var apply = typeof(LevelWorldView).GetMethod("QuietBackground", Private);
                apply.Invoke(world, null);
                var graded = background.sharedMaterial;
                Assert.That(graded, Is.Not.SameAs(source));
                Assert.That(second.sharedMaterial, Is.SameAs(graded), "Keep scenery batchable by sharing each graded material.");
                Assert.That(target.sharedMaterial, Is.SameAs(source));
                Assert.That(source.color, Is.EqualTo(original));
                Assert.That(source.GetColor("_EmissionColor"), Is.EqualTo(emission));
                Assert.That(Vector4.Distance(graded.color, RoomColorFocus.Background(original)), Is.LessThan(.00001f));
                Assert.That(Vector4.Distance(graded.GetColor("_EmissionColor"), emission * .55f), Is.LessThan(.00001f));
                apply.Invoke(world, null);
                Assert.That(background.sharedMaterial, Is.SameAs(graded), "Applying again must not darken the scenery twice.");
                Assert.That(((List<Material>)Field(world, "_ownedMaterials")).Count, Is.EqualTo(1));
            }
            finally
            {
                var owned = (List<Material>)Field(world, "_ownedMaterials");
                foreach (var material in owned) if (material) Object.DestroyImmediate(material);
                owned.Clear(); Object.DestroyImmediate(source); Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void SharedBackdropShaderIsNeutralUntilARoomRequestsGrading()
        {
            var material = new Material(Resources.Load<Shader>("DistantBackdrop"));
            try { Assert.That(material.GetVector("_FocusGrade"), Is.EqualTo(new Vector4(0, 1, 0, 0))); }
            finally { Object.DestroyImmediate(material); }
        }

        [UnityTest]
        public IEnumerator OnlyGameplayRoomsGradeSceneryInBothQualityModes()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Tutorial");
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(Object.FindFirstObjectByType<LevelWorldView>(), Is.Null, "Tutorial must keep its original art and grading.");
            Assert.That(GameObject.Find("Цвет комнаты"), Is.Null);
            foreach (string room in new[] { "seed-hall", "water-channels", "greenhouse-heart" })
            {
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
                LevelSession.Open(room);
                yield return new WaitForSecondsRealtime(.7f);
                var world = Object.FindFirstObjectByType<LevelWorldView>();
                var scenery = (Transform)Field(world, "_scenery");
                var mechanics = (Transform)Field(world, "_mechanics");
                var background = scenery.GetComponentsInChildren<Renderer>(true).SelectMany(renderer => renderer.sharedMaterials).Where(material => material).ToArray();
                Assert.That(background.Length, Is.GreaterThan(0));
                Assert.That(background.All(material => material.name.StartsWith("Мягкий фон / ")), Is.True, room);
                Assert.That(mechanics.GetComponentsInChildren<Renderer>(true).SelectMany(renderer => renderer.sharedMaterials)
                    .Any(material => material && material.name.StartsWith("Мягкий фон / ")), Is.False, "Mechanics must retain their own palette.");
                Assert.That(world.Robot.GetComponentsInChildren<Renderer>(true).SelectMany(renderer => renderer.sharedMaterials)
                    .Any(material => material && material.name.StartsWith("Мягкий фон / ")), Is.False, "Robot materials must remain independent.");
                MainMenuPresentationTests.SaveCameraPreview(Camera.main, room + "-focus-preview");
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.Economy);
                yield return null;
                MainMenuPresentationTests.SaveCameraPreview(Camera.main, room + "-focus-economy-preview");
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
