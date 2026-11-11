using System.Collections.Generic;

namespace Rostok.Core
{
    /// <summary>
    /// Словари управления для двух источников сигнала:
    /// - Поток 1 (два канала ЭМГ): «мышца левой колбы», «мышца правой колбы», обе сразу — совместное сокращение;
    /// - Поток 2 (СПППР): «разгибание кисти», «сгибание кисти», действие 3 — поворот кисти (пронация/супинация), покой — нейтраль.
    /// Все UI-строки, где упоминается способ управления, берутся отсюда (ControlTerms.Current).
    /// </summary>
    public sealed class ControlTerms
    {
        public string CalibrationMenuNote, GentleDescription, DocumentHint;
        public string CalibrationPurpose, CalibrationNavigation, CalibrationRest, CalibrationFirst, CalibrationSecond, CalibrationThresholds;
        public string[] CalibrationSteps;
        public string RecommendationIsolation, RecommendationForce, DifficultyBackHint;

        public string Up, Down, Both, Rest;            // «мышца левой колбы» / «разгибание кисти» …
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
        public string AnchorHint;                       // legacy integration field; unused
        public string PauseHint;                        // как открыть паузу сигналом
        public bool CalibrationApplies;                 // калибровка порогов — только для ЭМГ
        public string WaterObjective;
        public string FeedbackConfusionTag, FeedbackRestTag, ForceAchievementTitle;
        public string HeartObjective, HeartObjectiveTwoActions, AnchorHoldHint, NeutralAnchorHint, WaterSwitchHint, WaterForceName, WateringToast, WaterAutoHint, FinishLevelHint, HeartFinishHint, LevelPauseRest, CoActivationCountLabel, CleanMissionText, BandMissionText, RestBeforeGateMissionText, IsolationAchievementTitle, IsolationAchievementText, CleanAchievementText, ForceAchievementText;
        public List<Lesson> Lessons;
        public string PauseStarting, ReceiverNotice;
        public string GripEnterHint, GripForceHint, GripCrackedHint, GripExitHint;
        public string ModeEntryCaption, GripForceCaption, ForceBandCaption;

        public static readonly ControlTerms Emg = new ControlTerms
        {
            SourceNames = new[] { "Два канала ЭМГ", "Поток СПППР", "ЭМГ из приложения", "СПППР из приложения" },
            CoContractionChoices = new[] { "Росток стоит", "Приоритет левой колбы", "Последняя активная колба" },
            PatternGestureChoices = new[] { "2 + нейтраль", "6 + нейтраль" },
            PatternGesturesLabel = "Жесты СПППР",
            CoContractionLabel = "Обе мышцы сразу",
            FeedbackConfusionTag = "путаю мышцы", FeedbackRestTag = "сложно расслабить руку", ForceAchievementTitle = "Ровная сила",
            CalibrationPurpose = "Игра измерит, как сильно ты напрягаешь каждую мышцу, и сама подберёт пороги колб.",
            CalibrationRest = "Расслабь обе мышцы",
            CalibrationFirst = "Напряги мышцу левой колбы",
            CalibrationSecond = "Напряги мышцу правой колбы",
            CalibrationThresholds = "Готово. Игра запомнила силу твоих мышц",
            RecommendationIsolation = "мышцы работали по одной {0}% времени",
            RecommendationForce = "сила держалась в полосе {0}% времени",
            Up = "мышца левой колбы", Down = "мышца правой колбы", Both = "обе мышцы сразу", Rest = "покой",
            UpVerb = "напряги мышцу левой колбы", DownVerb = "напряги мышцу правой колбы", BothVerb = "напряги обе мышцы", RestVerb = "расслабь руку",
            Masthead = "Тренажёр управления протезом",
            MenuHint = "Левая колба - выше, правая - ниже. Подержи, чтобы выбрать.",
            EditHint = "Левая колба прибавляет, правая убавляет. Подержи, чтобы сохранить.",
            IntroBothToast = "Для начала хватит одной мышцы.",
            IsolationLabel = "времени мышцы работали по одной",
            CoachWarn = "Расслабь одну мышцу, чтобы продолжить полёт",
            CoachTip = "Расслабь одну мышцу, чтобы продолжить полёт",
            AnchorHint = "",
            PauseStarting = "Пауза: держи обе мышцы",
            ReceiverNotice = "Расслабь руку над приёмником — семена посадятся",
            PauseHint = "Пауза: напряги обе мышцы на 2 секунды.",
            BackHint = "Назад: обе мышцы на 2 секунды",
            DocumentHint = "Левая колба — выше, правая — ниже. Подержи, чтобы выбрать.",
            ChannelBalanceLabel = "Работа колб: левая {a}%, правая {b}%",
            ForceControlLabel = "времени сила держалась в светлой полосе",
            CalibrationApplies = true,
            CalibrationMenuNote = "Измерить покой и силу обеих мышц",
            GentleDescription = "Широкий коридор, медленный полёт и широкая светлая полоса",
            AnchorHoldHint = "",
            NeutralAnchorHint = "",
            WaterForceName = "Сила",
            LevelPauseRest = "Расслабь руку и продолжай, когда захочешь.",
            CoActivationCountLabel = "намеренных / случайных сокращений обеих мышц",
            CleanMissionText = "Пройди комнату, напрягая мышцы по одной",
            BandMissionText = "Держи подсвеченную колбу в светлой полосе",
            RestBeforeGateMissionText = "Расслабляй мышцы перед шлюзами",
            IsolationAchievementTitle = "Одна мышца",
            IsolationAchievementText = "Напрягай мышцы по одной во время полёта",
            CleanAchievementText = "Пройди комнату, напрягая мышцы по одной",
            ForceAchievementText = "Держи подсвеченную колбу в светлой полосе",
            Lessons = new List<Lesson>()
        };

