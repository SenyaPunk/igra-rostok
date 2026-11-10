using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class SignalProcessorTests
    {
        static ProcessedSignal Run(SignalProcessor p, float a, float b, float seconds, float dt = 1f / 60f)
        {
            ProcessedSignal r = p.Last;
            for (float t = 0; t < seconds; t += dt) r = p.Step(new SignalFrame(a, b), dt);
            return r;
        }

        [Test] public void Channel1Alone_IsUp()
        {
            var p = new SignalProcessor(new ChannelSettings());
            Assert.AreEqual(ControlState.Up, Run(p, 0.8f, 0f, 0.3f).State);
        }

        [Test] public void Channel2Alone_IsDown()
        {
            var p = new SignalProcessor(new ChannelSettings());
            Assert.AreEqual(ControlState.Down, Run(p, 0f, 0.8f, 0.3f).State);
        }

        [Test] public void BothChannels_IsBoth()
        {
            var p = new SignalProcessor(new ChannelSettings());
            Assert.AreEqual(ControlState.Both, Run(p, 0.7f, 0.7f, 0.3f).State);
        }

        [Test] public void NoSignal_IsRest()
        {
            var p = new SignalProcessor(new ChannelSettings());
            Assert.AreEqual(ControlState.Rest, Run(p, 0f, 0f, 0.3f).State);
        }

        [Test] public void NoiseBelowThreshold_StaysRest()
        {
            var p = new SignalProcessor(new ChannelSettings());
            Assert.AreEqual(ControlState.Rest, Run(p, 0.1f, 0.08f, 1f).State);
        }

        [Test] public void ShortSpike_IsSuppressed()
        {
            var st = new ChannelSettings { MinActivationSeconds = 0.08f, SmoothingSeconds = 0f };
            var p = new SignalProcessor(st);
            var r = Run(p, 0.9f, 0f, 0.03f, 0.01f);
            Assert.AreEqual(ControlState.Rest, r.State, "Импульс 30 мс короче порога 80 мс");
            r = Run(p, 0.9f, 0f, 0.1f, 0.01f);
            Assert.AreEqual(ControlState.Up, r.State);
        }

        [Test] public void Hysteresis_KeepsChannelOnSlightlyBelowThreshold()
        {
            var st = new ChannelSettings { SmoothingSeconds = 0f, MinActivationSeconds = 0f };
            var p = new SignalProcessor(st);
            Run(p, 0.2f, 0f, 0.1f);
            Assert.AreEqual(ControlState.Up, Run(p, 0.12f, 0f, 0.1f).State, "Выше порога выключения 0.10");
            Assert.AreEqual(ControlState.Rest, Run(p, 0.08f, 0f, 0.1f).State);
        }

        [Test] public void InvalidValues_AreTreatedAsRest()
        {
            var p = new SignalProcessor(new ChannelSettings());
            Assert.AreEqual(ControlState.Rest, Run(p, float.NaN, float.PositiveInfinity, 0.3f).State);
            Assert.AreEqual(ControlState.Rest, Run(p, -3f, -1f, 0.3f).State);
        }

        [Test] public void Intensity_GrowsWithAmplitude()
        {
            var weak = Run(new SignalProcessor(new ChannelSettings()), 0.3f, 0f, 0.5f).Intensity1;
            var strong = Run(new SignalProcessor(new ChannelSettings()), 0.9f, 0f, 0.5f).Intensity1;
            Assert.Greater(strong, weak);
            Assert.Greater(weak, 0f);
        }

        [Test] public void Smoothing_LimitsJumps()
        {
            var p = new SignalProcessor(new ChannelSettings { SmoothingSeconds = 0.05f });
            var r = p.Step(new SignalFrame(1f, 0f), 0.01f);
            Assert.Less(r.Smoothed1, 0.3f, "Одним кадром сигнал не прыгает до максимума");
        }
    }

    public class SignalNavigatorTests
    {
        static NavEvent Feed(SignalNavigator n, ControlState s, float seconds, float dt = 0.02f)
        {
            NavEvent last = NavEvent.None;
            for (float t = 0; t < seconds; t += dt) { var e = n.Step(s, dt); if (e != NavEvent.None) last = e; }
            return last;
        }

        [Test] public void ShortUp_ThenRelease_IsPrevious()
        {
            var n = new SignalNavigator(0.9f);
            Assert.AreEqual(NavEvent.None, Feed(n, ControlState.Up, 0.3f));
            Assert.AreEqual(NavEvent.Previous, n.Step(ControlState.Rest, 0.02f));
        }

        [Test] public void ShortDown_ThenRelease_IsNext()
        {
            var n = new SignalNavigator(0.9f);
            Feed(n, ControlState.Down, 0.3f);
            Assert.AreEqual(NavEvent.Next, n.Step(ControlState.Rest, 0.02f));
        }

        [Test] public void LongHold_IsConfirm_Once()
        {
            var n = new SignalNavigator(0.9f);
            Assert.AreEqual(NavEvent.Confirm, Feed(n, ControlState.Up, 1.2f));
            Assert.AreEqual(NavEvent.None, Feed(n, ControlState.Up, 2f), "Повторного выбора без отпускания нет");
            Assert.AreEqual(NavEvent.None, n.Step(ControlState.Rest, 0.02f), "Отпускание после выбора не листает");
        }

        [Test] public void CoActivation_CancelsAndReports()
        {
            var n = new SignalNavigator(0.9f);
            Feed(n, ControlState.Up, 0.5f);
            Assert.AreEqual(NavEvent.CoActivation, n.Step(ControlState.Both, 0.02f));
            Assert.AreEqual(NavEvent.None, Feed(n, ControlState.Up, 2f), "После совместной активации нужен покой");
            Assert.AreEqual(NavEvent.None, n.Step(ControlState.Rest, 0.02f));
        }

        [Test] public void HoldProgress_Fills()
        {
            var n = new SignalNavigator(1f);
            Feed(n, ControlState.Down, 0.5f);
            Assert.That(n.HoldProgress, Is.InRange(0.4f, 0.6f));
            Assert.AreEqual(ControlState.Down, n.HeldChannel);
        }

        [Test] public void SwitchingChannelsWithoutRest_DoesNothing()
        {
            var n = new SignalNavigator(0.9f);
            Feed(n, ControlState.Up, 0.2f);
            Feed(n, ControlState.Down, 0.2f);
            Assert.AreEqual(NavEvent.None, n.Step(ControlState.Rest, 0.02f));
        }
    }

    public class FlightModelTests
    {
        static FlightModel Make(DifficultyLevel level = DifficultyLevel.Normal)
            => new FlightModel(new FlightRoute(new[] { (0f, 0f), (10f, 0f), (20f, 3f), (30f, 3f) }), DifficultyProfile.For(level));

        static ProcessedSignal Sig(ControlState s, float i = 1f) =>
            new ProcessedSignal(s == ControlState.Up || s == ControlState.Both ? 0.8f : 0f, s == ControlState.Down || s == ControlState.Both ? 0.8f : 0f,
                s == ControlState.Up || s == ControlState.Both, s == ControlState.Down || s == ControlState.Both, s,
                s == ControlState.Up ? i : 0f, s == ControlState.Down ? i : 0f);

        [Test] public void Up_RaisesRobot_Down_LowersRobot()
        {
            var m = Make(); m.ForwardEnabled = false;
            m.Step(Sig(ControlState.Up), 0.05f); Assert.Greater(m.Y, 0f);
            float y = m.Y; m.Step(Sig(ControlState.Down), 0.05f); Assert.Less(m.Y, y);
        }

        [Test] public void Rest_HoldsHeight()
        {
            var m = Make(); m.ForwardEnabled = false; m.Teleport(0, 0.5f);
            for (int i = 0; i < 100; i++) m.Step(Sig(ControlState.Rest), 0.02f);
            Assert.AreEqual(0.5f, m.Y, 1e-5);
        }

        [Test] public void Both_StopsAllMotion()
        {
            var m = Make();
            m.Step(Sig(ControlState.Both), 0.05f);
            Assert.AreEqual(0f, m.X); Assert.AreEqual(0f, m.Y);
            Assert.Contains(FlightEvent.CoActivationStarted, (System.Collections.ICollection)m.Events);
        }

        [Test] public void Corridor_ClampsAndBlocksForward()
        {
            var m = Make();
            for (int i = 0; i < 200; i++) m.Step(Sig(ControlState.Up), 0.02f);
            float allowed = m.Profile.CorridorHalfHeight - FlightModel.RobotRadius;
            Assert.LessOrEqual(m.Y, allowed + 1e-4f);
            Assert.IsTrue(m.Blocked);
        }

        [TestCase(30)]
        [TestCase(60)]
        public void FullRoute_CanBeCompleted_WithSimpleController(int fps)
        {
            var m = Make();
            m.Seeds.Add(new FlightSeed(15f, 1.5f));
            var p = new SignalProcessor(new ChannelSettings());
            bool delivered = false;
            for (int i = 0; i < fps * 120 && !delivered; i++)
            {
                float lookAhead = m.Route.CenterAt(System.Math.Min(m.Route.Length, m.X + 1.2f));
                float err = lookAhead - m.Y;
                var raw = err > 0.15f ? new SignalFrame(0.55f, 0f) : err < -0.15f ? new SignalFrame(0f, 0.55f) : SignalFrame.Rest;
                var s = p.Step(raw, 1f / fps);
                m.Step(s, 1f / fps);
                foreach (var e in m.Events) if (e == FlightEvent.Delivered) delivered = true;
            }
            Assert.IsTrue(delivered, $"Маршрут не пройден: x={m.X:F2}, y={m.Y:F2}");
            Assert.IsTrue(m.Seeds[0].Collected, "Семя на маршруте собрано");
        }
    }

    public class TutorialTests
    {
        [Test] public void AllLessons_CanBePassed_WithCorrectInput()
        {
            var profile = DifficultyProfile.For(DifficultyLevel.Gentle);
            var tut = new TutorialRunner();
            var tutorialSettings=new ChannelSettings();
            var proc = new SignalProcessor(tutorialSettings);
            float y = 0f;
            const float dt = 1f / 60f;
            tut.Begin(y);
            int guard = 0, lessonIndex = -1;
            float lessonClock = 0f;
            while (!tut.Finished && guard++ < 60 * 200)
            {
                var l = tut.Current;
                if (lessonIndex != tut.Index) { lessonIndex = tut.Index; lessonClock = 0f; }
                lessonClock += dt;
                SignalFrame raw = SignalFrame.Rest;
                float clock = guard * dt;
                switch (l.Kind)
                {
                    case LessonKind.Explore: raw = (guard % 120) < 30 ? new SignalFrame(0.5f, 0) : (guard % 120) < 60 ? SignalFrame.Rest : (guard % 120) < 90 ? new SignalFrame(0, 0.5f) : SignalFrame.Rest; break;
                    case LessonKind.ReachHeight: raw = System.Math.Abs(tut.TargetY - y) > 0.2f ? (tut.TargetY > y ? new SignalFrame(0.6f, 0) : new SignalFrame(0, 0.6f)) : SignalFrame.Rest; break;
                    case LessonKind.HoldRest: raw = SignalFrame.Rest; break;
                    case LessonKind.CoActivationDemo: raw=lessonClock<2.2f?new SignalFrame(.8f,.8f):SignalFrame.Rest;break;
                    case LessonKind.StrengthFlight:
                        float off=(l.Channel==ControlState.Up?tutorialSettings.Threshold1:tutorialSettings.Threshold2)-tutorialSettings.Hysteresis;
                        float amplitude=off+tut.StrengthFlight.BandCenter*(1-off);
                        raw=l.Channel==ControlState.Up?new SignalFrame(amplitude,0):new SignalFrame(0,amplitude);break;
                    case LessonKind.HoldBand: raw = l.Channel == ControlState.Up ? new SignalFrame((profile.BandMin + profile.BandMax) / 2f, 0) : new SignalFrame(0, (profile.BandMin + profile.BandMax) / 2f); break;
                    case LessonKind.Grip:
                        raw = tut.GripActive ? new SignalFrame(0, .58f) : l.UseHoverEntry ? SignalFrame.Rest
                            : lessonClock % 2f < .55f ? new SignalFrame(.6f, .6f) : SignalFrame.Rest;
                        break;
                }
                var s = proc.Step(raw, dt);
                if (s.State == ControlState.Up) y += profile.VerticalSpeed * s.Intensity1 * dt;
                if (s.State == ControlState.Down) y -= profile.VerticalSpeed * s.Intensity2 * dt;

                TutorialEvent e = l.Kind == LessonKind.Deliver ? tut.CompleteDelivery() : tut.Step(s, y, dt, profile);
                if (e == TutorialEvent.LessonCompleted) tut.Advance(y);
            }
            Assert.IsTrue(tut.Finished, $"Обучение застряло на уроке {tut.Current?.Id}");

            // Reaction starts at the task prompt and waits for the requested signal.
            tut = new TutorialRunner(new System.Collections.Generic.List<Lesson> {
                new Lesson { Kind = LessonKind.HoldBand, Channel = ControlState.Up, HoldSeconds = .2f },
                new Lesson { Kind = LessonKind.Grip, HoldSeconds = .8f }
            });
            tut.Begin(0f);
            var rest = new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0);
            var wrongForce = new ProcessedSignal(.95f, 0, true, false, ControlState.Up, 1f, 0);
            float band = (profile.BandMin + profile.BandMax) * .5f;
            var correct = new ProcessedSignal(band, 0, true, false, ControlState.Up, .5f, 0);
            tut.Step(rest, 0f, .4f, profile);
            tut.Step(wrongForce, 0f, .2f, profile);
            Assert.IsNull(tut.LastReaction, "Слишком сильный сигнал ещё не является правильным ответом");
            tut.Step(correct, 0f, .1f, profile);
            Assert.AreEqual(.7f, tut.LastReaction.Value, .00001f);
            tut.Step(correct, 0f, .1f, profile);
            tut.Advance(0f);
            Assert.IsNull(tut.LastReaction, "Новый урок сбрасывает реакцию");
            tut.Step(correct,0f,.3f,profile);
            Assert.IsNull(tut.LastReaction,"Нужна правая колба");
            var gripSignal=new ProcessedSignal(0,.525f,false,true,ControlState.Down,0,.525f);
            tut.Step(gripSignal,0f,.1f,profile);
            Assert.AreEqual(.4f,tut.LastReaction.Value,.00001f);

        }

        [Test] public void ReachTarget_StaysInsideStation()
        {
            var lessons = new System.Collections.Generic.List<Lesson> { new Lesson { Id = "up", Kind = LessonKind.ReachHeight, Channel = ControlState.Up, TargetOffset = 1.6f } };
            var tut = new TutorialRunner(lessons) { MinTargetY = 1.25f, MaxTargetY = 3.95f };
            tut.Begin(3.9f);
            Assert.LessOrEqual(tut.TargetY, 3.95f, "Кольцо не должно уходить выше станции");
            var up = new ProcessedSignal(0.6f, 0, true, false, ControlState.Up, 0.6f, 0);
            bool done = false;
            for (int i = 0; i < 120 && !done; i++) done = tut.Step(new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0), 3.95f, 1f / 60f, DifficultyProfile.For(DifficultyLevel.Normal)) == TutorialEvent.LessonCompleted;
            Assert.IsTrue(done, "Урок «Вверх» должен проходиться, даже если робот начал высоко");
            lessons[0] = new Lesson { Id = "down", Kind = LessonKind.ReachHeight, Channel = ControlState.Down, TargetOffset = -1.6f };
            tut = new TutorialRunner(lessons) { MinTargetY = 1.25f, MaxTargetY = 3.95f };
            tut.Begin(0.95f);
            Assert.GreaterOrEqual(tut.TargetY, 1.25f, "Кольцо не должно уходить ниже станции");
            var down = new ProcessedSignal(0, 0.6f, false, true, ControlState.Down, 0, 0.6f);
            done = false;
            for (int i = 0; i < 120 && !done; i++) done = tut.Step(new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0), 1.25f, 1f / 60f, DifficultyProfile.For(DifficultyLevel.Normal)) == TutorialEvent.LessonCompleted;
            Assert.IsTrue(done, "Урок «Вниз» должен проходиться, даже если робот начал низко");
        }

        [Test] public void Coach_IgnoresShortOverlaps_AndRateLimits()
        {
            var c = new CoActivationCoach();
            int warns = 0;
            // 20 коротких перекрытий по 0.2 с — без текста
            for (int k = 0; k < 20; k++) { for (int i = 0; i < 12; i++) if (c.Step(ControlState.Both, 1f / 60f) != CoachCue.None) warns++; c.Step(ControlState.Up, 0.3f); }
            Assert.AreEqual(0, warns, "Короткие перекрытия не должны вызывать предупреждение");
            // два долгих эпизода подряд с интервалом 2 с — одно предупреждение (кулдаун 8 с)
            for (int k = 0; k < 2; k++) { for (int i = 0; i < 40; i++) if (c.Step(ControlState.Both, 1f / 60f) == CoachCue.Warn) warns++; c.Step(ControlState.Rest, 2f); }
            Assert.AreEqual(1, warns);
            // третий долгий эпизод в окне 45 с — развёрнутый совет
            CoachCue last = CoachCue.None;
            for (int i = 0; i < 40; i++) { var q = c.Step(ControlState.Both, 1f / 60f); if (q != CoachCue.None) last = q; }
            Assert.AreEqual(CoachCue.None, last, "Развёрнутый совет тоже должен соблюдать интервал 8 с");
            c.Step(ControlState.Rest, 4f);
            for (int i = 0; i < 40; i++) { var q = c.Step(ControlState.Both, 1f / 60f); if (q != CoachCue.None) last = q; }
            Assert.AreEqual(CoachCue.Tip, last);
            c.Step(ControlState.Rest, 8f);
            for (int i = 0; i < 40; i++) Assert.AreNotEqual(CoachCue.Tip, c.Step(ControlState.Both, 1f / 60f), "Совет показывается один раз за сессию");
        }

        [Test] public void Processor_SwitchOverlap_IsNotBoth()
        {
            var p = new SignalProcessor(new ChannelSettings { SmoothingSeconds = 0f, MinActivationSeconds = 0f });
            for (int i = 0; i < 10; i++) p.Step(new SignalFrame(0.6f, 0f), 1f / 60f);
            // 3 кадра (50 мс) обе мышцы — переключение, остаётся Up
            for (int i = 0; i < 3; i++) Assert.AreEqual(ControlState.Up, p.Step(new SignalFrame(0.6f, 0.6f), 1f / 60f).State);
            // дольше 0.1 с — уже совместное сокращение
            ControlState s = ControlState.Up;
            for (int i = 0; i < 6; i++) s = p.Step(new SignalFrame(0.6f, 0.6f), 1f / 60f).State;
            Assert.AreEqual(ControlState.Both, s);
        }

        [Test] public void WrongInput_DoesNotCompleteRestLesson()
        {
            var tut = new TutorialRunner(new System.Collections.Generic.List<Lesson> { new Lesson { Id = "rest", Kind = LessonKind.HoldRest, HoldSeconds = 1f } });
            tut.Begin(0);
            var busy = new ProcessedSignal(0.5f, 0, true, false, ControlState.Up, 0.4f, 0);
            for (int i = 0; i < 300; i++) Assert.AreNotEqual(TutorialEvent.LessonCompleted, tut.Step(busy, 0, 1f / 60f, DifficultyProfile.For(DifficultyLevel.Normal)));
        }
    }

    public class MetricsTests
    {
        [Test] public void Isolation_Is100_WithoutCoActivation()
        {
            var m = new TrainingMetrics();
            var up = new ProcessedSignal(0.4f, 0, true, false, ControlState.Up, 0.3f, 0);
            for (int i = 0; i < 60; i++) m.Step(up, 1f / 60f, 0.25f, 0.6f);
            Assert.AreEqual(100, m.IsolationPercent);
            Assert.AreEqual(100, m.ForceControlPercent);
        }

        [Test] public void CoActivation_LowersIsolation_AndIsCounted()
        {
            var m = new TrainingMetrics();
            var up = new ProcessedSignal(0.4f, 0, true, false, ControlState.Up, 0.3f, 0);
            var both = new ProcessedSignal(0.4f, 0.4f, true, true, ControlState.Both, 0, 0);
            for (int i = 0; i < 60; i++) m.Step(up, 1f / 60f, 0.25f, 0.6f);
            for (int i = 0; i < 60; i++) m.Step(both, 1f / 60f, 0.25f, 0.6f);
            Assert.AreEqual(50, m.IsolationPercent);
            Assert.AreEqual(1, m.CoActivations);
        }
    }
}
