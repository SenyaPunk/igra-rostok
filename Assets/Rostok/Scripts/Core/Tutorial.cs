using System;
using System.Collections.Generic;

namespace Rostok.Core
{
    public enum LessonKind
    {
        /// <summary>Свободная проба: показать, что шкалы реагируют на мышцы. Засчитывается после касания обоих каналов по отдельности.</summary>
        Explore,
        /// <summary>Достичь высоты цели (относительно старта станции) и задержаться в ней.</summary>
        ReachHeight,
        /// <summary>Расслабить оба канала и удерживать покой.</summary>
        HoldRest,
        /// <summary>Удерживать один канал в целевом диапазоне силы.</summary>
        HoldBand,
        /// <summary>Показать совместную активацию: напрячь оба канала, затем отпустить.</summary>
        CoActivationDemo,
        /// <summary>Пролететь участок маршрута и доставить семя (свободный полёт с движением вперёд).</summary>
        Deliver,
        HoverHook,
        Grip
    }

    public sealed class Lesson
    {
        public Lesson Copy() => (Lesson)MemberwiseClone();
        public string Id;
        public LessonKind Kind;
        public string Title;
        /// <summary>Основная инструкция: что сделать.</summary>
        public string Instruction;
        /// <summary>Подсказка, показывается через несколько секунд без прогресса.</summary>
        public string Hint;
        /// <summary>Подсказка для сенсорного экрана (колбы-площадки вместо клавиш). Пусто — как Hint.</summary>
        public string TouchHint;
        /// <summary>Короткая обратная связь после выполнения.</summary>
        public string Praise;
        public string SecondInstruction, SecondHint;
        /// <summary>Какой канал нужен (Up/Down) для ReachHeight/HoldBand.</summary>
        public ControlState Channel = ControlState.Rest;
        /// <summary>Смещение цели по высоте от позиции робота в начале урока, м (ReachHeight).</summary>
        public float TargetOffset;
        /// <summary>Сколько секунд нужно удерживать условие.</summary>
        public float HoldSeconds = 0.6f;
        public bool UseHoverEntry;
    }

    public enum TutorialEvent { None, LessonStarted, LessonProgress, LessonCompleted, HintShown, Finished }

    /// <summary>
    /// Пошаговое обучение. Каждый урок — одно умение, понятная цель и мгновенная обратная связь.
    /// Прогресс удержания при ошибке не обнуляется сразу, а убывает вдвое быстрее (прощает единичные шумы).
    /// </summary>
    public sealed class TutorialRunner
    {
        public static List<Lesson> DefaultLessons() => Snapshot(ControlTerms.Current.Lessons);

        // A running tutorial keeps the source vocabulary selected when it began.
        static List<Lesson> Snapshot(IEnumerable<Lesson> lessons)
        {
            var copy = new List<Lesson>();
            foreach (var l in lessons)
                copy.Add(new Lesson
                {
                    Id = l.Id, Kind = l.Kind, Title = l.Title, Instruction = l.Instruction,
                    Hint = l.Hint, TouchHint = l.TouchHint, Praise = l.Praise,
                    SecondInstruction = l.SecondInstruction, SecondHint = l.SecondHint,
                    Channel = l.Channel, TargetOffset = l.TargetOffset, HoldSeconds = l.HoldSeconds, UseHoverEntry = l.UseHoverEntry
                });
            return copy;
        }

        readonly List<Lesson> _lessons;
        public IReadOnlyList<Lesson> Lessons => _lessons;
        public int Index { get; private set; } = -1;
        public Lesson Current => Index >= 0 && Index < _lessons.Count ? _lessons[Index] : null;
        public float Progress { get; private set; }
        public bool HintVisible { get; private set; }
        public bool BandSecondHalf { get; private set; }
        float _bandProgress;
        readonly Action3Gesture _modeGesture = new Action3Gesture();
        SeedGripMechanic _grip;
        float _hoverEntry, _capsuleRegrow, _gripForce;
        public float GripBandMin = .4f, GripBandMax = .65f;
        public bool GripActive { get; private set; }
        public bool GripCracked => _capsuleRegrow > 0f;
        public int CapsulesCracked { get; private set; }
        public float GripProgress => _grip?.Progress ?? 0f;
        public float GripForce => _gripForce;
        public float GripEntryProgress => MathUtil.Clamp01(_hoverEntry / .8f);
        public bool GripPauseVisible => _modeGesture.VisiblePauseProgress > 0f;
        public bool Finished { get; private set; }
        /// <summary>Абсолютная высота цели текущего урока ReachHeight.</summary>
        public float TargetY { get; private set; }
        public const float TargetTolerance = 0.45f;
        public const float MinimumTargetSeparation = 1.2f;

