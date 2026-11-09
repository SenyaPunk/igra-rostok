using NUnit.Framework;
using Rostok.UI;
using UnityEngine.UIElements;

namespace Rostok.Tests
{
    public sealed class LessonDiagramTests
    {
        [TestCase("explore", "lesson_explore_right")]
        [TestCase("up", "lesson_up")]
        [TestCase("rest", "lesson_rest")]
        [TestCase("down", "lesson_down")]
        [TestCase("band", "lesson_band")]
        [TestCase("both", "lesson_both")]
        [TestCase("grip", "lesson_deliver")]
        [TestCase("hook", "lesson_deliver")]
        [TestCase("deliver", "lesson_corridor")]
        public void LessonIdSelectsDiagram(string id, string scene) => Assert.That(LessonCaptionView.SceneForLesson(id), Is.EqualTo(scene));

        [TestCase("both")] [TestCase("grip")] [TestCase("mode")]
        public void HoverEntryShowsNeutralGripInsteadOfJointSignal(string lessonId)
        {
            Assert.That(LessonCaptionView.SceneForLesson(lessonId, true), Is.EqualTo(lessonId=="both"?"lesson_both":"lesson_deliver"));
            Assert.That(LessonCaptionView.SceneForLesson("up", true), Is.EqualTo("lesson_up"));
        }

        [Test] public void MessageAndCompletionHideAndPauseDiagram()
        {
            var caption = new LessonCaptionView(); caption.Show(0, 7, "Вверх", "Задача", "up");
            Assert.That(caption.Diagram.Playing, Is.True);
            Assert.That(caption.LessonId, Is.EqualTo("up"));
            caption.ShowDone("Готово");
            Assert.That(caption.Diagram.Playing, Is.False);
            Assert.That(caption.Diagram.style.display.value, Is.EqualTo(DisplayStyle.None));
            caption.Show(1, 7, "Доставка", "Задача", "deliver"); caption.ShowMessage("Пауза", "Задача");
            Assert.That(caption.Diagram.Playing, Is.False);
            Assert.That(caption.ClassListContains("caption--schema"), Is.False);
        }
    }
}
