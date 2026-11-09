using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class TutorialGripTests
    {
        static readonly DifficultyProfile Profile = DifficultyProfile.For(DifficultyLevel.Gentle);
        static ProcessedSignal Signal(ControlState state, float force2 = 0f) => new ProcessedSignal(
            state == ControlState.Up || state == ControlState.Both ? .9f : 0,
            state == ControlState.Down || state == ControlState.Both ? .9f : 0,
            state == ControlState.Up || state == ControlState.Both,
            state == ControlState.Down || state == ControlState.Both, state,
            state == ControlState.Up || state == ControlState.Both ? .9f : 0, force2);
        static TutorialRunner Start(ControlTerms terms = null)
        {
            var tutorial = new TutorialRunner((terms ?? ControlTerms.Emg).Lessons);
            tutorial.Begin(2.4f, "both"); return tutorial;
        }
        static TutorialEvent Step(TutorialRunner tutorial, ControlState state, float seconds, float force2 = 0f)
            => tutorial.Step(Signal(state, force2), 2.4f, seconds, Profile);
        static void Enter(TutorialRunner tutorial)
        {
            Step(tutorial, ControlState.Both, .3f, .9f);
            Assert.IsFalse(tutorial.GripActive);
            Step(tutorial, ControlState.Rest, .05f);
            Assert.IsTrue(tutorial.GripActive);
        }

        [Test] public void ShortReleaseEntersAndSecondCalibratedForceCompletes()
        {
            var tutorial = Start(); Enter(tutorial);
            Assert.AreEqual(TutorialEvent.LessonCompleted, Step(tutorial, ControlState.Down, .8f, .525f));
            Assert.IsFalse(tutorial.GripActive);
            Assert.AreEqual(1f, tutorial.GripProgress);
            Assert.AreEqual(.525f, tutorial.GripForce);
            Assert.AreEqual(0, tutorial.CapsulesCracked);
        }

        [Test] public void FirstChannelCannotTakeSeedAndExitsAfterPointFourSeconds()
        {
            var tutorial = Start(); Enter(tutorial);
            Step(tutorial, ControlState.Up, .39f);
            Assert.IsTrue(tutorial.GripActive); Assert.AreEqual(0, tutorial.GripProgress);
            Step(tutorial, ControlState.Up, .01f);
            Assert.IsFalse(tutorial.GripActive);
        }

        [Test] public void CrackedCapsuleRegrowsAndCanBeGrippedAgain()
        {
            var tutorial = Start(); Enter(tutorial);
            Step(tutorial, ControlState.Down, .26f, .9f);
            Assert.IsTrue(tutorial.GripCracked); Assert.IsFalse(tutorial.GripActive);
            Assert.AreEqual(1, tutorial.CapsulesCracked);
            Step(tutorial, ControlState.Rest, 1.49f); Assert.IsTrue(tutorial.GripCracked);
            Step(tutorial, ControlState.Rest, .011f); Assert.IsFalse(tutorial.GripCracked);
            Enter(tutorial);
            Assert.AreEqual(TutorialEvent.LessonCompleted, Step(tutorial, ControlState.Down, .8f, .525f));
        }

        [Test] public void ShortReleaseExitsAndLongPauseHoldNeverChangesModeOrCracksCapsule()
        {
            var tutorial = Start(); Enter(tutorial);
            Step(tutorial, ControlState.Both, .3f, .9f);
            Step(tutorial, ControlState.Rest, .05f);
            Assert.IsFalse(tutorial.GripActive);
            Step(tutorial, ControlState.Both, 2.1f, .9f);
            Assert.IsTrue(tutorial.GripPauseVisible);
            Step(tutorial, ControlState.Rest, .05f);
            Assert.IsFalse(tutorial.GripActive); Assert.AreEqual(0, tutorial.CapsulesCracked);
            Enter(tutorial);
            Step(tutorial, ControlState.Both, 2.1f, .9f);
            Step(tutorial, ControlState.Rest, .05f);
            Assert.IsTrue(tutorial.GripActive); Assert.IsFalse(tutorial.GripCracked);
        }

        [Test] public void ModeCommandInterruptsContinuousExitAndOverforceWithoutRemovingProgress()
        {
            var tutorial = Start(); Enter(tutorial);
            Step(tutorial, ControlState.Down, .4f, .525f);
            Step(tutorial, ControlState.Up, .3f);
            Step(tutorial, ControlState.Both, .1f, .9f);
            Assert.AreEqual(.9f, tutorial.GripForce);
            Step(tutorial, ControlState.Up, .11f);
            Assert.IsTrue(tutorial.GripActive);
            Step(tutorial, ControlState.Down, .2f, .9f);
            Step(tutorial, ControlState.Both, .1f, .9f);
            Step(tutorial, ControlState.Down, .1f, .9f);
            Assert.IsTrue(tutorial.GripActive); Assert.IsFalse(tutorial.GripCracked);
        }

        [Test] public void TouchPauseCancelsPendingShortCommandInEitherMode()
        {
            var tutorial = Start();
            Step(tutorial, ControlState.Both, .2f, .9f);
            tutorial.ResetModeCommand(); Step(tutorial, ControlState.Rest, .05f);
            Assert.IsFalse(tutorial.GripActive);
            Enter(tutorial);
            Step(tutorial, ControlState.Both, .2f, .9f);
            tutorial.ResetModeCommand(); Step(tutorial, ControlState.Rest, .05f);
            Assert.IsTrue(tutorial.GripActive);
        }

        [Test] public void HoverGripLongBothOnlyRequestsPauseWithoutCrackingOrTakingSeed()
        {
            var tutorial = Start(ControlTerms.EmgMoving);
            Step(tutorial, ControlState.Rest, .8f);
            Assert.IsTrue(tutorial.GripActive);
            Step(tutorial, ControlState.Down, .2f, .9f);
            Assert.AreNotEqual(TutorialEvent.LessonCompleted, Step(tutorial, ControlState.Both, 2.1f, .9f));
            Assert.IsTrue(tutorial.GripActive); Assert.IsFalse(tutorial.GripCracked);
            Assert.AreEqual(0, tutorial.CapsulesCracked); Assert.AreEqual(0, tutorial.GripProgress);
            Step(tutorial, ControlState.Down, .1f, .9f);
            Assert.IsTrue(tutorial.GripActive); Assert.IsFalse(tutorial.GripCracked);
            Assert.AreNotEqual(TutorialEvent.LessonCompleted, Step(tutorial, ControlState.Both, 2.1f, .525f));
            Assert.AreEqual(0, tutorial.GripProgress); Assert.IsTrue(tutorial.GripActive);
        }

        [Test] public void HoverEntryAllowsShortModeCommandToExitButStillRequiresHoverToEnter()
        {
            var tutorial = Start(ControlTerms.EmgMoving);
            Step(tutorial, ControlState.Both, .3f, .9f);
            Step(tutorial, ControlState.Rest, .05f);
            Assert.IsFalse(tutorial.GripActive, "Hover control keeps its entry gesture");
            Step(tutorial, ControlState.Rest, .8f);
            Assert.IsTrue(tutorial.GripActive);
            Step(tutorial, ControlState.Both, .3f, .9f);
            Step(tutorial, ControlState.Rest, .05f);
            Assert.IsFalse(tutorial.GripActive, "Short action 3 exits even after hover entry");
            Assert.IsFalse(tutorial.GripCracked); Assert.AreEqual(0, tutorial.CapsulesCracked);
        }

        [Test] public void EveryControlSchemeTeachesGripUsingItsAvailableEntry()
        {
            foreach (var terms in new[] { ControlTerms.Emg, ControlTerms.Pattern, ControlTerms.EmgMoving, ControlTerms.Pattern2 })
            {
                var tutorial = Start(terms);
                if (tutorial.Current.UseHoverEntry) Step(tutorial, ControlState.Rest, .8f);
                else Enter(tutorial);
                Assert.IsTrue(tutorial.GripActive);
                Assert.AreEqual(TutorialEvent.LessonCompleted, Step(tutorial, ControlState.Down, .8f, .525f));
            }
        }
    }
}
