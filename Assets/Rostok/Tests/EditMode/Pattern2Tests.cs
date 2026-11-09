using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class Pattern2Tests
    {
        [Test] public void TwoGesturesHaveGripLessonAndNoTurnCopy()
        {
            Assert.AreSame(ControlTerms.Pattern2, ControlTerms.For(SignalSourceKind.HostPattern, 2));
            Assert.AreSame(ControlTerms.Pattern2, ControlTerms.For(SignalSourceKind.PatternStreamEmulator, 2));
            foreach (var lesson in ControlTerms.Pattern2.Lessons)
            {
                Assert.AreNotEqual(LessonKind.CoActivationDemo, lesson.Kind);
                StringAssert.DoesNotContain("поворот", lesson.Instruction);
                StringAssert.DoesNotContain("мышц", lesson.Instruction);
            }
            Assert.IsTrue(ControlTerms.Pattern2.Lessons.Exists(l => l.Kind == LessonKind.Grip && l.UseHoverEntry));
        }
        [Test] public void HoverEntersGripAndSecondGestureTakesSeed()
        {
            var tutorial = new TutorialRunner(ControlTerms.Pattern2.Lessons);
            var profile = DifficultyProfile.For(DifficultyLevel.Gentle);
            tutorial.Begin(2f, "both");
            var rest = new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0);
            tutorial.Step(rest, 2f, .4f, profile); Assert.IsFalse(tutorial.GripActive);
            Assert.AreEqual(.5f, tutorial.GripEntryProgress, .0001f);
            tutorial.Step(rest, 2f, .4f, profile); Assert.IsTrue(tutorial.GripActive);
            var bend = new ProcessedSignal(0, .95f, false, true, ControlState.Down, 0, .525f);
            Assert.AreEqual(TutorialEvent.LessonCompleted, tutorial.Step(bend, 2f, .8f, profile));
            Assert.IsFalse(tutorial.GripActive);
        }
        [Test] public void HoverEntryResetsWhenGestureMovesRobot()
        {
            var tutorial = new TutorialRunner(ControlTerms.Pattern2.Lessons);
            var profile = DifficultyProfile.For(DifficultyLevel.Gentle);
            tutorial.Begin(2f, "both");
            var rest = new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0);
            tutorial.Step(rest, 2f, .7f, profile);
            tutorial.Step(new ProcessedSignal(1, 0, true, false, ControlState.Up, 1, 0), 2f, .1f, profile);
            Assert.AreEqual(0, tutorial.GripEntryProgress);
            tutorial.Step(rest, 2f, .7f, profile); Assert.IsFalse(tutorial.GripActive);
            tutorial.Step(rest, 2f, .1f, profile); Assert.IsTrue(tutorial.GripActive);
        }
        [Test] public void ActionThreeAndCoachAreDisabled()
        {
            var processor = new SignalProcessor(new ChannelSettings()) { AllowAction3 = false };
            for(int i=0;i<100;i++) processor.Step(new SignalFrame(1,1), .02f);
            Assert.AreEqual(ControlState.Rest, processor.Last.State);
            var coach = new CoActivationCoach { Action3Available = false };
            Assert.AreEqual(CoachCue.None, coach.Step(ControlState.Both, 10));
        }
    }
}
