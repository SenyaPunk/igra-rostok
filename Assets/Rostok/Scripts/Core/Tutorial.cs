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
        Deliver
    }

    public sealed class Lesson
    {
        public string Id;
        public LessonKind Kind;
        public string Title;
        /// <summary>Основная инструкция: что сделать.</summary>
        public string Instruction;
        /// <summary>Подсказка, показывается через несколько секунд без прогресса.</summary>
        public string Hint;
        /// <summary>Короткая обратная связь после выполнения.</summary>
        public string Praise;
        /// <summary>Какой канал нужен (Up/Down) для ReachHeight/HoldBand.</summary>
        public ControlState Channel = ControlState.Rest;
        /// <summary>Смещение цели по высоте от позиции робота в начале урока, м (ReachHeight).</summary>
        public float TargetOffset;
        /// <summary>Сколько секунд нужно удерживать условие.</summary>
        public float HoldSeconds = 0.6f;
    }

    public enum TutorialEvent { None, LessonStarted, LessonProgress, LessonCompleted, HintShown, Finished }

    /// <summary>
    /// Пошаговое обучение. Каждый урок — одно умение, понятная цель и мгновенная обратная связь.
    /// Прогресс удержания при ошибке не обнуляется сразу, а убывает вдвое быстрее (прощает единичные шумы).
    /// </summary>
    public sealed class TutorialRunner
    {
        public static List<Lesson> DefaultLessons() => new List<Lesson>
        {
            new Lesson { Id = "explore", Kind = LessonKind.Explore, Title = "Знакомство с каналами",
                Instruction = "Слегка напряги первую мышцу, потом вторую. Смотри, как растут шкалы внизу.",
                Hint = "Канал 1 — клавиша W или левая кнопка. Канал 2 — клавиша S или правая кнопка.",
                Praise = "Отлично: игра чувствует оба канала.", HoldSeconds = 0.25f },
            new Lesson { Id = "up", Kind = LessonKind.ReachHeight, Title = "Вверх",
                Instruction = "Напряги первую мышцу и подними Ростка к светящемуся кольцу.",
                Hint = "Чем сильнее сокращение, тем быстрее подъём. Держи ровно, без рывков.",
                Praise = "Есть подъём!", Channel = ControlState.Up, TargetOffset = 1.6f, HoldSeconds = 0.4f },
            new Lesson { Id = "rest", Kind = LessonKind.HoldRest, Title = "Покой",
                Instruction = "Расслабь обе мышцы. Росток сам удержит высоту.",
                Hint = "Покой — тоже действие. Отпусти оба канала полностью.",
                Praise = "Вот так выглядит отдых без потери высоты.", HoldSeconds = 1.5f },
            new Lesson { Id = "down", Kind = LessonKind.ReachHeight, Title = "Вниз",
                Instruction = "Напряги вторую мышцу и опусти Ростка к нижнему кольцу.",
                Hint = "Работает только вторая мышца. Первую держи расслабленной.",
                Praise = "Спуск под контролем.", Channel = ControlState.Down, TargetOffset = -2.2f, HoldSeconds = 0.4f },
            new Lesson { Id = "band", Kind = LessonKind.HoldBand, Title = "Сила сигнала",
                Instruction = "Держи первую мышцу вполсилы — так, чтобы шкала стояла в светлой зоне.",
                Hint = "Слишком сильно — шкала уходит за зону. Ослабь сокращение. На клавиатуре: Shift + W.",
                Praise = "Ровный слабый сигнал — главный навык для точных движений протеза.", Channel = ControlState.Up, HoldSeconds = 1.5f },
            new Lesson { Id = "both", Kind = LessonKind.CoActivationDemo, Title = "Два канала сразу",
                Instruction = "Коротко напряги обе мышцы, затем расслабь. Росток замрёт.",
                Hint = "Напряги обе мышцы вместе. У крюка эта команда удерживает Ростка, а у цветов меняет режим.",
                Praise = "Обе мышцы — третья команда. У крюка Росток зацепится; у цветов короткое сокращение меняет режим. Удержание 2 с открывает паузу.",
                HoldSeconds = 0.5f },
            new Lesson { Id = "deliver", Kind = LessonKind.Deliver, Title = "Доставка",
                Instruction = "Проведи Ростка по коридору к цветку. В конце расслабься — семя посадится само.",
                Hint = "Смотри чуть вперёд: подъём, покой, спуск. Упираться в стену не страшно — просто выровняйся.",
                Praise = "Семя посажено. Первая тренировка пройдена!" }
        };

        readonly List<Lesson> _lessons;
        public IReadOnlyList<Lesson> Lessons => _lessons;
        public int Index { get; private set; } = -1;
        public Lesson Current => Index >= 0 && Index < _lessons.Count ? _lessons[Index] : null;
        public float Progress { get; private set; }
        public bool HintVisible { get; private set; }
        public bool Finished { get; private set; }
        /// <summary>Абсолютная высота цели текущего урока ReachHeight.</summary>
        public float TargetY { get; private set; }
        public const float TargetTolerance = 0.45f;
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
            _lessons = lessons ?? DefaultLessons();
        }

        public TutorialEvent Begin(float robotY)
        {
            Index = 0; Finished = false;
            StartLesson(robotY);
            return TutorialEvent.LessonStarted;
        }

        void StartLesson(float robotY)
        {
            Progress = 0f; HintVisible = false; _idle = 0f; _lessonClock = 0f; _reactionTaken = false; LastReaction = null;
            _sawUp = _sawDown = false; _demoPhase = 0;
            var l = Current;
            if (l != null && l.Kind == LessonKind.ReachHeight) TargetY = robotY + l.TargetOffset;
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
                    movingRight = s.State == l.Channel;
                    break;
                }

                case LessonKind.CoActivationDemo:
                    if (_demoPhase == 0)
                    {
                        movingRight = s.State != ControlState.Rest;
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
        public TutorialEvent CompleteDelivery()
        {
            if (Current == null || Current.Kind != LessonKind.Deliver) return TutorialEvent.None;
            return Complete();
        }
    }
}
