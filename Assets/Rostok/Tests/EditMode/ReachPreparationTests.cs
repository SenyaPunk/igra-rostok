using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public sealed class ReachPreparationTests
    {
        [TestCase(4.3f, 1.6f)]
        [TestCase(.9f, -2.2f)]
        [TestCase(2.4f, .4f)]
        [TestCase(2.4f, -.4f)]
        public void PreparedStationPose_KeepsGoalInsideAndAway(float previousY, float offset)
        {
            const float min = 1.25f, max = 3.95f;
            float start = TutorialRunner.ReachStartY(previousY, offset, min, max);
            var lesson = new Lesson { Kind = LessonKind.ReachHeight, TargetOffset = offset };
            var tutorial = new TutorialRunner(new System.Collections.Generic.List<Lesson> { lesson }) { MinTargetY = min, MaxTargetY = max };
            tutorial.Begin(start);
            Assert.That(tutorial.TargetY, Is.InRange(min, max));
            Assert.That(System.Math.Abs(tutorial.TargetY - start), Is.GreaterThanOrEqualTo(TutorialRunner.MinimumTargetSeparation - .0001f));
            Assert.That(System.Math.Sign(tutorial.TargetY - start), Is.EqualTo(System.Math.Sign(offset)));
        }
    }
}
