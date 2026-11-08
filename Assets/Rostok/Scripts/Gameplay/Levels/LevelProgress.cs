using System;
using Rostok.Core.Levels;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    /// <summary>
    /// Локальное открытие комнат. Ключи отделены от PlayerProgress, чтобы ветка мета-систем
    /// могла заменить хранилище без миграции общих полей и сцены.
    /// </summary>
    public static class LevelProgress
    {
        const string Prefix = "rostok.levels.v1.";

        public static int Stars(string id) => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + id + ".stars", 0), 0, 3);
        public static bool Completed(string id) => PlayerPrefs.GetInt(Prefix + id + ".complete", 0) != 0;

        public static bool IsUnlocked(int index)
        {
            if (index < 0 || index >= LevelCatalog.Ids.Count) return false;
            if (!RostokApp.Instance.Progress.TutorialCompleted) return false;
            return index == 0 || Completed(LevelCatalog.Ids[index - 1]);
        }

        public static void Complete(string id, int stars)
        {
            if (IndexOf(id) < 0) throw new ArgumentException("Неизвестная комната", nameof(id));
            PlayerPrefs.SetInt(Prefix + id + ".complete", 1);
            PlayerPrefs.SetInt(Prefix + id + ".stars", Mathf.Max(Stars(id), Mathf.Clamp(stars, 0, 3)));
            PlayerPrefs.Save();
        }

        public static int IndexOf(string id)
        {
            for (int i = 0; i < LevelCatalog.Ids.Count; i++)
                if (LevelCatalog.Ids[i] == id) return i;
            return -1;
        }

        public static string StarText(string id) => StarText(Stars(id));
        public static string StarText(int count) => $"{Mathf.Clamp(count, 0, 3)}/3 звезды";
    }
}
