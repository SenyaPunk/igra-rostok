using NUnit.Framework;
using Rostok.Core;
using Rostok.UI;
using UnityEngine.UIElements;
using UnityEngine;

namespace Rostok.Tests
{
    public sealed class ChannelGaugesTests
    {
        [Test]
        public void RoomGaugeUsesThePrecisionIntensityForBothChannels()
        {
            var view = new ChannelGaugesView();
            var signal = new ProcessedSignal(.71f, .86f, true, true, ControlState.Both, .4f, .6f);
            view.SetPrecisionMode(true);
            view.Refresh(signal, new ChannelSettings { Threshold1 = .3f, Threshold2 = .5f });

            AssertGauge(view, "gauge--up", 40f, "40%", DisplayStyle.None);
            AssertGauge(view, "gauge--down", 60f, "60%", DisplayStyle.None);
        }

        [Test]
        public void LeavingRoomRestoresAmplitudeAndActivationThreshold()
        {
            var view = new ChannelGaugesView();
            var signal = new ProcessedSignal(.71f, .86f, true, true, ControlState.Both, .4f, .6f);
            view.SetPrecisionMode(true);
            view.SetPrecisionMode(false);
            view.Refresh(signal, new ChannelSettings { Threshold1 = .3f, Threshold2 = .5f });

            AssertGauge(view, "gauge--up", 71f, "71%", DisplayStyle.Flex);
            AssertGauge(view, "gauge--down", 86f, "86%", DisplayStyle.Flex);

        }

        [TestCase(0f)]
        [TestCase(.03f)]
        [TestCase(.1f)]
        [TestCase(.5f)]
        [TestCase(1f)]
        public void LiquidKeepsCircularEndsAndFitsTheTube(float level)
        {
            foreach (float width in new[] { 64f, 132f })
            {
                var size = new Vector2(width, 500f);
                var bounds = CapsuleGaugeVisual.LiquidBounds(size, level);
                Assert.That(bounds.width, Is.EqualTo(width));
                Assert.That(bounds.height, Is.GreaterThanOrEqualTo(width));
                Assert.That(bounds.yMax, Is.EqualTo(size.y).Within(.001f));
                Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(0f));
                Assert.That(CapsuleGaugeVisual.LevelAtY(size, bounds.yMin), Is.EqualTo(level).Within(.001f));
            }
        }

        [Test]
        public void EmptyLiquidIsRoundAndFullLiquidReachesTheTop()
        {
            var size = new Vector2(132f, 500f);
            var empty = CapsuleGaugeVisual.LiquidBounds(size, 0f);
            Assert.That(empty.width, Is.EqualTo(empty.height));
            Assert.That(CapsuleGaugeVisual.LiquidBounds(size, 1f).yMin, Is.EqualTo(0f));
            var band = CapsuleGaugeVisual.BandBounds(size, .45f, .60f);
            Assert.That(band.height, Is.GreaterThanOrEqualTo(band.width));
            Assert.That(band.yMin, Is.EqualTo(CapsuleGaugeVisual.LiquidBounds(size, .60f).yMin).Within(.001f));
            Assert.That(band.yMax, Is.EqualTo(CapsuleGaugeVisual.LiquidBounds(size, .45f).yMin).Within(.001f));
        }

        [Test]
        public void ForceModeHighlightsOnlyItsChannelAndCanBeCleared()
        {
            var view = new ChannelGaugesView();
            view.SetForceContext(2, "Хват");
            var first = view.Q<VisualElement>(className: "gauge--up");
            var second = view.Q<VisualElement>(className: "gauge--down");
            Assert.IsTrue(first.ClassListContains("gauge--force-muted"));
            Assert.IsTrue(second.ClassListContains("gauge--force-active"));
            Assert.That(second.Q<Label>(className: "gauge__mode").style.display.value, Is.EqualTo(DisplayStyle.None));
            view.SetReleaseCue(2);
            Assert.That(second.Q<Label>(className: "gauge__mode").text, Is.EqualTo(ControlTerms.ReleaseHand));
            view.SetReleaseCue(0);
            view.SetForceContext(0, null);
            Assert.IsFalse(first.ClassListContains("gauge--force-muted"));
            Assert.IsFalse(second.ClassListContains("gauge--force-active"));
            Assert.That(second.Q<Label>(className: "gauge__mode").style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        static void AssertGauge(ChannelGaugesView view, string channel, float level, string label, DisplayStyle threshold)
        {
            var gauge = view.Q<VisualElement>(className: channel);
            Assert.That(gauge.Q<CapsuleGaugeVisual>(className: "gauge__fill").Level,
                Is.EqualTo(level / 100f).Within(.001f));
            Assert.That(gauge.Q<Label>(className: "gauge__value").text, Is.EqualTo(label));
            Assert.That(gauge.Q<VisualElement>(className: "gauge__threshold").style.display.value, Is.EqualTo(threshold));
        }
    }
}
