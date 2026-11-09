using NUnit.Framework;
using Rostok.Core;
namespace Rostok.Tests
{
    public class CoContractionTests
    {
        static ProcessedSignal Signal(ControlState s) => new ProcessedSignal(.7f,.7f,s==ControlState.Up||s==ControlState.Both,s==ControlState.Down||s==ControlState.Both,s,.7f,.7f);
        [Test] public void StandPreservesBothAndFirstAlwaysChoosesFirst()
        {
            var r=new CoContractionResolver(); Assert.AreEqual(ControlState.Both,r.Resolve(Signal(ControlState.Both),CoContractionMode.Stand).State);
            Assert.AreEqual(ControlState.Up,r.Resolve(Signal(ControlState.Both),CoContractionMode.First).State);
        }
        [Test] public void LatestTracksRisingEdgesAndUsesFirstForAnExactTie()
        {
            var r=new CoContractionResolver(); r.Resolve(Signal(ControlState.Up),CoContractionMode.Latest);
            Assert.AreEqual(ControlState.Down,r.Resolve(Signal(ControlState.Both),CoContractionMode.Latest).State);
            r.Resolve(Signal(ControlState.Down),CoContractionMode.Latest);
            Assert.AreEqual(ControlState.Up,r.Resolve(Signal(ControlState.Both),CoContractionMode.Latest).State);
            r.Reset(); Assert.AreEqual(ControlState.Up,r.Resolve(Signal(ControlState.Both),CoContractionMode.Latest).State);
        }
        [Test] public void MovingEmgModesTeachAutomaticGripAndPause()
        {
            foreach(var mode in new[]{CoContractionMode.First,CoContractionMode.Latest}){
                var terms=ControlTerms.For(SignalSourceKind.ChannelEmulator,6,mode);
                Assert.IsFalse(terms.Lessons.Exists(l=>l.Kind==LessonKind.Grip));
                Assert.IsTrue(terms.Lessons.Exists(l=>l.Kind==LessonKind.CoActivationDemo&&l.Title=="Пауза"));
            }
        }
    }
}
