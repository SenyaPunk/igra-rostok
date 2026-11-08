using System;

namespace Rostok.Core
{
    public enum DifficultyLevel { Gentle = 0, Normal = 1, Precise = 2 }

    public enum SignalSourceKind { ChannelEmulator = 0, PatternStreamEmulator = 1 }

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
            VerticalSpeed = vertical; BandMin = bandMin; BandMax = bandMax; DeliverRestSeconds = deliverRest;
        }

        public static DifficultyProfile For(DifficultyLevel level)
        {
            switch (level)
            {
                case DifficultyLevel.Gentle:
                    return new DifficultyProfile("Мягкий",
                        "Широкий коридор и медленный полёт. Для первых дней с протезом и для дней, когда мышцы устали.",
                        1.6f, 1.4f, 2.4f, 0.20f, 0.65f, 0.8f);
                case DifficultyLevel.Precise:
                    return new DifficultyProfile("Точный",
                        "Узкий коридор, быстрее темп и строгий диапазон силы. Когда управление уже уверенное.",
                        0.95f, 2.2f, 2.8f, 0.30f, 0.55f, 1.2f);
                default:
                    return new DifficultyProfile("Обычный",
                        "Сбалансированный темп. Подходит, когда вверх, вниз и покой получаются без ошибок.",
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
        public bool Vibration = true;
        /// <summary>Разрешить касания пунктов меню в дополнение к сигналам (для отладки и сопровождающего).</summary>
        public bool TouchMenus = true;
    }

    [Serializable]
    public class GameSettings
    {
        public int Version = 1;
        public ChannelSettings Channels = new ChannelSettings();
        public DifficultyLevel Difficulty = DifficultyLevel.Gentle;
        public bool AdaptiveDifficulty = true;
        public SignalSourceKind Source = SignalSourceKind.ChannelEmulator;
        public AudioSettings Audio = new AudioSettings();
        public AccessibilitySettings Accessibility = new AccessibilitySettings();

        public DifficultyProfile Profile => DifficultyProfile.For(Difficulty);

        public void Sanitize()
        {
            Channels ??= new ChannelSettings();
            Audio ??= new AudioSettings();
            Accessibility ??= new AccessibilitySettings();
            Channels.Sanitize();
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
        public int HighestUnlockedLevel; // 0 = только обучение
        public int TotalSeeds;
        public int SessionsPlayed;
        public float BestIsolation = -1f;
    }
}
