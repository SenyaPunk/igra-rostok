using System.Collections.Generic;

namespace Rostok.Core
{
    /// <summary>
    /// Словари управления для двух источников сигнала:
    /// - Поток 1 (два канала ЭМГ): «первая мышца», «вторая мышца», обе сразу — совместное сокращение;
    /// - Поток 2 (СПППР): «разгибание кисти», «сгибание кисти», действие 3 — поворот кисти (пронация/супинация), покой — нейтраль.
    /// Все UI-строки, где упоминается способ управления, берутся отсюда (ControlTerms.Current).
    /// </summary>
    public sealed class ControlTerms
    {
        public string CalibrationMenuNote, GentleDescription, DocumentHint;
        public string CalibrationPurpose, CalibrationNavigation, CalibrationRest, CalibrationFirst, CalibrationSecond, CalibrationThresholds;
        public string[] CalibrationSteps;
        public string RecommendationIsolation, RecommendationForce, DifficultyBackHint;

        public string Up, Down, Both, Rest;            // «первая мышца» / «разгибание кисти» …
        public string UpVerb, DownVerb, BothVerb, RestVerb; // повелительное наклонение
        public string Masthead;                         // строка под названием игры в меню
        public string MenuHint;                         // подсказка в блокноте настроек
        public string BackHint;                         // единый жест возврата из блокнота
        public string GaugeUp, GaugeDown;               // подписи колб
        public string PauseText, ForceControlLabel;
        public string[] SourceNames, CoContractionChoices, PatternGestureChoices;
        public string PatternGesturesLabel, PatternGesturesNote, CoContractionLabel, CoContractionNote;
        public string ChannelBalanceLabel;      // подсказки и итоги
        public string EditHint;                         // подсказка при правке значения
        public string IntroText;                        // вступление обучения
        public string IntroBothToast;                   // если на вступлении сделали «обе сразу»
        public string IsolationLabel;                   // подпись метрики изоляции в итогах
        public string AnyHoldToChoose;                  // подтверждение выбора режима
        public string CoachWarn, CoachTip;              // предупреждения о действии 3 вне места
        public string AnchorHint;                       // подсказка у крюка (уровни)
        public string PauseHint;                        // как открыть паузу сигналом
        public bool CalibrationApplies;                 // калибровка порогов — только для ЭМГ
        public string WaterObjective;
        public string FeedbackConfusionTag, FeedbackRestTag, ForceAchievementTitle;
        public string HeartObjective, HeartObjectiveTwoActions, AnchorHoldHint, NeutralAnchorHint, WaterSwitchHint, WaterForceName, WateringToast, WaterAutoHint, FinishLevelHint, HeartFinishHint, LevelPauseRest, CoActivationCountLabel, CleanMissionText, BandMissionText, RestBeforeGateMissionText, IsolationAchievementTitle, IsolationAchievementText, CleanAchievementText, ForceAchievementText;
        public List<Lesson> Lessons;

