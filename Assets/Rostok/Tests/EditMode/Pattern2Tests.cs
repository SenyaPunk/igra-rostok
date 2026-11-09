using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class Pattern2Tests
    {
        [Test] public void TwoGesturesHaveHookLessonAndNoTurnCopy()
        {
            Assert.AreSame(ControlTerms.Pattern2, ControlTerms.For(SignalSourceKind.HostPattern, 2));
            Assert.AreSame(ControlTerms.Pattern2, ControlTerms.For(SignalSourceKind.PatternStreamEmulator, 2));
            foreach (var lesson in ControlTerms.Pattern2.Lessons)
            {
                Assert.AreNotEqual(LessonKind.CoActivationDemo, lesson.Kind);
                StringAssert.DoesNotContain("поворот", lesson.Instruction);
                StringAssert.DoesNotContain("мышц", lesson.Instruction);
            }
            Assert.IsTrue(ControlTerms.Pattern2.Lessons.Exists(l => l.Kind == LessonKind.HoverHook));
        }
        [Test] public void HoverRequiresNearbyNeutralAndReleasesWithEitherGesture()
        {
            var hook = new HookAnchor(); Assert.IsFalse(hook.Step(false, ControlState.Rest, true, 3));
            hook.Step(true, ControlState.Rest, true, .4f); Assert.AreEqual(.5f, hook.Progress);
            hook.Step(true, ControlState.Up, true, .1f); Assert.AreEqual(0, hook.Progress);
            hook.Step(true, ControlState.Rest, true, .8f); Assert.IsTrue(hook.Anchored);
            Assert.IsFalse(hook.Step(true, ControlState.Down, true, .1f)); Assert.IsFalse(hook.Anchored);
            Assert.IsFalse(hook.Step(true, ControlState.Rest, true, 2));
            hook.Step(false, ControlState.Rest, true, .1f); hook.Step(true, ControlState.Rest, true, .8f);
            Assert.IsTrue(hook.Anchored);
        }
        [Test] public void FlightStopsWhileDockingThenContinuesAfterRelease()
        {
            var f = new FlightModel(new FlightRoute(new[] {(0f, 2f), (10f, 2f)}), DifficultyProfile.For(DifficultyLevel.Gentle)) { HoverHooks = true };
            f.Hooks.Add(new FlightHook(0, 2));
            for(int i=0;i<17;i++) f.Step(new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0), .05f);
            Assert.IsTrue(f.Anchor.Anchored); Assert.AreEqual(0, f.X);
            f.Step(new ProcessedSignal(1,0,true,false,ControlState.Up,1,0), .05f); Assert.Greater(f.X, 0);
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
