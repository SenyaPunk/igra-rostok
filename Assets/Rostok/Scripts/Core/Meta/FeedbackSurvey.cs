using System;
using System.Collections.Generic;

namespace Rostok.Core.Meta
{
    /// <summary>Короткий опрос после занятия; отсутствие ответа обозначается оценкой 0.</summary>
    [Serializable]
    public sealed class FeedbackSurvey
    {
        public int Rating;
        public List<string> Tags = new List<string>();

        public static IReadOnlyList<string> AllowedTags => Array.AsReadOnly(new[]
        {
            ControlTerms.Current.FeedbackRestTag, ControlTerms.Current.FeedbackConfusionTag, "устаёт рука", "непонятно, что делать", "всё понятно"
        });

        public bool IsValid()
        {
            if (Rating < 1 || Rating > 5 || Tags == null) return false;
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tag in Tags)
                if (!ContainsTag(tag) || !unique.Add(tag)) return false;
            return !Tags.Contains("всё понятно") || Tags.Count == 1;
        }

        public void ApplyTo(SessionRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (!IsValid()) throw new ArgumentException("Оценка должна быть от 1 до 5, теги — из списка без повторов.");
            record.SurveyRating = Rating;
            record.DifficultyTags = new List<string>(Tags);
        }

        static bool ContainsTag(string tag)
        {
            foreach (var allowed in AllowedTags) if (allowed == tag) return true;
            return false;
        }
    }
}