        public static readonly ControlTerms Pattern = new ControlTerms
        {
            SourceNames = new[] { "Два канала ЭМГ", "Поток СПППР", "ЭМГ из приложения", "СПППР из приложения" },
            CoContractionChoices = new[] { "Росток стоит", "Приоритет левой колбы", "Последняя активная колба" },
            PatternGestureChoices = new[] { "2 + нейтраль", "6 + нейтраль" },
            PatternGesturesLabel = "Жесты СПППР",
            CoContractionLabel = "Совместный сигнал ЭМГ",
            FeedbackConfusionTag = "путаю жесты", FeedbackRestTag = "сложно держать нейтраль", ForceAchievementTitle = "Ровный жест",
            CalibrationPurpose = "СПППР передаёт готовые жесты. Пороги колб измерять не нужно.",
            CalibrationRest = "Верни кисть в нейтраль",
            CalibrationFirst = "Разогни кисть",
            CalibrationSecond = "Согни кисть",
            CalibrationThresholds = "Готово. Пороги: разгибание {0}%, сгибание {1}%",
            RecommendationIsolation = "жесты распознавались без смешения {0}% времени",
            RecommendationForce = "уверенность жеста держалась в полосе {0}% времени",
            Up = "разгибание кисти", Down = "сгибание кисти", Both = "поворот кисти", Rest = "нейтраль",
            UpVerb = "разогни кисть", DownVerb = "согни кисть", BothVerb = "поверни кисть", RestVerb = "верни кисть в нейтраль",
            Masthead = "Тренажёр управления протезом жестами кисти. Разгибание поднимает Ростка, сгибание опускает.",
            MenuHint = "Коротко разогни кисть — строка выше, согни — ниже. Подержи жест, чтобы выбрать.",
            EditHint = "Разгибание прибавляет, сгибание убавляет. Подержи жест, чтобы сохранить.",
            IntroBothToast = "Для начала хватит одного жеста: разгибания или сгибания.",
            IsolationLabel = "времени жесты распознавались без смешения",
            CoachWarn = "Верни кисть в нейтраль, чтобы продолжить полёт",
            CoachTip = "Сгибай и разгибай кисть без поворота",
            AnchorHint = "",
            PauseStarting = "Пауза: держи поворот кисти",
            ReceiverNotice = "Верни кисть в нейтраль — семена посадятся",
            PauseHint = "Пауза: держи кисть повёрнутой 2 секунды.",
            BackHint = "Назад: поверни кисть на 2 секунды",
            DocumentHint = "Коротко разогни кисть — строка выше, согни — ниже. Подержи жест, чтобы выбрать.",
            ChannelBalanceLabel = "Время жестов: разгибание {a}%, сгибание {b}% от всей тренировки.",
            ForceControlLabel = "времени уверенность жеста держалась в светлой полосе",
            CalibrationApplies = false,
            CalibrationMenuNote = "Нужна только для двух каналов ЭМГ",
            GentleDescription = "Широкий коридор, медленный полёт и широкая светлая полоса",
            AnchorHoldHint = "",
            NeutralAnchorHint = "",
            WaterForceName = "Уверенность жеста",
            LevelPauseRest = "Верни кисть в нейтраль и продолжай, когда захочешь.",
            CoActivationCountLabel = "намеренных / случайных поворотов кисти",
            CleanMissionText = "Пройди комнату без случайных поворотов кисти",
            BandMissionText = "Держи подсвеченную колбу в светлой полосе",
            RestBeforeGateMissionText = "Верни кисть в нейтраль перед шлюзом",
            IsolationAchievementTitle = "Один жест",
            IsolationAchievementText = "Выполняй жесты по одному во время полёта",
            CleanAchievementText = "Пройди комнату без случайных поворотов кисти.",
            ForceAchievementText = "Держи подсвеченную колбу в светлой полосе",
            Lessons = new List<Lesson>()
        };

