using System;

namespace Rostok.Core.Meta
{
    /// <summary>Входные метрики очков: точность 0–1, реакция в секундах и число выполненных действий.</summary>
    [Serializable]
    public sealed class ScoreMetrics
    {
        public float Accuracy;
        public int ActionCount;
        public int AccidentalCoActivations;
        public float AverageReactionSeconds = -1f;
        public float ReferenceReactionSeconds = 1.5f;
        public int CollectedCount;
        public int AvailableCollectibles;
    }

    /// <summary>Очки, звёзды и отдельные составляющие результата для экрана итогов.</summary>
    [Serializable]
    public sealed class ScoreResult
    {
        public int Score;
        public int Stars;
        public float Performance;
        public float Accuracy;
        public float Cleanliness;
        public float Speed;
        public float Collection;
    }

    /// <summary>Детерминированная оценка управления с отдельными порогами звёзд для каждого режима.</summary>
    public static class ScoreCalculator
    {
        /// <summary>Считает очки; если механики реакции или сбора нет, её вес исключается из формулы.</summary>
        public static ScoreResult Calculate(ScoreMetrics metrics, DifficultyLevel difficulty, bool completed = true)
        {
            if (metrics == null) throw new ArgumentNullException(nameof(metrics));
            var result = new ScoreResult();
            result.Accuracy = MetaNumbers.Unit(metrics.Accuracy);
            result.Cleanliness = metrics.ActionCount > 0
                ? MetaNumbers.Unit(1f - (float)Math.Max(0, metrics.AccidentalCoActivations) / metrics.ActionCount) : 0f;
            result.Speed = MetaNumbers.Finite(metrics.AverageReactionSeconds) && metrics.AverageReactionSeconds >= 0f
                && MetaNumbers.Finite(metrics.ReferenceReactionSeconds) && metrics.ReferenceReactionSeconds > 0f
                ? MetaNumbers.Unit(1f - metrics.AverageReactionSeconds / metrics.ReferenceReactionSeconds) : 0f;
            result.Collection = metrics.AvailableCollectibles > 0
                ? MetaNumbers.Unit((float)metrics.CollectedCount / metrics.AvailableCollectibles) : 0f;
            // Качество Q = (0.40*точность + 0.25*чистота + 0.15*скорость + 0.20*сбор) / сумму доступных весов.
            // Вес точности всегда доступен. Чистота доступна при ActionCount>0, скорость при наличии реакции,
            // сбор при AvailableCollectibles>0. Так отсутствие механики не делает три звезды недостижимыми.
            // Очки = округление(1000*Q). Незавершённая попытка получает половину очков и 0 звёзд.
            // Звёзды: Мягкий 35/60/80%, Обычный 45/70/88%, Точный 55/78/93%.
            bool hasReaction = MetaNumbers.Finite(metrics.AverageReactionSeconds) && metrics.AverageReactionSeconds >= 0f
                && MetaNumbers.Finite(metrics.ReferenceReactionSeconds) && metrics.ReferenceReactionSeconds > 0f;
            float weight = .40f + (metrics.ActionCount > 0 ? .25f : 0f)
                + (hasReaction ? .15f : 0f) + (metrics.AvailableCollectibles > 0 ? .20f : 0f);
            result.Performance = MetaNumbers.Unit((.40f * result.Accuracy + .25f * result.Cleanliness
                + .15f * result.Speed + .20f * result.Collection) / weight);
            result.Score = (int)Math.Round(1000f * result.Performance * (completed ? 1f : .5f), MidpointRounding.AwayFromZero);
            float first = .45f, second = .70f, third = .88f;
            if (difficulty == DifficultyLevel.Gentle) { first = .35f; second = .60f; third = .80f; }
            if (difficulty == DifficultyLevel.Precise) { first = .55f; second = .78f; third = .93f; }
            result.Stars = !completed ? 0 : result.Performance >= third ? 3 : result.Performance >= second ? 2 : result.Performance >= first ? 1 : 0;
            return result;
        }
    }
}