        /// <summary>Station pose before a height lesson: preserve the requested travel within its bounds.</summary>
        public static float ReachStartY(float robotY, float offset, float minY, float maxY)
        {
            float distance = Math.Min(maxY - minY, Math.Max(MinimumTargetSeparation, Math.Abs(offset)));
            float low = offset >= 0f ? minY : minY + distance;
            float high = offset >= 0f ? maxY - distance : maxY;
            return Math.Min(high, Math.Max(low, robotY));
        }
        /// <summary>Допустимый диапазон высоты цели (границы станции с запасом). Цель за границей сделала бы урок непроходимым.</summary>
        public float MinTargetY = float.NegativeInfinity;
        public float MaxTargetY = float.PositiveInfinity;
        public const float HintDelay = 6f;

        // Explore
        bool _sawUp, _sawDown;
        // CoActivationDemo: фаза 0 — ждём оба канала, 1 — ждём покой
        int _demoPhase;
        float _idle;
        float _lessonClock;
        bool _reactionTaken;
        public float? LastReaction { get; private set; }

        public TutorialRunner(List<Lesson> lessons = null)
        {
            _lessons = lessons != null ? Snapshot(lessons) : DefaultLessons();
        }

        public void ResetModeCommand() { _modeGesture.Reset(); _grip?.InterruptContinuousHolds(); }

        public TutorialEvent Begin(float robotY, string lessonId = null)
        {
            Index = Math.Max(0, _lessons.FindIndex(l => l.Id == lessonId)); Finished = false;
            StartLesson(robotY);
            return TutorialEvent.LessonStarted;
        }

        void StartLesson(float robotY)
        {
            Progress = 0f; BandSecondHalf = false; _bandProgress = 0f; HintVisible = false; _idle = 0f; _lessonClock = 0f; _reactionTaken = false; LastReaction = null;
            _sawUp = _sawDown = false; _demoPhase = 0;
            _modeGesture.Reset(); _grip = new SeedGripMechanic(GripBandMin, GripBandMax);
            GripActive = false; _hoverEntry = _capsuleRegrow = _gripForce = 0f; CapsulesCracked = 0;
            var l = Current;
            if (l != null && l.Kind == LessonKind.ReachHeight)
            {
                float offset = Math.Sign(l.TargetOffset) * Math.Max(MinimumTargetSeparation, Math.Abs(l.TargetOffset));
                TargetY = Math.Min(MaxTargetY, Math.Max(MinTargetY, robotY + offset));
            }
        }

        /// <summary>Шаг уроков, не связанных с полётом вперёд. Урок Deliver завершает внешний код через CompleteDelivery().</summary>
        public TutorialEvent Step(ProcessedSignal s, float robotY, float dt, DifficultyProfile profile)
        {
            if (Finished || Current == null || !(dt > 0f)) return TutorialEvent.None;
            var l = Current;
            _lessonClock += dt;
            bool satisfied = false;
            bool movingRight = false; // игрок делает что-то полезное (для таймера подсказки)

            switch (l.Kind)
            {
                case LessonKind.Explore:
                    if (s.State == ControlState.Up) _sawUp = true;
                    if (s.State == ControlState.Down) _sawDown = true;
                    movingRight = s.State == ControlState.Up || s.State == ControlState.Down;
                    satisfied = _sawUp && _sawDown && s.State == ControlState.Rest;
                    Progress = (_sawUp ? 0.5f : 0f) + (_sawDown ? 0.5f : 0f);
                    if (satisfied) return Complete();
                    break;

                case LessonKind.ReachHeight:
                    movingRight = s.State == l.Channel;
                    satisfied = Math.Abs(robotY - TargetY) <= TargetTolerance || (l.TargetOffset > 0 ? robotY > TargetY : robotY < TargetY);
                    break;

                case LessonKind.HoldRest:
                    satisfied = s.State == ControlState.Rest;
                    movingRight = satisfied;
                    break;

                case LessonKind.HoldBand:
                {
                    float amp = l.Channel == ControlState.Up ? s.Smoothed1 : s.Smoothed2;
                    satisfied = s.State == l.Channel && amp >= profile.BandMin && amp <= profile.BandMax;
                    movingRight = satisfied;
                    if (!string.IsNullOrEmpty(l.SecondInstruction))
                    {
                        _bandProgress = satisfied ? _bandProgress + dt / l.HoldSeconds : Math.Max(0f, _bandProgress - 2f * dt / l.HoldSeconds);
                        Progress = (BandSecondHalf ? .5f : 0f) + Math.Min(1f, _bandProgress) * .5f;
                        TrackIdle(movingRight, dt, s);
                        if (_bandProgress >= 1f)
                        {
                            if (BandSecondHalf) return Complete();
                            BandSecondHalf = true; _bandProgress = 0f;
                            l.Channel = l.Channel == ControlState.Up ? ControlState.Down : ControlState.Up;
                            l.Instruction = l.SecondInstruction; l.Hint = l.SecondHint;
                        }
                        return _hintJustShown ? HintShownOnce() : TutorialEvent.LessonProgress;
                    }
                    break;
                }

                case LessonKind.Grip:
                    return StepGrip(s, dt);

                case LessonKind.CoActivationDemo:
                    if (_demoPhase == 0)
                    {
                        movingRight = s.State == ControlState.Both; // A lone channel is not the correct response to this task.
                        if (s.State == ControlState.Both) { Progress = Math.Min(0.5f, Progress + dt / l.HoldSeconds * 0.5f); }
                        if (Progress >= 0.5f) _demoPhase = 1;
                    }
                    else
                    {
                        movingRight = true;
                        if (s.State == ControlState.Rest) Progress += dt / 1.0f * 0.5f;
                        if (Progress >= 1f) return Complete();
                    }
                    TrackIdle(movingRight, dt, s);
                    return _hintJustShown ? HintShownOnce() : TutorialEvent.LessonProgress;

                case LessonKind.HoverHook:
                case LessonKind.Deliver:
                    return TutorialEvent.None;
            }

            if (l.Kind != LessonKind.Explore)
            {
                Progress = satisfied ? Progress + dt / l.HoldSeconds : Math.Max(0f, Progress - 2f * dt / l.HoldSeconds);
                if (Progress >= 1f) return Complete();
            }
            TrackIdle(movingRight, dt, s);
            return _hintJustShown ? HintShownOnce() : TutorialEvent.LessonProgress;
        }

