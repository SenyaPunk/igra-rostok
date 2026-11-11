using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class ChannelBalanceTests
    {
        [TestCase(false)] [TestCase(true)]
        public void FourDiagonalRingsKeepChannelOneUpAndChannelTwoDown(bool mirrored)
        {
            bool before=ControlTerms.GaugeMirrored;
            try
            {
                ControlTerms.GaugeMirrored=mirrored;
                foreach (var terms in new[] { ControlTerms.Emg, ControlTerms.EmgMoving, ControlTerms.Pattern, ControlTerms.Pattern2 })
                {
                    var runner=new TutorialRunner(terms.Lessons);runner.Begin(2,"band");
                    var profile=DifficultyProfile.For(DifficultyLevel.Gentle);
                    var used=new System.Collections.Generic.HashSet<ControlState>();
                    for(int ring=0;ring<TutorialBandFlight.RingCount;ring++)
                    {
                        var flight=runner.StrengthFlight;
                        bool rising=ring%2==0;
                        var channel=flight.Channel;used.Add(channel);
                        Assert.That(channel,Is.EqualTo(rising?ControlState.Up:ControlState.Down),"Movement channels must stay consistent with normal flight.");
                        Assert.That(runner.Current.Instruction,Does.Contain(ControlTerms.GaugeSide(rising?1:2)));
                        Assert.That(runner.Current.Instruction,Does.Contain(rising?"поднимется":"опустится"));
                        Assert.That(TutorialBandFlight.RingHeight(ring),Is.EqualTo(rising?1.1f:-1.1f));
                        float start=flight.Height, x=flight.Distance;
                        var wrong=channel==ControlState.Up?ControlState.Down:ControlState.Up;
                        runner.Step(M5Signals.Signal(wrong,.9f),2,.2f,profile);
                        Assert.That(flight.Height,Is.EqualTo(start));Assert.That(flight.Distance,Is.EqualTo(x));
                        runner.Step(M5Signals.Signal(ControlState.Rest,0),2,.2f,profile);
                        Assert.That(flight.Height,Is.EqualTo(start));
                        float velocity=0;
                        for(int step=0;step<34;step++)
                        {
                            runner.Step(M5Signals.Signal(channel,flight.BandCenter),2,.05f,profile);
                            if(step==0)velocity=flight.VerticalVelocity;
                            Assert.That(rising?velocity>0f:velocity<0f,Is.True);
                            Assert.That(flight.VerticalVelocity,Is.EqualTo(velocity).Within(.00001f));
                            Assert.That(flight.Height,Is.EqualTo(start+velocity*(step+1)*.05f).Within(.00002f));
                        }
                        Assert.That(flight.RingsPassed,Is.EqualTo(ring+1));
                        Assert.That(flight.Height,Is.EqualTo(TutorialBandFlight.RingHeight(ring)).Within(.00002f));
                        if(ring<3)Assert.That(flight.Channel,Is.EqualTo(wrong));
                    }
                    Assert.That(used.Count,Is.EqualTo(2));
                    Assert.That(runner.StrengthFlight.Finished,Is.True);
                    Assert.That(runner.StrengthFlight.Misses,Is.Zero);
                }
            }
            finally {ControlTerms.GaugeMirrored=before;}
        }
        [TestCase(.25f,false)] [TestCase(.9f,true)]
        public void ForceCurveChangesSpeedAndAMissedRingIsNotCredited(float force,bool overshoot)
        {
            var flight=new TutorialBandFlight(ControlState.Down);
            var signal=M5Signals.Signal(flight.Channel,force);
            for(int i=0;i<34;i++)flight.Step(signal,.05f);
            Assert.That(flight.RingsPassed,Is.Zero);
            Assert.That(flight.Misses,Is.EqualTo(1));
            Assert.That(flight.Retrying,Is.True);
            Assert.That(overshoot?flight.Height>TutorialBandFlight.RingHeight(0):flight.Height<TutorialBandFlight.RingHeight(0),Is.True);
            Assert.That(flight.SpeedAt(.8f),Is.GreaterThan(flight.SpeedAt(.55f)));
            Assert.That(flight.SpeedAt(.55f),Is.GreaterThan(flight.SpeedAt(.2f)));
            for(int i=0;i<200;i++)
            {
                float beforeX=flight.Distance,beforeY=flight.Height;
                flight.Step(M5Signals.Signal(ControlState.Rest,0),.05f);
                Assert.That(System.Math.Abs(flight.Distance-beforeX),Is.LessThanOrEqualTo(.02f));
                Assert.That(System.Math.Abs(flight.Height-beforeY),Is.LessThanOrEqualTo(1.2f*.05f+.00001f));
                Assert.That(flight.Distance,Is.GreaterThanOrEqualTo(TutorialBandFlight.RingSpacing-.00001f));
            }
            Assert.That(flight.Retrying,Is.True); // Wait at this ring for the light zone.
            Assert.That(flight.Height,Is.EqualTo(TutorialBandFlight.RingHeight(0)).Within(.00001f));
            Assert.That(flight.Distance,Is.EqualTo(TutorialBandFlight.RingSpacing).Within(.00001f));
            float x=flight.Distance,y=flight.Height;
            flight.Step(M5Signals.Signal(flight.Channel,flight.BandCenter),.001f);
            Assert.That(flight.RingsPassed,Is.EqualTo(1));
            Assert.That(flight.Distance,Is.EqualTo(x).Within(.00001f));
            Assert.That(flight.Height,Is.EqualTo(y).Within(.00001f));
            Assert.That(flight.Retrying,Is.False);
        }
        [TestCase(.25f,.001f)] [TestCase(.9f,.001f)]
        [TestCase(.25f,.02f)] [TestCase(.9f,.02f)]
        [TestCase(.25f,.1f)] [TestCase(.9f,.1f)]
        public void MissAndReapproachNeverResetPosition(float force,float dt)
        {
            var f=new TutorialBandFlight(ControlState.Down);
            for(int i=0;i<34;i++)f.Step(M5Signals.Signal(f.Channel,force),.05f);
            Assert.That(f.Retrying,Is.True);
            float x=f.Distance,y=f.Height;
            f.Step(M5Signals.Signal(ControlState.Rest,0),dt);
            Assert.That(System.Math.Abs(f.Distance-x),Is.LessThanOrEqualTo(.4f*dt));
            Assert.That(System.Math.Abs(f.Height-y),Is.LessThanOrEqualTo(1.2f*dt+.00001f));
            Assert.That(f.Distance,Is.GreaterThanOrEqualTo(TutorialBandFlight.RingSpacing));
        }
        [TestCase(DifficultyLevel.Gentle)] [TestCase(DifficultyLevel.Normal)] [TestCase(DifficultyLevel.Precise)]
        public void EveryProfileAndRoomIncludingGoldenSeedHasReadableForceZone(DifficultyLevel mode)
        {
            const float minimum=ForceBand.MinimumWidth-.00001f;
            var p=DifficultyProfile.For(mode);Assert.That(p.BandMax-p.BandMin,Is.GreaterThanOrEqualTo(minimum));
            for(int adapt=0;adapt<=10;adapt++)
            {
                var adjusted=new Rostok.Core.Meta.AdaptiveDifficulty(adapt/10f).Apply(p);
                Assert.That(adjusted.BandMax-adjusted.BandMin,Is.GreaterThanOrEqualTo(minimum));
                foreach(string id in Rostok.Core.Levels.LevelCatalog.Ids)
                {
                    var spec=Rostok.Core.Levels.LevelCatalog.Create(id,mode,adapt/10f);
                    foreach(var v in spec.GripSpots)Assert.That(v.Max-v.Min,Is.GreaterThanOrEqualTo(minimum),id+" seed/golden");
                    foreach(var v in spec.Flowers)Assert.That(v.Max-v.Min,Is.GreaterThanOrEqualTo(minimum),id+" flower");
                    foreach(var v in spec.Sluices)Assert.That(v.Max-v.Min,Is.GreaterThanOrEqualTo(minimum),id+" sluice");
                }
            }
            var lesson=new TutorialBandFlight(ControlState.Down);
            Assert.That(lesson.BandMax-lesson.BandMin,Is.GreaterThanOrEqualTo(minimum));
            var grip=new SeedGripMechanic(.49f,.51f);
            Assert.That(grip.BandMax-grip.BandMin,Is.GreaterThanOrEqualTo(minimum));
        }
        [Test] public void ChannelSharesIncludeCoactivationAndExcludeRest()
        {
            var m = new TrainingMetrics();
            m.Step(new ProcessedSignal(.4f,0,true,false,ControlState.Up,.4f,0),1,0,1);
            m.Step(new ProcessedSignal(0,.4f,false,true,ControlState.Down,0,.4f),2,0,1);
            m.Step(new ProcessedSignal(.4f,.4f,true,true,ControlState.Both,.4f,.4f),1,0,1);
            m.Step(new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0),1,0,1);
            Assert.AreEqual(40,m.Channel1Percent); Assert.AreEqual(60,m.Channel2Percent);
        }
    }
}
