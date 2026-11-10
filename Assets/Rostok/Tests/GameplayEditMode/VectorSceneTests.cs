using System;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.Tests
{
    public sealed class VectorSceneTests
    {
        const string Json = "{\"size\":[640,360],\"duration\":2,\"loop\":false,\"layers\":[{\"id\":\"robot\",\"svg\":\"a.svg\",\"pivot\":[120,180]},{\"id\":\"claw\",\"svg\":\"b.svg\",\"parent\":\"robot\",\"pivot\":[120,205]}],\"tracks\":[{\"layer\":\"robot\",\"prop\":\"x\",\"keys\":[[0,0],[2,100,\"in\"]]},{\"layer\":\"claw\",\"prop\":\"rot\",\"keys\":[[0,0],[2,20]]}],\"caption\":[[0,\"Первая\"],[1,\"Вторая\"]],\"params\":{\"width\":{\"layer\":[\"robot\",\"claw\"],\"prop\":\"y\",\"values\":{\"soft\":[-40,40],\"normal\":[0,0],\"precise\":[24,-24]}},\"visible\":{\"layer\":[\"claw\"],\"prop\":\"opacity\",\"values\":{\"off\":[-1],\"on\":[0]}}}}";
        VectorSceneAsset _asset;
        VectorScenePlayer _player;
        [SetUp] public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<VectorSceneAsset>(); _asset.json = Json;
            _player = new VectorScenePlayer { AutoAdvance = false }; _player.Load(_asset);
        }
        [TearDown] public void TearDown() { _player.Pause(); UnityEngine.Object.DestroyImmediate(_asset); }
        [TestCase("linear", .25f)] [TestCase("in", .015625f)] [TestCase("out", .578125f)]
        [TestCase("inOut", .0625f)] [TestCase("step", 0f)]
        public void CubicEase(string ease, float expected) => Assert.That(VectorSceneData.Ease(.25f, ease), Is.EqualTo(expected).Within(.00001));
        [Test] public void EaseBelongsToDestinationAndClampsAtEndpoints()
        {
            _player.Seek(1); Assert.That(_player.Value("robot", "x"), Is.EqualTo(12.5f));
            _player.Seek(8); Assert.That(_player.Value("robot", "x"), Is.EqualTo(100));
            _player.Seek(-1); Assert.That(_player.Value("robot", "x"), Is.Zero);
            Assert.That(VectorSceneData.Ease(1, "step"), Is.EqualTo(1));
        }
        [Test] public void ParentIsActualFullCanvasElementWithIndependentPivot()
        {
            var parent = _player.Layer("robot"); var child = _player.Layer("claw");
            Assert.That(child.parent, Is.SameAs(parent));
            Assert.That(child.style.width.value.value, Is.EqualTo(640));
            Assert.That(child.style.transformOrigin.value.y.value, Is.EqualTo(205));
            _player.Seek(1);
            Assert.That(parent.style.translate.value.x.value, Is.EqualTo(12.5f));
            Assert.That(child.style.rotate.value.angle.value, Is.EqualTo(10));
            Assert.That(child.style.translate.value.x.value, Is.Zero, "Parent motion must not be applied twice");
        }
        [Test] public void ParametersBlendForPointFourSecondsAndCanReverseWithoutJump()
        {
            Assert.That(_player.SetParameter("width", "soft"), Is.True);
            _player.Advance(.1f); Assert.That(_player.Value("robot", "y"), Is.EqualTo(-2.5f).Within(.001));
            _player.SetParameter("width", "precise"); Assert.That(_player.Value("robot", "y"), Is.EqualTo(-2.5f).Within(.001));
            _player.Advance(.4f); Assert.That(_player.Value("robot", "y"), Is.EqualTo(24));
            Assert.That(_player.Value("claw", "y"), Is.EqualTo(-24));
            Assert.That(_player.SetParameter("width", "missing"), Is.False);
        }
        [Test] public void OpacityParameterUsesDeltaToDefaultOne()
        {
            _player.SetParameter("visible", "off", true); Assert.That(_player.Value("claw", "opacity"), Is.Zero);
            _player.SetParameter("visible", "on"); _player.Advance(.2f);
            Assert.That(_player.Value("claw", "opacity"), Is.EqualTo(.5f).Within(.001));
        }
        [Test] public void OnceEndsExactlyOnceAndUsesUnscaledAdvance()
        {
            float before = Time.timeScale; int done = 0; _player.Completed += () => done++;
            try { Time.timeScale = 0; _player.Advance(4); _player.Advance(4); Assert.That(done, Is.EqualTo(1)); Assert.That(_player.Elapsed, Is.EqualTo(2)); }
            finally { Time.timeScale = before; }
        }
        [Test] public void LoopWrapsLargeDeltaWithoutCompletion()
        {
            int done = 0; _player.Completed += () => done++; _player.Loop = true; _player.Advance(5);
            Assert.That(_player.Elapsed, Is.EqualTo(1)); Assert.That(done, Is.Zero); Assert.That(_player.Caption, Is.EqualTo("Вторая"));
        }
        [Test] public void PauseStopsTimelineButParametersStillFinish()
        {
            _player.Pause(); _player.SetParameter("width", "soft"); _player.Advance(1);
            Assert.That(_player.Elapsed, Is.Zero); Assert.That(_player.Value("robot", "y"), Is.EqualTo(-40));
        }
        [Test] public void InvalidParentsAndNegativeTimesAreRejected()
        {
            Assert.Throws<FormatException>(() => VectorSceneData.Parse(Json.Replace("\"parent\":\"robot\"", "\"parent\":\"claw\"")));
            Assert.Throws<FormatException>(() => VectorSceneData.Parse(Json.Replace("[2,100", "[-1,100")));
        }
        [Test] public void UnorderedKeysAreNormalizedByTime()
        {
            var json = Json.Replace("[0,0],[2,100,\"in\"]", "[2,100,\"in\"],[0,0]");
            var data = VectorSceneData.Parse(json);
            Assert.That(data.Tracks[0].Keys[0].Time, Is.Zero);
            Assert.That(VectorSceneData.Evaluate(data.Tracks[0].Keys, 1), Is.EqualTo(12.5f));
        }
        [Test] public void TimelinePoseDoesNotDependOnFrameRate()
        {
            _player.Loop = true;
            for (int frame = 0; frame < 75; frame++) _player.Advance(1f / 60);
            float slow = _player.Value("robot", "x");
            _player.Seek(0);
            for (int frame = 0; frame < 150; frame++) _player.Advance(1f / 120);
            Assert.That(_player.Elapsed, Is.EqualTo(1.25f).Within(.0001));
            Assert.That(_player.Value("robot", "x"), Is.EqualTo(slow).Within(.001));
        }
        [Test] public void ReloadClearsParametersAndPreviousLayers()
        {
            _player.SetParameter("width", "soft", true); _player.Load(_asset);
            Assert.That(_player.Value("robot", "y"), Is.Zero);
            Assert.That(_player.Layer("robot").childCount, Is.EqualTo(1));
        }
        [Test] public void EqualTimeKeysResetInstantlyToLastValue()
        {
            var keys = new[] { new VectorSceneData.Key { Time = 0, Value = 0 },
                new VectorSceneData.Key { Time = 1, Value = 100, Ease = "linear" },
                new VectorSceneData.Key { Time = 1, Value = 0, Ease = "step" },
                new VectorSceneData.Key { Time = 2, Value = 100, Ease = "linear" } };
            Assert.That(VectorSceneData.Evaluate(keys, .5f), Is.EqualTo(50));
            Assert.That(VectorSceneData.Evaluate(keys, 1), Is.Zero);
            Assert.That(VectorSceneData.Evaluate(keys, 1.5f), Is.EqualTo(50));
        }
        [Test] public void CaptionTokensFollowControlTerms()
        {
            var before = Rostok.Core.ControlTerms.Current;
            try
            {
                Rostok.Core.ControlTerms.Current = Rostok.Core.ControlTerms.Pattern;
                Assert.That(HintText.Resolve("{BothVerb} — держись за крюк"), Does.StartWith(before == Rostok.Core.ControlTerms.Pattern ? before.BothVerb : Rostok.Core.ControlTerms.Pattern.BothVerb));
                Assert.That(LevelIntroCard.SceneId("seed-hall", true), Is.EqualTo("intro_seed_hall_hover"));
                Assert.That(LevelIntroCard.SceneId("water", true), Is.EqualTo("intro_water"));
                Assert.That(LevelIntroCard.SceneId("water-channels", true), Is.EqualTo("intro_water"));
                Assert.That(LevelIntroCard.SceneId("greenhouse-heart", false), Is.EqualTo("intro_heart"));
            }
            finally { Rostok.Core.ControlTerms.Current = before; }
        }
        [TestCase(0, "Держи подсвеченную колбу в светлой полосе")]
        [TestCase(1, "Держи подсвеченную колбу в светлой полосе")]
        [TestCase(2, "Держи подсвеченную колбу в светлой полосе")]
        [TestCase(3, "Держи подсвеченную колбу в светлой полосе")]
        public void RoomCaptionsUseActualModeEntryCommand(int mode, string expected)
        {
            var before = Rostok.Core.ControlTerms.Current;
            try
            {
                var choices = new[] { Rostok.Core.ControlTerms.Emg, Rostok.Core.ControlTerms.Pattern,
                    Rostok.Core.ControlTerms.Pattern2, Rostok.Core.ControlTerms.EmgMoving };
                Rostok.Core.ControlTerms.Current = choices[mode];
                foreach (string scene in new[] { "intro_seed_hall", "intro_seed_hall_hover", "intro_heart" })
                {
                    var asset = Resources.Load<VectorSceneAsset>("Hints/Scenes/" + scene);
                    Assert.That(asset, Is.Not.Null, scene);
                    var data = VectorSceneData.Parse(asset.json);
                    string caption = HintText.Resolve(data.CaptionAt(1.6f), scene);
                    Assert.That(caption, Is.EqualTo(expected), scene);
                    Assert.That(caption, Does.Not.Contain("капсул"), "Watering must not refer to a seed capsule");
                }
                foreach (string scene in new[] { "intro_seed_hall", "intro_water", "intro_heart" })
                {
                    var asset = Resources.Load<VectorSceneAsset>("Hints/Scenes/" + scene);
                    foreach (var entry in VectorSceneData.Parse(asset.json).Captions)
                    {
                        string text = HintText.Resolve(entry.Text, scene);
                        Assert.That(text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length, Is.LessThanOrEqualTo(10), scene + ": " + text);
                        if (mode == 1 || mode == 2) Assert.That(text, Does.Not.Contain("мышц"), scene);
                    }
                }
            }
            finally { Rostok.Core.ControlTerms.Current = before; }
        }
        [TestCase("lesson_band", "g1_fill", 260f)]
        [TestCase("lesson_both", "g1_fill", 260f)]
        [TestCase("intro_heart", "g1_fill", 552f)]
        [TestCase("lesson_deliver", "g_fill", -252f)]
        [TestCase("intro_seed_hall", "g_fill", -500f)]
        public void MirroringKeepsGaugeAtAuthoredOppositeMargin(string scene, string layer, float shift)
        {
            Assert.That(_player.Load(scene), Is.True);
            _player.ConfigureGaugeSide(1);
            float original = _player.Layer(layer).style.translate.value.x.value;
            _player.ConfigureGaugeSide(1, true);
            Assert.That(_player.Layer(layer).style.translate.value.x.value, Is.EqualTo(original + shift).Within(.001));
            _player.ConfigureGaugeSide(1);
            Assert.That(_player.Layer(layer).style.translate.value.x.value, Is.EqualTo(original).Within(.001));
        }
        [TestCase(1, "g1_fill", "g2_fill")]
        [TestCase(2, "g2_fill", "g1_fill")]
        public void StrengthSchemaRepeatsOnlyTheWorkingChannel(int channel, string active, string inactive)
        {
            var caption = new Rostok.UI.LessonCaptionView();
            caption.Show(2, 5, "Сила", "Держи в полосе", "band");
            caption.UpdateAction("Кольцо", "Держи в полосе", channel);
            caption.Diagram.Advance(.8f);
            Assert.That(caption.Diagram.Value(active, "sy"), Is.GreaterThan(.45f));
            Assert.That(caption.Diagram.Value(inactive, "sy"), Is.LessThan(.05f));
            caption.Diagram.Advance(channel == 1 ? 2.5f : 2.4f);
            Assert.That(caption.Diagram.Value(active, "sy"), Is.GreaterThan(.45f));
            Assert.That(caption.Diagram.Value(inactive, "sy"), Is.LessThan(.05f));
            caption.Diagram.Pause();
        }
        [Test] public void StrengthChannelChangeDoesNotExchangeGaugeNumbers()
        {
            var before = Rostok.Core.ControlTerms.GaugeMirrored;
            try
            {
                Rostok.Core.ControlTerms.GaugeMirrored = false;
                var caption = new Rostok.UI.LessonCaptionView();
                caption.Show(2, 5, "Сила", "Держи в полосе", "band");
                caption.UpdateAction("Кольцо 3", "Держи в полосе", 2);
                Assert.That(caption.Diagram.Layer("g1_front").style.translate.value.x.value, Is.Zero);
                Assert.That(caption.Diagram.Layer("g2_front").style.translate.value.x.value, Is.Zero);
                caption.Diagram.Pause();
            }
            finally { Rostok.Core.ControlTerms.GaugeMirrored = before; }
        }
        [Test] public void SyncedAssetsLoadWithVectorDrawingsAndAllParameters()
        {
            var assets = Resources.LoadAll<VectorSceneAsset>("Hints/Scenes"); Assert.That(assets, Is.Not.Empty);
            foreach (var asset in assets)
            {
                _player.Load(asset);
                Assert.That(asset.drawings.All(d => d.vector != null || d.raster != null), Is.True, asset.name);
                foreach (var drawing in asset.drawings)
                {
                    if (!drawing.vector) continue;
                    var serialized = new UnityEditor.SerializedObject(drawing.vector);
                    var size = serialized.FindProperty("size").vector2Value;
                    if (serialized.FindProperty("settings").arraySize > 0) Assert.That(serialized.FindProperty("atlas").objectReferenceValue, Is.Not.Null, asset.name + "/" + drawing.path + " gradient atlas");
                    // Validate the importer against the authored SVG. Canvas mismatches in
                    // source art are reported separately, without changing the illustration.
                    string svg = File.ReadAllText("Assets/Rostok/Art/Vector/scenes/" + asset.name + "/" + drawing.path);
                    var box = Regex.Match(svg, "viewBox=\"([^\"]+)\"").Groups[1].Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                    var authored = new Vector2(float.Parse(box[2], CultureInfo.InvariantCulture), float.Parse(box[3], CultureInfo.InvariantCulture));
                    Assert.That(size, Is.EqualTo(authored), asset.name + "/" + drawing.path + " must retain the whole SVG canvas");
                }
                foreach (var parameter in _player.Scene.Params)
                    foreach (var value in parameter.Value.Values.Keys) Assert.That(_player.SetParameter(parameter.Key, value, true), Is.True);
            }
        }
    }
}
