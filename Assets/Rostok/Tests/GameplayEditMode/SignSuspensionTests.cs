using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class SignSuspensionTests
    {
        MenuSign _sign;

        [SetUp]
        public void SetUp()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/MenuSign.prefab");
            Assert.That(prefab, Is.Not.Null, "Run RostokSceneBuilder.BuildAll before the tests.");
            _sign = Object.Instantiate(prefab).GetComponent<MenuSign>();
            _sign.BreezeDeg = 0f;
            _sign.ResetMotion();
        }

        [TearDown]
        public void TearDown()
        {
            if (_sign) Object.DestroyImmediate(_sign.gameObject);
        }

        [Test]
        public void SproutAndDecorativeParts_DoNotCastShadows()
        {
            _sign.DisableDecorativeShadows();
            Assert.That(_sign.Sprout.GetComponentsInChildren<Renderer>(true), Is.Not.Empty);
            foreach (var renderer in _sign.Sprout.GetComponentsInChildren<Renderer>(true))
                Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), renderer.name);
            foreach (var part in new[] { _sign.Lock, _sign.RopeLeft, _sign.RopeRight, _sign.HookLeft,
                _sign.HookRight, _sign.AttachLeft, _sign.AttachRight, _sign.SupportRing })
                foreach (var renderer in part.GetComponentsInChildren<Renderer>(true))
                    Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), renderer.name);
        }

        [Test]
        public void Sprout_IgnoresNavigationThresholdAndGrowsWithoutSnapping()
        {
            _sign.SetSelected(true);
            _sign.SetProgress(.06f, false);
            for (int i = 0; i < 60; i++) _sign.AdvanceMotion(1f / 60f, i / 60f);
            Assert.That(_sign.Sprout.localScale.x, Is.Zero);
            _sign.SetProgress(1f, false);
            _sign.AdvanceMotion(1f / 60f, 1f);
            Assert.That(_sign.Sprout.localScale.x, Is.InRange(.001f, .1f));
            for (int i = 0; i < 15; i++) _sign.AdvanceMotion(1f / 60f, 1f + i / 60f);
            Assert.That(_sign.Sprout.localScale.x, Is.EqualTo(1f).Within(.00001f));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void Sprout_PreviousSelectionShrinksToZeroInPointTwoSeconds(int fps)
        {
            _sign.SetSelected(true);
            _sign.SetProgress(1f, false);
            for (int i = 0; i < fps; i++) _sign.AdvanceMotion(1f / fps, i / (float)fps);
            _sign.SetSelected(false);
            float previous = _sign.Sprout.localScale.x;
            Assert.That(previous, Is.EqualTo(1f).Within(.00001f));
            for (int i = 0; i < fps / 5; i++)
            {
                _sign.AdvanceMotion(1f / fps, 1f + i / (float)fps);
                float current = _sign.Sprout.localScale.x;
                Assert.That(current, Is.LessThanOrEqualTo(previous));
                if (i == 0) Assert.That(current, Is.GreaterThan(.8f));
                previous = current;
            }
            Assert.That(_sign.Sprout.localScale.x, Is.EqualTo(0f).Within(.00001f));
        }

        [Test]
        public void Sprout_ConfirmationDoesNotSkipGrowthAnimation()
        {
            _sign.SetSelected(true);
            _sign.Confirmed();
            _sign.AdvanceMotion(1f / 60f, 0f);
            Assert.That(_sign.Sprout.localScale.x, Is.InRange(.001f, .1f));
        }

        [Test]
        public void AuthoredSuspension_KeepsHooksFixedAndBothRopeEndsAttached()
        {
            Assert.That(_sign.Board.parent, Is.EqualTo(_sign.SwingPivot));
            Assert.That(_sign.HookLeft.IsChildOf(_sign.SwingPivot), Is.False);
            Assert.That(_sign.HookRight.IsChildOf(_sign.SwingPivot), Is.False);
            Assert.That(_sign.RopeLeft.parent, Is.EqualTo(_sign.transform));
            Assert.That(_sign.RopeRight.parent, Is.EqualTo(_sign.transform));
            Assert.That(_sign.ChainLength, Is.EqualTo(.40f).Within(.0001f));
            var leftHook = _sign.HookLeft.position;
            var rightHook = _sign.HookRight.position;
            _sign.Confirmed(_sign.transform.position - Vector3.right);
            for (int i = 0; i < 720; i++)
            {
                if (i == 360) _sign.Locked();
                _sign.AdvanceMotion(1f / 120f, i / 120f);
                Assert.That(_sign.RopeGapL, Is.LessThan(.001f), "left rope at frame " + i);
                Assert.That(_sign.RopeGapR, Is.LessThan(.001f), "right rope at frame " + i);
                Assert.That(_sign.HookLeft.position, Is.EqualTo(leftHook));
                Assert.That(_sign.HookRight.position, Is.EqualTo(rightHook));
                Assert.That(Mathf.Abs(_sign.TiltDegrees), Is.LessThanOrEqualTo(2.5001f));
                Assert.That(Mathf.Abs(_sign.TwistDegrees), Is.LessThanOrEqualTo(2.5001f));
            }
        }

        [Test]
        public void SidewaysImpulse_TranslatesBoardWithoutRollingItsFace()
        {
            _sign.Push(.6f);
            for (int i = 0; i < 360; i++)
            {
                _sign.AdvanceMotion(1f / 120f, i / 120f);
                Assert.That(Vector3.Dot(_sign.Board.up, _sign.transform.up), Is.GreaterThan(.999999f));
                float lengthL = Vector3.Distance(_sign.HookLeft.position, _sign.AttachLeft.position);
                float lengthR = Vector3.Distance(_sign.HookRight.position, _sign.AttachRight.position);
                float expected = _sign.ChainLength * Mathf.Abs(_sign.transform.lossyScale.y);
                Assert.That(lengthL, Is.EqualTo(expected).Within(.00001f));
                Assert.That(lengthR, Is.EqualTo(expected).Within(.00001f));
            }
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void Selection_HasGentleAmplitudePendulumPeriodAndDamping(int fps)
        {
            _sign.SetSelected(true);
            var rising = new List<float>();
            float peak = 0f, tail = 0f, previous = 0f;
            for (int i = 0; i < fps * 6; i++)
            {
                float time = (i + 1f) / fps;
                _sign.AdvanceMotion(1f / fps, time);
                float angle = _sign.SwingDegrees;
                peak = Mathf.Max(peak, Mathf.Abs(angle));
                if (time >= 4f) tail = Mathf.Max(tail, Mathf.Abs(angle));
                if (i > 0 && previous < 0f && angle >= 0f) rising.Add(time);
                previous = angle;
            }
            Assert.That(peak, Is.InRange(2f, 3.5f));
            Assert.That(rising.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(rising[1] - rising[0], Is.InRange(1f, 1.4f));
            Assert.That(tail / peak, Is.LessThan(.30f));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void Grab_HasVisibleButLimitedRopeSwing(int fps)
        {
            _sign.Confirmed(_sign.transform.position - Vector3.right);
            float peak = 0f;
            for (int i = 0; i < fps * 4; i++)
            {
                _sign.AdvanceMotion(1f / fps, (i + 1f) / fps);
                peak = Mathf.Max(peak, Mathf.Abs(_sign.SwingDegrees));
            }
            Assert.That(peak, Is.InRange(6f, 10f));
        }

        [TestCase(.82f, 1.02f)]
        [TestCase(.697f, .867f)]
        public void Grab_KeepsBoardClearOfTheNextBracket(float scale, float spacing)
        {
            _sign.transform.localScale = Vector3.one * scale;
            float nextArmTop = _sign.transform.Find("BracketArm").GetComponent<Renderer>().bounds.max.y - spacing;
            _sign.Confirmed(_sign.transform.position - Vector3.right);
            for (int i = 0; i < 720; i++)
            {
                _sign.AdvanceMotion(1f / 120f, i / 120f);
                Assert.That(_sign.Rim.bounds.min.y - nextArmTop, Is.GreaterThan(.005f),
                    "clearance at frame " + i + ", scale=" + scale);
            }
        }

        [Test]
        public void SupportSegments_JoinAtNextArmAndLastFlangeTouchesFloor()
        {
            _sign.transform.position = new Vector3(2f, 3f, 1f);
            _sign.ConfigureSupport(1.02f, false, 0f);
            float top = _sign.transform.TransformPoint(new Vector3(0f, _sign.SwingPivot.localPosition.y + .05f, 0f)).y;
            Assert.That(_sign.SupportPost.TransformPoint(Vector3.down).y, Is.EqualTo(top - 1.02f).Within(.00001f));
            Assert.That(_sign.SupportFoot.gameObject.activeSelf, Is.False);
            _sign.ConfigureSupport(1.02f, true, 0f);
            Assert.That(_sign.SupportPost.TransformPoint(Vector3.down).y, Is.EqualTo(0f).Within(.00001f));
            Assert.That(_sign.SupportFoot.gameObject.activeSelf, Is.True);
            Assert.That(_sign.SupportFoot.GetComponent<Renderer>().bounds.min.y, Is.EqualTo(0f).Within(.00001f));
        }
    }
}
