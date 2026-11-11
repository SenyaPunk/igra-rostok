using System;
using System.Linq;
using Rostok.Core;
using Rostok.Core.Meta;
using Rostok.Core.Levels;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>Daily goals and saved awards use the same notebook navigation as settings.</summary>
    public sealed class MetaScreen
    {
        readonly UiRoot _ui;
        readonly Action _onClose, _onAbout;
        readonly VisualElement _page, _scrim, _body;
        readonly Label _title, _lede, _hint;
        public TagList List { get; private set; }
        public string Section { get; private set; }

        public MetaScreen(UiRoot ui, Action onClose, Action onAbout)
        {
            _ui = ui; _onClose = onClose; _onAbout = onAbout;
            _scrim = ui.AddScrim(false);
            _scrim.style.display = DisplayStyle.None;
            _page = new VisualElement { name = "meta-notebook" };
            _page.AddToClassList("notebook");
            _page.style.display = DisplayStyle.None;
            var margin = new VisualElement { pickingMode = PickingMode.Ignore };
            margin.AddToClassList("notebook__margin");
            _title = new Label(); _title.AddToClassList("notebook__title");
            _lede = new Label(); _lede.AddToClassList("notebook__lede");
            _body = new VisualElement { style = { flexGrow = 1, flexShrink = 1, flexBasis = 0, minHeight = 0 } };
            _hint = new Label(); _hint.AddToClassList("notebook__hint");
            _page.Add(margin); _page.Add(_title); _page.Add(_lede); _page.Add(_body); _page.Add(_hint);
            ui.Content.Add(_page);
        }

        public void Show()
        {
            _scrim.style.display = DisplayStyle.Flex;
            _page.style.display = DisplayStyle.Flex;
            ApplyHandLayout();
            ShowContents();
        }

        public void Hide() { _scrim.style.display = DisplayStyle.None; _page.style.display = DisplayStyle.None; }

        void ApplyHandLayout()
        {
            if (!_ui.TouchInput) return;
            // Keep notebook pages on the left on touch devices. The healthy-hand
            // setting mirrors the signal gauges and pause control, not the pages.
            _page.style.left = 196f;
            _page.style.right = StyleKeyword.Auto;
            _page.style.width = 760f;
        }

        void Page(string title, string lede, string backLabel, Action onBack)
        {
            ApplyHandLayout();
            _title.text = title; _lede.text = lede;
            _hint.text = ControlTerms.Current.MenuHint + "\n" + ControlTerms.Current.BackHint;
            _body.Clear();
            List = new TagList(_ui, true);
            _body.Add(List.Container);
            List.AddBack(backLabel, onBack);
        }

        public void ShowContents()
        {
            Section = "contents";
            var data = RostokApp.Instance.Meta.Progress;
            Page("Блокнот", $"Всего очков: {data.TotalScore}   ·   Ранг: {data.PlayerLevel}", "Назад в меню", _onClose);
            List.Add("Задания", null, ShowMissions);
            List.Add("Достижения", $"Открыто {data.UnlockedAchievementIds.Count} из {AchievementCatalog.All.Count}", ShowAchievements);
            List.Add("Об игре", null, _onAbout);
            List.Add("Результаты комнат", null, ShowRoomHistory);
            List.SelectFirstContent();
        }

        public void ShowMissions()
        {
            Section = "missions";
            var app = RostokApp.Instance;
            if (app.Progress.TutorialCompleted) app.EnsureMetaSession();
            Page("Задания", app.Progress.TutorialCompleted ? "Задания и их прогресс сохраняются до конца дня. Комнаты открываются по порядку."
                : "Пройди обучение, чтобы начать задания в оранжерее.", "Назад к разделам", ShowContents);
            if (app.Progress.TutorialCompleted)
                foreach (var progress in app.Meta.ActiveMissions)
                {
                    var definition = MissionCatalog.All.First(x => x.Id == progress.Mission.Id);
                    string value = progress.Completed ? "Выполнено" : $"{Mathf.Min(progress.Value, definition.Target):0.#} / {definition.Target.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"))}";
                    string place = MissionPlace(progress.Mission);
                    List.Add(definition.Text, value + "   ·   " + place);
                }
            List.SelectFirstContent();
        }

        static string MissionPlace(MissionDefinition mission)
        {
            if (!string.IsNullOrEmpty(mission.LevelId)) return LevelCatalog.Create(mission.LevelId).Title;
            switch (mission.Kind)
            {
                case MissionKind.AccurateFlowers:
                case MissionKind.CleanModeSwitches:
                case MissionKind.FastReactions:
                    return LevelCatalog.Create("greenhouse-heart").Title;
                case MissionKind.OpenGates:
                case MissionKind.AllGatesFirstAttempt:
                case MissionKind.RestBeforeGates:
                    return LevelCatalog.Create("water-channels").Title;
                default: return "Любая открытая комната";
            }
        }

        public void ShowAchievements()
        {
            Section = "achievements";
            var unlocked = RostokApp.Instance.Meta.Progress.UnlockedAchievementIds;
            Page("Достижения", $"Открыто {unlocked.Count} из {AchievementCatalog.All.Count}. Награды сохраняются на устройстве.", "Назад к разделам", ShowContents);
            foreach (var achievement in AchievementCatalog.All)
                List.Add(achievement.Title, (unlocked.Contains(achievement.Id) ? "Открыто. " : "Ещё не открыто. ") + achievement.Description);
            List.SelectFirstContent();
        }

        public void ShowRoomHistory()
        {
            Section="history";
            Page("Результаты комнат", "Семена и цветы считаются отдельно", "Назад к разделам", ShowContents);
            var records=RostokApp.Instance.Meta.Progress.Sessions;
            int shown=0;
            for(int i=records.Count-1;i>=0 && shown<12;i--) {
                var record=records[i]; if(!record.Completed || string.IsNullOrEmpty(record.LevelId)) continue;
                string room=record.LevelId=="seed-hall"?"Семенной зал":record.LevelId=="water-channels"?"Водяные каналы":record.LevelId=="greenhouse-heart"?"Сердце оранжереи":null;
                if(room==null) continue;
                List.Add(room, $"Семян собрано: {record.SeedsCollected} · Цветов полито: {record.FlowersWatered}"); shown++;
            }
            if(shown==0) List.Add("Здесь появятся результаты пройденных комнат");
            List.SelectFirstContent();
        }

        public void Handle(NavEvent e, float hold, ControlState held)
        {
            ApplyHandLayout();
            List?.Handle(e, hold, held);
        }
    }
}