        public static readonly ControlTerms Emg = new ControlTerms
        {
            SourceNames = new[] { "Два канала ЭМГ", "Поток СПППР", "ЭМГ из приложения", "СПППР из приложения" },
            CoContractionChoices = new[] { "Росток стоит", "Главная — первая", "Побеждает последняя" },
            PatternGestureChoices = new[] { "2 + нейтраль", "6 + нейтраль" },
            PatternGesturesLabel = "Жесты СПППР",
            PatternGesturesNote = "Для потока из приложения и эмулятора. При двух жестах подержи нейтраль у крюка 0,8 с, чтобы зацепиться.",
            CoContractionLabel = "Обе мышцы сразу",
            CoContractionNote = "Для ЭМГ. Если Росток продолжает движение, у крюка расслабь обе мышцы на 0,8 с.",
            WaterObjective = "Подержи силу в полосе у четырёх шлюзов. Следи за течением.",
            FeedbackConfusionTag = "путаю мышцы", FeedbackRestTag = "сложно расслабить руку", ForceAchievementTitle = "Ровная сила",
            CalibrationPurpose = "Игра измерит, как сильно ты напрягаешь каждую мышцу, и сама подберёт пороги колб.",
            CalibrationNavigation = "Первая мышца — выше, вторая — ниже, подержи — выбрать",
            CalibrationSteps = new[] { "1 · Расслабь руку · 3 с", "2 · Напряги первую мышцу · 2 с", "3 · Напряги вторую мышцу · 2 с" },
            CalibrationRest = "Расслабь обе мышцы",
            CalibrationFirst = "Напряги первую мышцу, вторую расслабь",
            CalibrationSecond = "Напряги вторую мышцу, первую расслабь",
            CalibrationThresholds = "Готово. Пороги: первая мышца {0}%, вторая {1}%",
            RecommendationIsolation = "мышцы работали по одной {0}% времени",
            RecommendationForce = "сила держалась в полосе {0}% времени",
            DifficultyBackHint = "Обе мышцы на 2 секунды — сохранить подходящий режим и начать первую комнату",
            Up = "первая мышца", Down = "вторая мышца", Both = "обе мышцы сразу", Rest = "покой",
            UpVerb = "напряги первую мышцу", DownVerb = "напряги вторую мышцу", BothVerb = "напряги обе мышцы", RestVerb = "расслабь руку",
            Masthead = "Тренажёр управления протезом двумя мышцами. Первая поднимает Ростка, вторая опускает.",
            MenuHint = "Коротко напряги первую мышцу — строка выше, вторую — ниже. Подержи, чтобы выбрать.",
            EditHint = "Первая мышца прибавляет, вторая убавляет. Подержи, чтобы сохранить.",
            IntroText = "Семь коротких уроков. Подержи любую мышцу напряжённой, чтобы начать.",
            IntroBothToast = "Для начала хватит одной мышцы.",
            IsolationLabel = "времени мышцы работали по одной",
            AnyHoldToChoose = "Подержи любую мышцу, чтобы выбрать режим.",
            CoachWarn = "Обе мышцы напряжены, поэтому Росток стоит. Расслабь одну.",
            CoachTip = "Мышцы часто напрягаются вместе. Между командами полностью расслабляй руку, а если не помогает, подними пороги в настройках.",
            AnchorHint = "У крюка напряги обе мышцы, и Росток за него зацепится.",
            PauseHint = "Пауза: напряги обе мышцы на 2 секунды.",
            BackHint = "Назад: обе мышцы на 2 секунды",
            GaugeUp = "вверх", GaugeDown = "вниз",
            DocumentHint = "Коротко напряги первую мышцу, чтобы листать вверх, или вторую, чтобы листать вниз.",
            PauseText = "Отдыхай сколько нужно. Если мышцы устали, сигнал может стать неровным.",
            ChannelBalanceLabel = "Время работы мышц: первая {a}%, вторая {b}% от всей тренировки. Совместное напряжение входит в обе доли.",
            ForceControlLabel = "времени сила держалась в светлой полосе",
            CalibrationApplies = true,
            CalibrationMenuNote = "Измерить покой и силу обеих мышц",
            GentleDescription = "Широкий коридор и медленный полёт подойдут для первых занятий и для дней, когда мышцы устали.",
            HeartObjective = "У цветка коротко напряги обе мышцы, затем расслабь руку. Полей первой мышцей с силой в полосе и повтори совместное сокращение, чтобы лететь.",
            HeartObjectiveTwoActions = "У цветка Росток остановится сам. Подержи первую мышцу с силой в полосе, чтобы полить цветок и продолжить полёт.",
            AnchorHoldHint = "Подержи обе мышцы, пока порыв не стихнет. Затем расслабь руку.",
            NeutralAnchorHint = "Расслабь руку у крюка на 0,8 с. Напряжение первой или второй мышцы отпустит крюк.",
            WaterSwitchHint = "Напряги обе мышцы на 0,15–0,6 с, затем расслабь руку. Повтори, чтобы лететь.",
            WaterForceName = "Сила",
            WateringToast = "Режим полива: первая мышца задаёт силу.",
            WaterAutoHint = "Росток остановится у цветка сам. Подержи первую мышцу с силой в полосе.",
            FinishLevelHint = "Выровняй Ростка по коридору и расслабь руку.",
            HeartFinishHint = "Растение расцвело. Расслабь руку, чтобы завершить комнату.",
            LevelPauseRest = "Расслабь руку. Продолжай, когда будешь готов.",
            CoActivationCountLabel = "намеренных / случайных сокращений обеих мышц",
            CleanMissionText = "Пройди уровень без случайных сокращений обеих мышц",
            BandMissionText = "Подержи силу в полосе: всего 10 с",
            RestBeforeGateMissionText = "Расслабь обе мышцы на 3 с перед каждым шлюзом",
            IsolationAchievementTitle = "Одна мышца",
            IsolationAchievementText = "Напрягай мышцы по одной не меньше 95% активного времени занятия.",
            CleanAchievementText = "Пройди уровень без случайных сокращений обеих мышц.",
            ForceAchievementText = "Держи силу в полосе не меньше 80% активного времени.",
            Lessons = new List<Lesson>
            {
                new Lesson { Id = "explore", Kind = LessonKind.Explore, Title = "Две мышцы", HoldSeconds = 0.25f,
                    Instruction = "Слегка напряги первую мышцу, потом вторую и посмотри, как меняется уровень в колбах.",
                    Hint = "Если датчиков нет, первая мышца — клавиша W, вторая — S.",
                    TouchHint = "Если датчиков нет, прижми пальцем первую колбу, потом вторую.",
                    Praise = "Обе колбы ответили: игра различает каждую мышцу." },
                new Lesson { Id = "up", Kind = LessonKind.ReachHeight, Title = "Вверх", Channel = ControlState.Up, TargetOffset = 1.6f, HoldSeconds = 0.4f,
                    Instruction = "Напряги первую мышцу и подними Ростка до кольца.",
                    Hint = "Чем сильнее напряжение, тем быстрее подъём. Держи его ровным, без рывков.",
                    Praise = "Росток долетел до кольца за {t} с." },
                new Lesson { Id = "rest", Kind = LessonKind.HoldRest, Title = "Покой", HoldSeconds = 1.5f,
                    Instruction = "Расслабь обе мышцы. Пока сигнала нет, Росток висит на месте.",
                    Hint = "Отпусти руку полностью: даже слабое напряжение сдвигает Ростка.",
                    Praise = "Высота держится, пока обе мышцы расслаблены." },
                new Lesson { Id = "down", Kind = LessonKind.ReachHeight, Title = "Вниз", Channel = ControlState.Down, TargetOffset = -2.2f, HoldSeconds = 0.4f,
                    Instruction = "Напряги вторую мышцу и опусти Ростка к нижнему кольцу.",
                    Hint = "Первую мышцу не трогай: если напрячь обе, Росток остановится.",
                    Praise = "Росток спустился за {t} с." },
                new Lesson { Id = "band", Kind = LessonKind.HoldBand, Title = "Сила сигнала", Channel = ControlState.Up, HoldSeconds = 1.5f,
                    SecondInstruction = "Теперь напряги вторую мышцу вполсилы и подержи уровень в светлой полосе второй колбы.",
                    SecondHint = "Если уровень выше полосы, ослабь вторую мышцу. На клавиатуре половину силы даёт Shift + S.",
                    Instruction = "Напряги первую мышцу вполсилы, чтобы уровень в колбе встал в светлую полосу, и подержи так.",
                    Hint = "Если уровень выше полосы, ослабь напряжение. На клавиатуре половину силы даёт Shift + W.",
                    TouchHint = "Чем ниже касаешься колбы, тем слабее сигнал. Найди место, где уровень встаёт в полосу.",
                    Praise = "Ты держал силу обеих мышц в светлых полосах колб." },
                new Lesson { Id = "both", Kind = LessonKind.CoActivationDemo, Title = "Обе сразу", HoldSeconds = 0.5f,
                    Instruction = "Напряги обе мышцы одновременно и посмотри, что сделает Росток.",
                    Hint = "На клавиатуре нажми W и S вместе.",
                    TouchHint = "Прижми обе колбы одновременно.",
                    Praise = "Росток замер по команде обеих мышц. В комнатах эта команда нужна у крюков, а для подъёма и спуска работай одной мышцей." },
                new Lesson { Id = "deliver", Kind = LessonKind.Deliver, Title = "Доставка",
                    Instruction = "Проведи Ростка по коридору к цветку и расслабь руку над ним, тогда клешня отпустит семя.",
                    Hint = "Смотри на коридор немного впереди. Если задел край, выровняйся, штрафа за это нет.",
                    Praise = "Ты доставил семя к цветку и прошёл обучение." },
            }
        };

