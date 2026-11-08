using System.Collections.Generic;
using Rostok.Core.Levels;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Параметры следующей загрузки единой сцены Level.</summary>
    public static class LevelSession
    {
        public const string SceneName = "Level";
        public static string SelectedId = "seed-hall";
        public static float Adaptation = 0.5f;
        public static bool ShowSelection = true;

        public static void OpenSelection()
        {
            ShowSelection = true;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneName);
        }

        public static void Open(string id)
        {
            if (LevelProgress.IndexOf(id) < 0) return;
            SelectedId = id;
            ShowSelection = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneName);
        }
    }

    /// <summary>Три комнаты используют те же объёмные таблички, что меню обучения.</summary>
    public static class LevelSelection
    {
        public static List<MenuEntry> Entries()
        {
            var entries = new List<MenuEntry>();
            for (int i = 0; i < LevelCatalog.Ids.Count; i++)
            {
                string id = LevelCatalog.Ids[i];
                var spec = LevelCatalog.Create(id, RostokApp.Instance.Settings.Difficulty, LevelSession.Adaptation);
                entries.Add(new MenuEntry
                {
                    Label = spec.Title,
                    Note = LevelProgress.StarText(id),
                    Enabled = LevelProgress.IsUnlocked(i),
                    DisabledReason = i == 0 ? "Сначала пройди обучение" : "Сначала заверши предыдущую комнату",
                    OnConfirm = () => LevelSession.Open(id)
                });
            }
            entries.Add(new MenuEntry
            {
                Label = "В меню",
                Note = "Прогресс сохранён",
                OnConfirm = () => SceneManager.LoadScene("MainMenu")
            });
            return entries;
        }
    }
}
