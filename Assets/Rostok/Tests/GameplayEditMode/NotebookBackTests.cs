using NUnit.Framework;
using Rostok.Core;
using Rostok.UI;

namespace Rostok.Tests
{
    public sealed class NotebookBackTests
    {
        [Test]
        public void BackNeedsTwoSecondsAfterRelease()
        {
            var input = new NotebookBackInput();
            Assert.IsFalse(input.Step(ControlState.Both, 3f));
            input.Step(ControlState.Rest, .01f);
            Assert.IsFalse(input.Step(ControlState.Both, 1.99f));
            Assert.That(input.Progress, Is.EqualTo(.995f).Within(.001f));
            Assert.IsTrue(input.Step(ControlState.Both, .02f));
        }

        [Test]
        public void ReleaseAndIsolatedSignalResetTheHold()
        {
            var input = new NotebookBackInput();
            input.Step(ControlState.Rest, .01f);
            input.Step(ControlState.Both, 1.5f);
            input.Step(ControlState.Up, .01f);
            Assert.That(input.Progress, Is.Zero);
            Assert.IsFalse(input.Step(ControlState.Both, 1.5f));
            input.Step(ControlState.Rest, .01f);
            Assert.That(input.Progress, Is.Zero);
            Assert.IsFalse(input.Step(ControlState.Both, 1.5f));
            Assert.IsTrue(input.Step(ControlState.Both, .6f));
        }

        [Test]
        public void HeldBackCannotCascadeAcrossPages()
        {
            var input = new NotebookBackInput();
            input.Step(ControlState.Rest, .01f);
            Assert.IsTrue(input.Step(ControlState.Both, 2.1f));
            Assert.IsFalse(input.Step(ControlState.Both, 10f));
            input.Step(ControlState.Rest, .01f);
            Assert.IsTrue(input.Step(ControlState.Both, 2.1f));
        }

        [Test]
        public void EscapePerformsTheSameActionAndConsumesHeldGesture()
        {
            var input = new NotebookBackInput();
            input.Step(ControlState.Rest, .01f);
            input.Step(ControlState.Both, 1f);
            Assert.IsTrue(input.Step(ControlState.Both, .01f, true));
            Assert.That(input.Progress, Is.Zero);
            Assert.IsFalse(input.Step(ControlState.Both, 5f));
        }
    }
}
