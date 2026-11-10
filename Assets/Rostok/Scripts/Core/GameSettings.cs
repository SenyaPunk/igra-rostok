using System;

namespace Rostok.Core
{
    public enum DifficultyLevel { Gentle = 0, Normal = 1, Precise = 2 }

    public enum GraphicsQualityLevel { High = 0, Economy = 1 }

    public enum SignalSourceKind { ChannelEmulator = 0, PatternStreamEmulator = 1, HostEmg = 2, HostPattern = 3 }
    public enum CoContractionMode { Stand = 0, First = 1, Latest = 2 }
    public enum HealthyHand { Right = 0, Left = 1 }

    public static class ForceBand
    {
        public const float MinimumWidth = .12f;
        public static void Widen(ref float min, ref float max)
        {
            float width = Math.Min(1f, Math.Max(MinimumWidth, max-min));
            float center = (min+max)*.5f;
            min = Math.Max(0f, Math.Min(1f-width, center-width*.5f));
            max = min+width;
        }
    }

    /// <summary>Параметры трассы, зависящие от сложности. Единицы — метры игрового мира.</summary>
    public readonly struct DifficultyProfile
    {
        public readonly string Title;
        public readonly string Description;
        /// <summary>Половина ширины коридора полёта.</summary>
        public readonly float CorridorHalfHeight;
        /// <summary>Скорость продвижения по маршруту.</summary>
        public readonly float ForwardSpeed;
        /// <summary>Максимальная вертикальная скорость при полном сокращении.</summary>
        public readonly float VerticalSpeed;
        /// <summary>Целевой диапазон силы сокращения (для заданий на контроль силы).</summary>
        public readonly float BandMin;
        public readonly float BandMax;
        /// <summary>Сколько секунд нужно расслабиться у цели для доставки.</summary>
        public readonly float DeliverRestSeconds;

        public DifficultyProfile(string title, string description, float corridor, float forward, float vertical, float bandMin, float bandMax, float deliverRest)
        {
            Title = title; Description = description; CorridorHalfHeight = corridor; ForwardSpeed = forward;
            ForceBand.Widen(ref bandMin,ref bandMax);
            VerticalSpeed = vertical; BandMin = bandMin; BandMax = bandMax; DeliverRestSeconds = deliverRest;
        }

        public static DifficultyProfile For(DifficultyLevel level)
        {
            switch (level)
            {
                case DifficultyLevel.Gentle:
                    return new DifficultyProfile("Мягкий",
                        ControlTerms.Current.GentleDescription,
                        1.6f, 1.4f, 2.4f, 0.20f, 0.65f, 0.8f);
                case DifficultyLevel.Precise:
                    return new DifficultyProfile("Точный",
                        "Узкий коридор, быстрый полёт и узкая светлая полоса",
                        0.95f, 2.2f, 2.8f, 0.30f, 0.55f, 1.2f);
                default:
                    return new DifficultyProfile("Обычный",
                        "Средний коридор, обычная скорость и широкая светлая полоса",
                        1.25f, 1.8f, 2.6f, 0.25f, 0.60f, 1.0f);
            }
        }
    }

    [Serializable]
    public class AudioSettings
    {
        public float Music = 0.6f;
        public float Effects = 0.8f;
    }

    [Serializable]
    public class AccessibilitySettings
    {
        public bool LargeText;
        public bool HighContrast;
        public bool ReduceMotion;
        public bool AlwaysShowCorridor;
        public bool CorridorVisibilityChosen;
        public bool ShowCorridor => CorridorVisibilityChosen ? AlwaysShowCorridor
            : AlwaysShowCorridor || LargeText || HighContrast;
        public void SetAlwaysShowCorridor(bool value)
        {
            AlwaysShowCorridor = value;
            CorridorVisibilityChosen = true;
        }
        public bool Vibration = true;
        /// <summary>Разрешить касания пунктов меню в дополнение к сигналам (для отладки и сопровождающего).</summary>
        public bool TouchMenus = true;
    }

    [Serializable]
    public class GameSettings
    {
        public int Version = 2;
        // Missing fields in v1 saves deliberately trigger device selection once.
        public bool GraphicsInitialized;
        public bool GraphicsAutoCalibrated;
        public GraphicsQualityLevel GraphicsQuality = GraphicsQualityLevel.High;
        public ChannelSettings Channels = new ChannelSettings();
        public DifficultyLevel Difficulty = DifficultyLevel.Gentle;
        public bool AdaptiveDifficulty = true;
        // An opt-out keeps repeats enabled when this field is absent from an older save.
        public bool SkipRepeatedRoomIntros;
        public bool ShowRepeatedRoomIntros { get => !SkipRepeatedRoomIntros; set => SkipRepeatedRoomIntros = !value; }
        public SignalSourceKind Source = SignalSourceKind.ChannelEmulator;
        public HealthyHand HealthyHand = HealthyHand.Right;
        public int PatternGestures = 6;
        public CoContractionMode CoContraction = CoContractionMode.Stand;
        public AudioSettings Audio = new AudioSettings();
        public AccessibilitySettings Accessibility = new AccessibilitySettings();

        public bool IsPattern => Source == SignalSourceKind.PatternStreamEmulator || Source == SignalSourceKind.HostPattern;
        public bool HasAction3 => !IsPattern || PatternGestures != 2;
        public bool HoverHooks => !HasAction3 || (!IsPattern && CoContraction != CoContractionMode.Stand);
        public DifficultyProfile Profile => DifficultyProfile.For(Difficulty);

        public void Sanitize()
        {
            if (!Enum.IsDefined(typeof(GraphicsQualityLevel), GraphicsQuality))
            {
                GraphicsQuality = GraphicsQualityLevel.High;
                GraphicsInitialized = false;
                GraphicsAutoCalibrated = false;
            }
            Channels ??= new ChannelSettings();
            if (Version < 2)
            {
                // Missing fields in older JSON must retain the former shared dead-zone behavior.
                Channels.DeadZone1 = Channels.DeadZone2 = -1f;
                Version = 2;
            }
            Audio ??= new AudioSettings();
            Accessibility ??= new AccessibilitySettings();
            Channels.Sanitize();
            PatternGestures = PatternGestures == 2 ? 2 : 6;
            if (!Enum.IsDefined(typeof(CoContractionMode), CoContraction)) CoContraction = CoContractionMode.Stand;
            if (!Enum.IsDefined(typeof(HealthyHand), HealthyHand)) HealthyHand = HealthyHand.Right;
            Audio.Music = Clamp01(Audio.Music);
            Audio.Effects = Clamp01(Audio.Effects);
            if (!Enum.IsDefined(typeof(DifficultyLevel), Difficulty)) Difficulty = DifficultyLevel.Gentle;
            if (!Enum.IsDefined(typeof(SignalSourceKind), Source)) Source = SignalSourceKind.ChannelEmulator;
        }

        static float Clamp01(float v) => float.IsNaN(v) ? 0f : v < 0 ? 0 : v > 1 ? 1 : v;
    }

    /// <summary>Прогресс игрока, сохраняется локально.</summary>
    [Serializable]
    public class PlayerProgress
    {
        public int Version = 1;
        public bool TutorialCompleted;
        public bool CalibrationOffered;
        public int HighestUnlockedLevel; // 0 = только обучение
        public int TotalSeeds;
        public int SessionsPlayed;
        public float BestIsolation = -1f;
    }
}