        public static readonly ControlTerms Pattern = new ControlTerms
        {
            SourceNames = new[] { "Два канала ЭМГ", "Поток СПППР", "ЭМГ из приложения", "СПППР из приложения" },
            CoContractionChoices = new[] { "Росток стоит", "Главная — первая", "Побеждает последняя" },
            PatternGestureChoices = new[] { "2 + нейтраль", "6 + нейтраль" },
            PatternGesturesLabel = "Жесты СПППР",
            PatternGesturesNote = "Для потока из приложения и эмулятора. При двух жестах подержи нейтраль у крюка 0,8 с, чтобы зацепиться.",
            CoContractionLabel = "Совместный сигнал ЭМГ",
            CoContractionNote = "Настройка применяется только к двум каналам ЭМГ.",
            WaterObjective = "Подержи уверенность жеста в полосе у четырёх шлюзов. Следи за течением.",
            FeedbackConfusionTag = "путаю жесты", FeedbackRestTag = "сложно держать нейтраль", ForceAchievementTitle = "Ровный жест",
            CalibrationPurpose = "СПППР передаёт готовые жесты. Пороги колб измерять не нужно.",
            CalibrationNavigation = "Разгибание — выше, сгибание — ниже, подержи — выбрать",
            CalibrationSteps = new[] { "1 · Нейтраль · 3 с", "2 · Разогни кисть · 2 с", "3 · Согни кисть · 2 с" },
            CalibrationRest = "Верни кисть в нейтраль",
            CalibrationFirst = "Разогни кисть",
            CalibrationSecond = "Согни кисть",
            CalibrationThresholds = "Готово. Пороги: разгибание {0}%, сгибание {1}%",
            RecommendationIsolation = "жесты распознавались без смешения {0}% времени",
            RecommendationForce = "уверенность жеста держалась в полосе {0}% времени",
            DifficultyBackHint = "Поворот кисти на 2 секунды — сохранить подходящий режим и начать первую комнату",
            Up = "разгибание кисти", Down = "сгибание кисти", Both = "поворот кисти", Rest = "нейтраль",
            UpVerb = "разогни кисть", DownVerb = "согни кисть", BothVerb = "поверни кисть", RestVerb = "верни кисть в нейтраль",
            Masthead = "Тренажёр управления протезом жестами кисти. Разгибание поднимает Ростка, сгибание опускает.",
            MenuHint = "Коротко разогни кисть — строка выше, согни — ниже. Подержи жест, чтобы выбрать.",
            EditHint = "Разгибание прибавляет, сгибание убавляет. Подержи жест, чтобы сохранить.",
            IntroText = "Семь коротких уроков. Подержи разгибание или сгибание, чтобы начать.",
            IntroBothToast = "Для начала хватит одного жеста: разгибания или сгибания.",
            IsolationLabel = "времени жесты распознавались без смешения",
            AnyHoldToChoose = "Подержи разгибание или сгибание, чтобы выбрать режим.",
            CoachWarn = "Система видит поворот кисти, поэтому Росток стоит. Верни кисть в нейтраль.",
            CoachTip = "Система часто распознаёт поворот кисти. Сгибай и разгибай кисть без вращения.",
            AnchorHint = "У крюка поверни кисть, и Росток за него зацепится.",
            PauseHint = "Пауза: держи кисть повёрнутой 2 секунды.",
            BackHint = "Назад: поверни кисть на 2 секунды",
            GaugeUp = "разгиб.", GaugeDown = "сгиб.",
            DocumentHint = "Коротко разогни кисть, чтобы листать вверх, или согни, чтобы листать вниз.",
            PauseText = "Отдыхай сколько нужно. Если кисть устала, жесты могут распознаваться хуже.",
            ChannelBalanceLabel = "Время жестов: разгибание {a}%, сгибание {b}% от всей тренировки.",
            ForceControlLabel = "времени уверенность жеста держалась в светлой полосе",
            CalibrationApplies = false,
            CalibrationMenuNote = "Нужна только для двух каналов ЭМГ",
            GentleDescription = "Широкий коридор и медленный полёт подойдут для первых занятий и для дней, когда рука устала.",
            HeartObjective = "У цветка поверни кисть на 0,15–0,6 с, затем верни в нейтраль. Полей разгибанием с уверенностью в полосе и повтори поворот, чтобы лететь.",
            HeartObjectiveTwoActions = "У цветка Росток остановится сам. Разогни кисть и подержи уверенность жеста в полосе, чтобы полить цветок и продолжить полёт.",
            AnchorHoldHint = "Подержи кисть повёрнутой, пока порыв не стихнет. Затем верни в нейтраль.",
            NeutralAnchorHint = "Верни кисть в нейтраль у крюка на 0,8 с. Разгибание или сгибание отпустит крюк.",
            WaterSwitchHint = "Поверни кисть на 0,15–0,6 с, затем верни в нейтраль. Повтори, чтобы лететь.",
            WaterForceName = "Уверенность жеста",
            WateringToast = "Режим полива: разгибание кисти задаёт уверенность жеста.",
            WaterAutoHint = "Росток остановится у цветка сам. Разогни кисть и подержи уверенность жеста в полосе.",
            FinishLevelHint = "Выровняй Ростка по коридору и верни кисть в нейтраль.",
            HeartFinishHint = "Растение расцвело. Верни кисть в нейтраль, чтобы завершить комнату.",
            LevelPauseRest = "Верни кисть в нейтраль. Продолжай, когда будешь готов.",
            CoActivationCountLabel = "намеренных / случайных поворотов кисти",
            CleanMissionText = "Пройди уровень без случайных поворотов кисти",
            BandMissionText = "Подержи уверенность жеста в полосе: всего 10 с",
            RestBeforeGateMissionText = "Подержи нейтраль 3 с перед каждым шлюзом",
            IsolationAchievementTitle = "Один жест",
            IsolationAchievementText = "Выполняй жесты без смешения не меньше 95% активного времени занятия.",
            CleanAchievementText = "Пройди уровень без случайных поворотов кисти.",
            ForceAchievementText = "Держи уверенность жеста в полосе не меньше 80% активного времени.",
            Lessons = new List<Lesson>
            {
                new Lesson { Id = "explore", Kind = LessonKind.Explore, Title = "Два жеста", HoldSeconds = 0.25f,
                    Instruction = "Разогни кисть, потом согни её. Колба 1 отвечает на разгибание, колба 2 на сгибание.",
                    Hint = "В эмуляторе разгибание — клавиша W, сгибание — S.",
                    TouchHint = "В эмуляторе прижми пальцем первую колбу, потом вторую.",
                    Praise = "Система распознала оба жеста." },
                new Lesson { Id = "up", Kind = LessonKind.ReachHeight, Title = "Вверх", Channel = ControlState.Up, TargetOffset = 1.6f, HoldSeconds = 0.4f,
                    Instruction = "Разогни кисть и подними Ростка до кольца.",
                    Hint = "Чем увереннее система узнаёт жест, тем быстрее подъём. Держи кисть ровно.",
                    Praise = "Росток долетел до кольца за {t} с." },
                new Lesson { Id = "rest", Kind = LessonKind.HoldRest, Title = "Нейтраль", HoldSeconds = 1.5f,
                    Instruction = "Верни кисть в нейтральное положение. Пока жеста нет, Росток висит на месте.",
                    Hint = "Расслабь кисть полностью: даже слабый жест сдвигает Ростка.",
                    Praise = "Высота держится, пока кисть в нейтрали." },
                new Lesson { Id = "down", Kind = LessonKind.ReachHeight, Title = "Вниз", Channel = ControlState.Down, TargetOffset = -2.2f, HoldSeconds = 0.4f,
                    Instruction = "Согни кисть и опусти Ростка к нижнему кольцу.",
                    Hint = "Сгибай без поворота кисти, иначе Росток остановится.",
                    Praise = "Росток спустился за {t} с." },
                new Lesson { Id = "band", Kind = LessonKind.HoldBand, Title = "Точность жеста", Channel = ControlState.Up, HoldSeconds = 1.5f,
                    SecondInstruction = "Теперь мягко согни кисть и подержи уровень в светлой полосе второй колбы.",
                    SecondHint = "Уровень второй колбы показывает уверенность сгибания. В эмуляторе половину силы даёт Shift + S.",
                    Instruction = "Разогни кисть и подержи уровень в светлой полосе колбы.",
                    Hint = "Уровень показывает, насколько уверенно распознан жест. Если он выше полосы, разгибай мягче.",
                    TouchHint = "Чем ниже касаешься колбы, тем мягче жест в эмуляторе. Найди место, где уровень встаёт в полосу.",
                    Praise = "Ты держал уверенность разгибания и сгибания в светлых полосах колб." },
                new Lesson { Id = "both", Kind = LessonKind.CoActivationDemo, Title = "Поворот кисти", HoldSeconds = 0.5f,
                    Instruction = "Поверни кисть ладонью вверх или вниз и посмотри, что сделает Росток.",
                    Hint = "В эмуляторе поворот — клавиши W и S вместе.",
                    TouchHint = "В эмуляторе прижми обе колбы одновременно.",
                    Praise = "Росток замер по команде поворота кисти. В комнатах эта команда нужна у крюков, а для подъёма и спуска разгибай и сгибай кисть." },
                new Lesson { Id = "deliver", Kind = LessonKind.Deliver, Title = "Доставка",
                    Instruction = "Проведи Ростка по коридору к цветку и верни кисть в нейтраль над ним, тогда клешня отпустит семя.",
                    Hint = "Смотри на коридор немного впереди. Если задел край, выровняйся, штрафа за это нет.",
                    Praise = "Ты доставил семя к цветку и прошёл обучение." },
            }
        };