        public static readonly ControlTerms EmgMoving = CreateEmgMoving();
        static ControlTerms CreateEmgMoving()
        {
            var t=(ControlTerms)Emg.MemberwiseClone();t.CoachWarn=t.CoachTip="";return t;
        }
        public static readonly ControlTerms Pattern2 = CreatePattern2();
        static ControlTerms CreatePattern2()
        {
            var t=(ControlTerms)Pattern.MemberwiseClone();
            t.PauseHint="Пауза: коснись кнопки «Пауза»";
            t.BackHint="Назад: коснись кнопки «Назад»";
            t.DifficultyBackHint="Коснись режима, чтобы начать комнату";
            t.CoachWarn=t.CoachTip="";
            return t;
        }
        static readonly Dictionary<ControlTerms,ControlTerms> Mirrored=new Dictionary<ControlTerms,ControlTerms>();
        static ControlTerms _current=Emg;
        public static bool GaugeMirrored;
        public static string GaugeSide(int channel) => (channel==1)^GaugeMirrored?"левую":"правую";
        public static string HoldBand(int channel) => "Держи уровень "+(GaugeSide(channel)=="правую"?"правой":"левой")+" колбы в светлой полосе";
        // Handedness only mirrors the gauges; it must never invert the movement channels.
        public static ControlState StrengthRiseChannel => ControlState.Up;
        public static string StrengthInstruction(int channel, bool rising) => "Держи " + GaugeSide(channel) +
            " колбу в полосе — Росток " + (rising ? "поднимется" : "опустится") + " к кольцу";
        public static string StrengthRetryHint => "Держи уровень в светлой зоне ровно";
        public static string ReleaseHand => "Отпусти руку";
        public static ControlTerms Current { get {
            if(!GaugeMirrored)return _current;
            if(Mirrored.TryGetValue(_current,out var saved))return saved;
            var t=(ControlTerms)_current.MemberwiseClone();
            foreach(var field in typeof(ControlTerms).GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance))
                if(field.FieldType==typeof(string))field.SetValue(t,Mirror((string)field.GetValue(t)));
                else if(field.FieldType==typeof(string[])){var values=(string[])field.GetValue(t);if(values!=null){var copy=new string[values.Length];for(int i=0;i<values.Length;i++)copy[i]=Mirror(values[i]);field.SetValue(t,copy);}}
            t.Lessons=new List<Lesson>();
            foreach(var original in _current.Lessons){var l=original.Copy();foreach(var field in typeof(Lesson).GetFields())if(field.FieldType==typeof(string))field.SetValue(l,Mirror((string)field.GetValue(l)));t.Lessons.Add(l);}
            
            Mirrored[_current]=t;return t;
        } set {_current=value??Emg;} }
        static string Mirror(string value) => value == null ? null : System.Text.RegularExpressions.Regex.Replace(value,
            @"\b(лев|прав)(ая|ой|ую|ый|ое|ого|ому|ом|ым|ые|ых|ыми)\b", match => {
                bool upper=char.IsUpper(match.Value[0]); bool left=match.Groups[1].Value.ToLowerInvariant()=="лев";
                return (left?(upper?"Прав":"прав"):(upper?"Лев":"лев"))+match.Groups[2].Value;
            }, System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        static ControlTerms()
        {
            foreach(var t in new[]{Emg,Pattern,EmgMoving,Pattern2}) {
                bool pattern=t==Pattern||t==Pattern2;
                t.PatternGesturesNote="Подлети к кольцу: Росток пристыкуется сам";
                t.CoContractionNote=pattern?"Поворот кисти на 2 секунды открывает паузу":"Обе мышцы на 2 секунды открывают паузу";
                t.WaterObjective="Подлети к шлюзу. Держи подсвеченную колбу в светлой полосе.";
                t.ModeEntryCaption=t.GripEnterHint="Подлети к кольцу: Росток пристыкуется сам";
                t.GripForceCaption=t.GripForceHint="Держи правую колбу в светлой полосе";
                t.ForceBandCaption="Держи подсвеченную колбу в светлой полосе";
                t.GripCrackedHint="Верни уровень колбы в светлую полосу";
                t.GripExitHint="Семя взято: Росток продолжит полёт сам";
                t.WaterSwitchHint=t.WaterAutoHint="Подлети к цветку. Держи подсвеченную колбу в светлой полосе.";
                t.WateringToast="Держи подсвеченную колбу в светлой полосе";
                t.HeartObjective=t.HeartObjectiveTwoActions="Подлети к цветам и держи подсвеченную колбу в полосе";
                t.FinishLevelHint="Долети до приёмника: Росток доставит семена";
                t.HeartFinishHint="Держи подсвеченную колбу в полосе: цветок раскроется";
                t.IntroText="Колбы показывают сигнал. Левая поднимает Ростка, правая опускает.";
                t.AnyHoldToChoose="Подержи одну колбу, чтобы выбрать";
                t.MenuHint="Левая колба — выше, правая — ниже. Подержи, чтобы выбрать.";
                t.EditHint="Левая колба прибавляет, правая убавляет. Подержи, чтобы сохранить.";
                // Все экраны используют ту же навигационную формулировку, что и главное меню.
                t.DocumentHint=t.MenuHint;
                t.PauseText="Выбери «Продолжить», когда захочешь лететь дальше.";
                t.GaugeUp="вверх";t.GaugeDown="вниз";
                t.CalibrationNavigation=t.MenuHint;
                t.CalibrationSteps=pattern?new[]{"Верни кисть в нейтраль","Разогни кисть","Согни кисть"}:new[]{"Расслабь руку","Напряги мышцу левой колбы","Напряги мышцу правой колбы"};
                t.DifficultyBackHint="Выбери режим, чтобы начать первую комнату";
                if(t==Pattern2)t.CoContractionNote="Коснись кнопки «Пауза», чтобы отдохнуть";
                t.IntroText=pattern?"Сделай любой жест, чтобы начать":"Напряги любую мышцу, чтобы начать";
                t.Lessons=new List<Lesson>{
                    new Lesson{Id="up",Kind=LessonKind.ReachHeight,Channel=ControlState.Up,TargetOffset=1.6f,Title="Вверх",HoldSeconds=.4f,
                        Instruction=pattern?"Разогни кисть: Росток поднимется к кольцу":"Напряги мышцу левой колбы: Росток поднимется",
                        Hint="Подними Ростка до кольца",Praise="Росток долетел до верхнего кольца"},
                    new Lesson{Id="down",Kind=LessonKind.ReachHeight,Channel=ControlState.Down,TargetOffset=-2.2f,Title="Вниз",HoldSeconds=.4f,
                        Instruction=pattern?"Согни кисть: Росток опустится к кольцу":"Напряги мышцу правой колбы: Росток опустится",
                        Hint="Опусти Ростка до нижнего кольца",Praise="Росток долетел до нижнего кольца"},
                    new Lesson{Id="band",Kind=LessonKind.StrengthFlight,Channel=ControlState.Up,Title="Сила",HoldSeconds=2f,
                        Instruction="Держи подсвеченную колбу в светлой полосе",Hint="Ровная сила даёт ровную скорость. Следуй пунктирной диагонали",TouchHint="Держи палец на одной высоте в подсвеченной колбе",Praise="Росток пролетел четыре кольца"},
                    new Lesson{Id="both",Kind=t==Pattern2?LessonKind.HoldRest:LessonKind.CoActivationDemo,Title="Пауза",HoldSeconds=2f,
                        Instruction=t==Pattern2?"Коснись кнопки «Пауза», чтобы отдохнуть":pattern?"Поверни кисть на 2 секунды: откроется пауза":"Напряги обе мышцы на 2 секунды: откроется пауза",
                        Hint=t==Pattern2?"Кнопка «Пауза» находится внизу экрана":"Подержи обе колбы, чтобы открыть паузу",TouchHint=t==Pattern2?"Коснись кнопки «Пауза»":"Прижми обе колбы двумя пальцами",Praise="Так можно остановить занятие и отдохнуть"},
                    new Lesson{Id="deliver",Kind=LessonKind.Deliver,Title="Полёт по коридору",
                        Instruction="Проведи Ростка по коридору к приёмнику",Hint="Опусти Ростка в приёмник",Praise="Обучение пройдено"}
                };
            }
        }

        public static ControlTerms For(SignalSourceKind kind, int gestures = 6, CoContractionMode coContraction = CoContractionMode.Stand) => kind == SignalSourceKind.PatternStreamEmulator || kind == SignalSourceKind.HostPattern ? (gestures == 2 ? Pattern2 : Pattern) : coContraction == CoContractionMode.Stand ? Emg : EmgMoving;

        /// <summary>Подставляет в {t} время урока в секундах с десятичной запятой.</summary>
        public static string FormatPraise(string praise, float lessonSeconds)
            => praise == null ? null : praise.Replace("{t}", lessonSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ','));
    }
}