        TutorialEvent StepGrip(ProcessedSignal signal, float dt)
        {
            _gripForce = MathUtil.Clamp01(signal.Intensity2);
            if (_capsuleRegrow > 0f)
            {
                _capsuleRegrow = Math.Max(0f, _capsuleRegrow - dt);
                _modeGesture.Reset(); _hoverEntry = 0f;
                TrackIdle(false, dt, signal);
                return _hintJustShown ? HintShownOnce() : TutorialEvent.LessonProgress;
            }
            bool entered = false;
            var command = _modeGesture.Step(signal.State, dt);
            if (command == Action3Event.Short && (!Current.UseHoverEntry || GripActive))
            {
                GripActive = !GripActive; _grip.Reset(); _hoverEntry = 0f; entered = GripActive;
            }
            if (Current.UseHoverEntry && !GripActive)
            {
                _hoverEntry = signal.State == ControlState.Rest ? _hoverEntry + dt : 0f;
                if (_hoverEntry + .00001f >= .8f) { GripActive = true; _grip.Reset(); entered = true; }
            }
            if (GripActive && signal.State == ControlState.Both) _grip.InterruptContinuousHolds();
            if (GripActive && !entered && signal.State != ControlState.Both)
            {
                _grip.Step(signal, dt);
                if (_grip.IsComplete) { GripActive = false; Progress = 1f; return Complete(); }
                if (_grip.IsCracked)
                {
                    CapsulesCracked++; GripActive = false; _capsuleRegrow = 1.5f;
                    _grip.Reset(); _hoverEntry = 0f;
                }
                else if (_grip.ExitRequested) { GripActive = false; _grip.Reset(); _hoverEntry = 0f; }
            }
            Progress = GripActive ? .25f + .75f * _grip.Progress : .25f * GripEntryProgress;
            bool useful = entered || GripActive && signal.Intensity2 >= GripBandMin && signal.Intensity2 <= GripBandMax || Current.UseHoverEntry && signal.State == ControlState.Rest;
            TrackIdle(useful, dt, signal);
            return _hintJustShown ? HintShownOnce() : TutorialEvent.LessonProgress;
        }

        bool _hintJustShown;
        TutorialEvent HintShownOnce() { _hintJustShown = false; return TutorialEvent.HintShown; }

        void TrackIdle(bool useful, float dt, ProcessedSignal s)
        {
            if (!_reactionTaken && Current.Kind != LessonKind.HoldRest && useful)
            {
                _reactionTaken = true;
                LastReaction = _lessonClock;
            }
            _idle = useful ? 0f : _idle + dt;
            if (!HintVisible && (_idle >= HintDelay || _lessonClock >= HintDelay * 2f))
            {
                HintVisible = true;
                _hintJustShown = true;
            }
        }

        TutorialEvent Complete()
        {
            Progress = 1f;
            return TutorialEvent.LessonCompleted;
        }

        /// <summary>Перейти к следующему уроку (после показа похвалы).</summary>
        public TutorialEvent Advance(float robotY)
        {
            if (Finished) return TutorialEvent.None;
            Index++;
            if (Index >= _lessons.Count) { Finished = true; return TutorialEvent.Finished; }
            StartLesson(robotY);
            return TutorialEvent.LessonStarted;
        }

        /// <summary>Вызывается контроллером уровня, когда FlightModel сообщил Delivered.</summary>
        public TutorialEvent CompleteHook() => Current?.Kind == LessonKind.HoverHook ? Complete() : TutorialEvent.None;

        public TutorialEvent CompleteDelivery()
        {
            if (Current == null || Current.Kind != LessonKind.Deliver) return TutorialEvent.None;
            return Complete();
        }
    }
}
