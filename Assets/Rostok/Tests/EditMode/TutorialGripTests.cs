using NUnit.Framework;
using Rostok.Core;
namespace Rostok.Tests {
 public sealed class TutorialGripTests {
  [Test]public void TutorialHasOnlyFiveUsefulSteps(){foreach(var t in new[]{ControlTerms.Emg,ControlTerms.EmgMoving,ControlTerms.Pattern,ControlTerms.Pattern2}) {CollectionAssert.AreEqual(new[]{"up","down","band","both","deliver"},t.Lessons.ConvertAll(l=>l.Id));}}
  [Test]public void InputWorksBeforeDiagramCycleEnds(){var r=new TutorialRunner(ControlTerms.Emg.Lessons);r.Begin(3,"band");r.MinimumPresentationSeconds=8;for(int i=0;i<20;i++)r.Step(M5Signals.Signal(r.StrengthFlight.Channel,r.StrengthFlight.BandCenter),3,.02f,DifficultyProfile.For(DifficultyLevel.Gentle));Assert.That(r.Progress,Is.GreaterThan(0));}
  [Test]public void HeightRequiresReleaseInsideRing(){var r=new TutorialRunner(ControlTerms.Emg.Lessons);r.Begin(2,"up");for(int i=0;i<40;i++)r.Step(M5Signals.Signal(ControlState.Up),r.TargetY,.02f,DifficultyProfile.For(DifficultyLevel.Gentle));Assert.That(r.Progress,Is.Zero);for(int i=0;i<25;i++)r.Step(M5Signals.Signal(ControlState.Rest),r.TargetY,.02f,DifficultyProfile.For(DifficultyLevel.Gentle));Assert.That(r.Progress,Is.EqualTo(1));}
  [Test]public void TwoGesturePauseNeedsActualButton(){var r=new TutorialRunner(ControlTerms.Pattern2.Lessons);r.Begin(3,"both");for(int i=0;i<100;i++)r.Step(M5Signals.Signal(ControlState.Rest),3,.02f,DifficultyProfile.For(DifficultyLevel.Gentle));Assert.That(r.Progress,Is.Zero);r.MarkPauseOpened();for(int i=0;i<100;i++)r.Step(M5Signals.Signal(ControlState.Rest),3,.02f,DifficultyProfile.For(DifficultyLevel.Gentle));Assert.That(r.Progress,Is.EqualTo(1));}
 }
}
