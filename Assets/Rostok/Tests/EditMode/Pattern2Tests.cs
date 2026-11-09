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
            Assert.IsFalse(ControlTerms.Pattern2.Lessons.Exists(l => l.Kind == LessonKind.Grip));
        }
        [Test] public void TwoGesturesTakeSeedWithoutNeutralEntry()
        {
            var tutorial=new TutorialRunner(new System.Collections.Generic.List<Lesson>{new Lesson{Id="grip",Kind=LessonKind.Grip,HoldSeconds=1.2f}});tutorial.Begin(2,"grip");
            Assert.That(tutorial.GripActive,Is.True);
            TutorialEvent e=TutorialEvent.None;
            for(int i=0;i<70;i++)e=tutorial.Step(new ProcessedSignal(0,.95f,false,true,ControlState.Down,0,.525f),2,.02f,DifficultyProfile.For(DifficultyLevel.Gentle));
            Assert.That(e,Is.EqualTo(TutorialEvent.LessonCompleted));
        }
        [Test] public void WrongGestureDoesNotExitAutomaticGrip()
        {
            var tutorial=new TutorialRunner(new System.Collections.Generic.List<Lesson>{new Lesson{Id="grip",Kind=LessonKind.Grip,HoldSeconds=1.2f}});tutorial.Begin(2,"grip");
            tutorial.Step(new ProcessedSignal(.5f,0,true,false,ControlState.Up,.5f,0),2,.3f,DifficultyProfile.For(DifficultyLevel.Gentle));
            Assert.That(tutorial.Progress,Is.Zero);Assert.That(tutorial.GripActive,Is.True);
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