        /// <summary>ЭМГ с движением при совместном сокращении и зацеплением крюка через покой.</summary>
        public static readonly ControlTerms EmgMoving = CreateEmgMoving();
        static ControlTerms CreateEmgMoving()
        {
            var t = (ControlTerms)Emg.MemberwiseClone();
            t.CoachWarn = t.CoachTip = "";
            t.AnchorHint = "У крюка расслабь обе мышцы на 0,8 с, и Росток зацепится.";
            t.AnchorHoldHint = t.NeutralAnchorHint;
            t.HeartObjective = t.HeartObjectiveTwoActions;
            t.WaterSwitchHint = t.WaterAutoHint;
            t.Lessons = new List<Lesson>();
            foreach (var original in Emg.Lessons)
            {
                var l = original.Copy();
                if (l.Id == "down") l.Hint = "Напряги вторую мышцу и держи сигнал ровно, чтобы Росток долетел до кольца.";
                if (l.Kind == LessonKind.CoActivationDemo)
                {
                    l.Id = "hook"; l.Kind = LessonKind.HoverHook; l.Title = "Зависание у крюка"; l.HoldSeconds = .8f;
                    l.Instruction = "Расслабь обе мышцы у крюка на 0,8 с. Кольцо покажет, когда Росток зацепится.";
                    l.Hint = "Подержи обе мышцы расслабленными, пока кольцо у крюка не заполнится.";
                    l.TouchHint = "Отпусти обе колбы на 0,8 с, пока Росток рядом с крюком.";
                    l.Praise = "Росток зацепился. Напряги одну мышцу, чтобы продолжить полёт.";
                }
                t.Lessons.Add(l);
            }
            return t;
        }
        public static readonly ControlTerms Pattern2 = CreatePattern2();
        static ControlTerms CreatePattern2()
        {
            var t = (ControlTerms)Pattern.MemberwiseClone();
            t.Both = "нейтраль у крюка"; t.BothVerb = "подержи нейтраль у крюка";
            t.CleanMissionText = "Пройди уровень без смешения команд";
            t.CleanAchievementText = "Пройди уровень без смешения команд.";
            t.CoActivationCountLabel = "намеренных / случайных смешений команд";
            t.BackHint = "Назад: кнопка на экране или системная кнопка «назад»";
            t.DifficultyBackHint = "Кнопка «назад» сохранит подходящий режим и начнёт первую комнату";
            t.AnchorHoldHint = t.NeutralAnchorHint;
            t.HeartObjective = t.HeartObjectiveTwoActions;
            t.WaterSwitchHint = t.WaterAutoHint;
            t.PauseHint = "Пауза: коснись кнопки или нажми системную кнопку «назад».";
            t.AnchorHint = "У крюка подержи кисть в нейтрали 0,8 с, и Росток зацепится.";
            t.CoachWarn = t.CoachTip = "";
            t.Lessons = new List<Lesson>();
            foreach (var original in Pattern.Lessons)
            {
                var l = original.Copy();
                if (l.Kind == LessonKind.CoActivationDemo)
                {
                    l.Id = "hook"; l.Kind = LessonKind.HoverHook; l.Title = "Зависание у крюка"; l.HoldSeconds = .8f;
                    l.Instruction = "Верни кисть в нейтраль у крюка и подержи 0,8 с. Кольцо покажет, когда Росток зацепится.";
                    l.Hint = "Оставь кисть в нейтрали, пока кольцо у крюка не заполнится.";
                    l.TouchHint = "Отпусти обе колбы на 0,8 с, пока Росток рядом с крюком.";
                    l.Praise = "Росток зацепился за крюк. Разогни или согни кисть, чтобы продолжить полёт.";
                }
                if (l.Id == "down") l.Hint = "Согни кисть и держи жест ровно, чтобы Росток долетел до кольца.";
                t.Lessons.Add(l);
            }
            return t;
        }
        /// <summary>SignalHub обновляет словарь при смене источника или способа управления.</summary>
        public static ControlTerms Current = Emg;

        public static ControlTerms For(SignalSourceKind kind, int gestures = 6, CoContractionMode coContraction = CoContractionMode.Stand) => kind == SignalSourceKind.PatternStreamEmulator || kind == SignalSourceKind.HostPattern ? (gestures == 2 ? Pattern2 : Pattern) : coContraction == CoContractionMode.Stand ? Emg : EmgMoving;

        /// <summary>Подставляет в {t} время урока в секундах с десятичной запятой.</summary>
        public static string FormatPraise(string praise, float lessonSeconds)
            => praise == null ? null : praise.Replace("{t}", lessonSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ','));
    }
}
