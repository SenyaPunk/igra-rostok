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
            Assert.That(band.width,Is.GreaterThan(band.height));
            Assert.That(band.height-2.2f,Is.GreaterThanOrEqualTo(size.y*.12f-.00001f));
            float center=(CapsuleGaugeVisual.LiquidBounds(size,.60f).yMin+CapsuleGaugeVisual.LiquidBounds(size,.45f).yMin)*.5f;
            Assert.That(band.center.y,Is.EqualTo(center).Within(.001f));
        }

        [Test]
        public void StrengthZoneSpansTheTubeInsteadOfDrawingATargetDot()
        {
            var zone=CapsuleGaugeVisual.BandBounds(new Vector2(132f,500f),.505f,.595f,true);
            Assert.That(zone.width,Is.EqualTo(120f));
            Assert.That(zone.width,Is.GreaterThan(zone.height));
            Assert.That(zone.height-2.2f,Is.GreaterThanOrEqualTo(60f-.00001f));
            var view=new ChannelGaugesView();view.SetStrengthDirections(true);
            foreach(var band in view.Query<CapsuleGaugeVisual>(className:"gauge__band").ToList()) Assert.That(band.WideBand,Is.True);
        }
        [TestCase(.495f,.505f)] [TestCase(0f,.01f)] [TestCase(.99f,1f)]
        public void NarrowZonesKeepVisibleEdgesAcrossTubeSizes(float min,float max)
        {
            foreach(float width in new[]{64f,132f}) foreach(float height in new[]{300f,500f})
            {
                var zone=CapsuleGaugeVisual.BandBounds(new Vector2(width,height),min,max);
                Assert.That(zone.height-2.2f,Is.GreaterThanOrEqualTo(height*.12f-.00001f));
                Assert.That(zone.width,Is.EqualTo(width-12f));
                Assert.That(zone.yMin,Is.GreaterThanOrEqualTo(0));Assert.That(zone.yMax,Is.LessThanOrEqualTo(height+.00001f));
            }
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

        [TestCase(false)] [TestCase(true)]
        public void StrengthDirectionsAndWorkingBandFollowThePhysicalLayout(bool mirrored)
        {
            bool before=ControlTerms.GaugeMirrored;
            try
            {
                ControlTerms.GaugeMirrored=mirrored;
                var view=new ChannelGaugesView();
                view.SetStrengthDirections(true);
                var rise=ControlTerms.StrengthRiseChannel;
                Assert.That(rise,Is.EqualTo(ControlState.Up));
                for(int ring=0;ring<4;ring++)
                {
                    var flight=new TutorialBandFlight(rise);
                    int channel=ring%2==0?(rise==ControlState.Up?1:2):(rise==ControlState.Up?2:1);
                    view.SetForceContext(channel,null);
                    view.SetBand(channel==1?ControlState.Up:ControlState.Down,flight.BandMin,flight.BandMax);
                    view.Refresh(default(ProcessedSignal),new ChannelSettings());
                    Assert.That(view.Q<VisualElement>(className:"gauge--up").Q<Label>(className:"gauge__word").text,Is.EqualTo(ControlTerms.Current.GaugeUp));
                    Assert.That(view.Q<VisualElement>(className:"gauge--down").Q<Label>(className:"gauge__word").text,Is.EqualTo(ControlTerms.Current.GaugeDown));
                    var active=view.Q<VisualElement>(className:channel==1?"gauge--up":"gauge--down");
                    var other=view.Q<VisualElement>(className:channel==1?"gauge--down":"gauge--up");
                    Assert.That(active.Q<Label>(className:"gauge__word").text,Is.EqualTo(ring%2==0?"вверх":"вниз"));
                    Assert.That(active.ClassListContains("gauge--force-active"),Is.True);
                    Assert.That(other.ClassListContains("gauge--force-muted"),Is.True);
                    Assert.That(active.Q<CapsuleGaugeVisual>(className:"gauge__band").style.display.value,Is.EqualTo(DisplayStyle.Flex));
                    Assert.That(other.Q<CapsuleGaugeVisual>(className:"gauge__band").style.display.value,Is.EqualTo(DisplayStyle.None));
                }
                view.SetStrengthDirections(false);view.Refresh(default(ProcessedSignal),new ChannelSettings());
                Assert.That(view.Q<VisualElement>(className:"gauge--up").Q<Label>(className:"gauge__word").text,Is.EqualTo(ControlTerms.Current.GaugeUp));
            }
            finally {ControlTerms.GaugeMirrored=before;}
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
