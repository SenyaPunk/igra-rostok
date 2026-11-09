using System;
using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    /// <summary>Gameplay durations are seconds, including the economical 30 Hz mode.</summary>
    public class FrameRateIndependenceTests
    {
        static ProcessedSignal Signal(ControlState state, float intensity = 1f) =>
            new ProcessedSignal(0.8f, 0.8f, state == ControlState.Up || state == ControlState.Both,
                state == ControlState.Down || state == ControlState.Both, state,
                state == ControlState.Up ? intensity : 0f, state == ControlState.Down ? intensity : 0f);

        static FlightModel Flight() => new FlightModel(
            new FlightRoute(new[] { (0f, 0f), (100f, 0f) }),
            new DifficultyProfile("test", "", 20f, 2f, 3f, 0.25f, 0.6f, 1f));

        static void Advance(FlightModel flight, ControlState state, float intensity, int frames, float dt)
        {
            for (int i = 0; i < frames; i++) flight.Step(Signal(state, intensity), dt);
        }

        [TestCase(30)]
        [TestCase(60)]
        public void Flight_DisplacementAndCoActivationUseElapsedSeconds(int fps)
        {
            var flight = Flight();
            float dt = 1f / fps;
            Advance(flight, ControlState.Up, 0.5f, 2 * fps, dt);
            Assert.That(flight.X, Is.EqualTo(4f).Within(0.0001f));
            Assert.That(flight.Y, Is.EqualTo(3f).Within(0.0001f));
            Advance(flight, ControlState.Both, 1f, fps, dt);
            Assert.That(flight.X, Is.EqualTo(4f).Within(0.0001f));
            Assert.That(flight.Y, Is.EqualTo(3f).Within(0.0001f));
            Advance(flight, ControlState.Down, 0.25f, 2 * fps, dt);
            Advance(flight, ControlState.Rest, 0f, fps, dt);
            Assert.That(flight.X, Is.EqualTo(10f).Within(0.0001f));
            Assert.That(flight.Y, Is.EqualTo(1.5f).Within(0.0001f));
        }

        [TestCase(30)]
        [TestCase(60)]
        public void Flight_DeliveryRestUsesSecondsAndEmitsOneEvent(int fps)
        {
            var flight = Flight();
            flight.Teleport(flight.Route.Length, 0f);
            float dt = 1f / fps;
            int frames = 0, deliveries = 0;
            while (!flight.Finished && frames < 2 * fps)
            {
                flight.Step(Signal(ControlState.Rest), dt);
                frames++;
                foreach (var e in flight.Events) if (e == FlightEvent.Delivered) deliveries++;
            }
            Assert.IsTrue(flight.Finished);
            Assert.That(frames * dt, Is.InRange(1f - 0.0001f, 1f + dt + 0.0001f),
                "Delivery requires one second of rest, rounded to a rendered frame.");
            Assert.AreEqual(1, deliveries);
            flight.Step(Signal(ControlState.Rest), dt);
            Assert.IsEmpty(flight.Events, "A delivered flight must not emit the delivery again.");
        }

        [Test]
        public void Signal_SmoothingMatchesAtThirtyAndSixtyHertz()
        {
            var slow = new SignalProcessor(new ChannelSettings());
            var fast = new SignalProcessor(new ChannelSettings());
            var input = new SignalFrame(0.8f, 0f);
            for (int i = 0; i < 3; i++) slow.Step(input, 1f / 30f);
            for (int i = 0; i < 6; i++) fast.Step(input, 1f / 60f);
            float expected = 0.8f * (1f - (float)Math.Exp(-0.1f / 0.022f));
            Assert.That(slow.Last.Smoothed1, Is.EqualTo(expected).Within(0.000002f));
            Assert.That(fast.Last.Smoothed1, Is.EqualTo(expected).Within(0.000002f));
            Assert.AreEqual(ControlState.Up, slow.Last.State);
            Assert.AreEqual(slow.Last.State, fast.Last.State);
            Assert.That(slow.Last.Intensity1, Is.EqualTo(fast.Last.Intensity1).Within(0.000002f));
        }

        [TestCase(30)]
        [TestCase(60)]
        public void Signal_DefaultSingleChannelRespondsWithinOneHundredMilliseconds(int fps)
        {
            var processor = new SignalProcessor(new ChannelSettings());
            float dt = 1f / fps;
            int frames = 0;
            while (processor.Last.State != ControlState.Up && frames < fps)
            {
                processor.Step(new SignalFrame(0.8f, 0f), dt);
                frames++;
            }
            Assert.AreEqual(ControlState.Up, processor.Last.State);
            Assert.That(frames * dt, Is.LessThanOrEqualTo(0.10001f),
                "The default filter and activation timer must fit the 100 ms input budget.");
        }

        [TestCase(30)]
        [TestCase(60)]
        public void Signal_CoActivationConfirmationUsesElapsedSeconds(int fps)
        {
            var settings = new ChannelSettings { SmoothingSeconds = 0f, MinActivationSeconds = 0f };
            var processor = new SignalProcessor(settings);
            float dt = 1f / fps;
            int frames = 0;
            while (processor.Last.State != ControlState.Both && frames < fps)
            {
                processor.Step(new SignalFrame(0.8f, 0.8f), dt);
                frames++;
            }
            Assert.AreEqual(ControlState.Both, processor.Last.State);
            Assert.That(frames * dt, Is.InRange(settings.CoActivationConfirmSeconds - 0.0001f,
                settings.CoActivationConfirmSeconds + dt + 0.0001f));
            Assert.AreEqual(ControlState.Rest, processor.Step(SignalFrame.Rest, dt).State);
        }
    }
}
