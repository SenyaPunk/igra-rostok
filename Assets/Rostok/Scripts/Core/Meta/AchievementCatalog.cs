using System;
using System.Collections.Generic;

namespace Rostok.Core.Meta
{
    /// <summary>Сохраняемое описание достижения с коротким текстом для экрана наград.</summary>
    [Serializable]
    public sealed class AchievementDefinition
    {
        public string Id;
        public string Title;
        public string Description;
    }

    /// <summary>Общий список достижений; идентификаторы сохраняются между версиями игры.</summary>
    public static class AchievementCatalog
    {
        public static IReadOnlyList<AchievementDefinition> All => Array.AsReadOnly(new[]
        {
            Define("first_seed", "Первое семя", "Собери первое семя."),
            Define("first_session", "Первая комната", "Заверши первую комнату."),
            Define("sessions_10", "Десять комнат", "Заверши 10 комнат."),
            Define("week_streak", "Неделя занятий", "Занимайся 7 дней подряд."),
            Define("isolation_95", ControlTerms.Current.IsolationAchievementTitle, ControlTerms.Current.IsolationAchievementText),
            Define("force_80", ControlTerms.Current.ForceAchievementTitle, ControlTerms.Current.ForceAchievementText),
            Define("quick_reaction", "Быстрый ответ", "Реагируй в среднем не дольше 0,6 с за занятие."),
            Define("anchors_50", "Надёжный захват", "Зацепись за крюк 50 раз."),
            Define("seeds_100", "Сто семян", "Собери 100 семян."),
            Define("gates_10", "Открытый путь", "Открой 10 шлюзов."),
            Define("flowers_20", "Цветущий сад", "Полей 20 цветов."),
            Define("precise_level", "Точный полёт", "Пройди уровень в режиме «Точный»."),
            Define("clean_level", "Чистое управление", ControlTerms.Current.CleanAchievementText),
            Define("three_stars", "Три звезды", "Получи 3 звезды за уровень."),
            Define("all_stars", "Весь маршрут", "Пройди все три комнаты на 3 звезды.")
        });


        static AchievementDefinition Define(string id, string title, string description)
        {
            return new AchievementDefinition { Id = id, Title = title, Description = description };
        }
    }
}
