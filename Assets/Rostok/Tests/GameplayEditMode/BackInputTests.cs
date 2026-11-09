using NUnit.Framework;
using Rostok.Runtime;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Rostok.Tests
{
    public class BackInputTests : InputTestFixture
    {
        [Test] public void NativeBackIsVisibleToEveryReaderInOneFrameOnly()
        {
            var events = new BackEventLatch();
            events.Post();
            Assert.IsTrue(events.Read(10, false));
            Assert.IsTrue(events.Read(10, false));
            Assert.IsFalse(events.Read(11, false));
        }

        [Test] public void NativeBackAfterPollingWaitsForNextFrameAndDoesNotCascade()
        {
            var events = new BackEventLatch();
            Assert.IsFalse(events.Read(10, false));
            events.Post();
            Assert.IsFalse(events.Read(10, false));
            Assert.IsTrue(events.Read(11, false));
            Assert.IsFalse(events.Read(12, false));
        }

        [Test] public void EscapeAndNativeBackInSameFrameAreOneAction()
        {
            var events = new BackEventLatch();
            events.Post();
            Assert.IsTrue(events.Read(10, true));
            Assert.IsFalse(events.Read(11, false));
        }

        [Test] public void InputSystemEscapeUsesSameBackRoute()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var events = new BackEventLatch();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                InputSystem.Update();
                Assert.IsTrue(keyboard.escapeKey.wasPressedThisFrame);
                Assert.IsTrue(events.Read(10, keyboard.escapeKey.wasPressedThisFrame));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                Assert.IsFalse(events.Read(11, keyboard.escapeKey.wasPressedThisFrame));
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }
    }
}
