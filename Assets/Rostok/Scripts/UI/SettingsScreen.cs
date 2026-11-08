using System;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>
    /// Настройки — страница ботанического блокнота: разделы → строки параметров.
    /// Параметр меняется сигналами (удержание — правка, К1 — больше, К2 — меньше, удержание — сохранить) или касанием.
    /// Порог каналов сразу виден латунной чертой на колбах по краям экрана.
    /// </summary>
    public sealed class SettingsScreen
    {
        readonly UiRoot _ui;
        readonly Action _onClose;
        readonly VisualElement _page, _scrim;
        readonly Label _title, _lede, _hint;
        TagList _list;
        readonly VisualElement _listHost;

        GameSettings S => RostokApp.Instance.Settings;

        public SettingsScreen(UiRoot ui, Action onClose)
        {
            _ui = ui; _onClose = onClose;
            _scrim = ui.Scrim(false);
            _scrim.style.display = DisplayStyle.None;
            ui.Content.Add(_scrim);

            _page = new VisualElement();
            _page.AddToClassList("notebook");
            _page.style.display = DisplayStyle.None;
            var margin = new VisualElement { pickingMode = PickingMode.Ignore }; margin.AddToClassList("notebook__margin");
            _title = new Label("Настройки"); _title.AddToClassList("notebook__title");
            _lede = new Label(); _lede.AddToClassList("notebook__lede");
            _listHost = new VisualElement { style = { flexGrow = 1 } };
            _hint = new Label("Канал 1 коротко — строка выше, канал 2 — ниже, удержание — выбрать.");
            _hint.AddToClassList("notebook__hint");
            _page.Add(margin); _page.Add(_title); _page.Add(_lede); _page.Add(_listHost); _page.Add(_hint);
            ui.Content.Add(_page);
        }

        public void Show() { _scrim.style.display = DisplayStyle.Flex; _page.style.display = DisplayStyle.Flex; ShowSections(); }
        public void Hide() { _scrim.style.display = DisplayStyle.None; _page.style.display = DisplayStyle.None; }

        TagList NewList()
        {
            _listHost.Clear();
            _list = new TagList(_ui, true);
            _listHost.Add(_list.Container);
            return _list;
        }

        void ShowSections()
        {
            _title.text = "Настройки";
            _lede.text = "Выбери раздел. Изменения сохраняются сразу.";
            var l = NewList();
            l.Add("Управление", "Источник сигнала, пороги, мёртвая зона, сглаживание", () => ShowControl());
            l.Add("Тренировка", "Сложность и её подстройка", () => ShowTraining());
            l.Add("Звук", "Музыка и эффекты", () => ShowSound());
            l.Add("Удобство", "Крупный текст, контраст, движение", () => ShowComfort());
            l.Add("Закрыть блокнот", null, _onClose);
            l.Select(0);
        }

        void BackItem(TagList l, int returnIndex)
        {
            l.Add("К разделам", null, () => { ShowSections(); _list.Select(returnIndex); });
        }

        void ShowControl()
        {
            _title.text = "Управление";
            _lede.text = "Латунная черта на колбе — порог включения канала. Подбери его так, чтобы в покое робот не двигался.";
            var c = S.Channels;
            var l = NewList();
            l.AddValue("Источник сигнала", () => S.Source == SignalSourceKind.ChannelEmulator ? "Два канала ЭМГ" : "Поток СПППР",
                d => { S.Source = S.Source == SignalSourceKind.ChannelEmulator ? SignalSourceKind.PatternStreamEmulator : SignalSourceKind.ChannelEmulator; Save(); },
                "Эмулятор: клавиатура, геймпад или колбы на экране");
            l.AddValue("Порог канала 1", () => Pct(c.Threshold1), d => { c.Threshold1 += d * 0.01f; Save(); });
            l.AddValue("Порог канала 2", () => Pct(c.Threshold2), d => { c.Threshold2 += d * 0.01f; Save(); });
            l.AddValue("Мёртвая зона", () => Pct(c.DeadZone), d => { c.DeadZone += d * 0.01f; Save(); }, "Слабый шум покоя не считается сигналом");
            l.AddValue("Сглаживание", () => Ms(c.SmoothingSeconds), d => { c.SmoothingSeconds += d * 0.005f; Save(); }, "Больше — плавнее, но позже отклик");
            l.AddValue("Защита от случайных срабатываний", () => Ms(c.MinActivationSeconds), d => { c.MinActivationSeconds += d * 0.01f; Save(); }, "Сколько сигнал держится, прежде чем стать командой");
            l.AddValue("Удержание для выбора", () => $"{c.HoldToConfirmSeconds:0.0} с", d => { c.HoldToConfirmSeconds += d * 0.1f; Save(); });
            l.Add("Вернуть стандартные значения", null, () => { S.Channels = new ChannelSettings(); Save(); ShowControl(); _list.Select(7); });
            BackItem(l, 0);
            l.Select(0);
        }

        void ShowTraining()
        {
            _title.text = "Тренировка";
            _lede.text = DifficultyProfile.For(S.Difficulty).Description;
            var l = NewList();
            l.AddValue("Сложность", () => DifficultyProfile.For(S.Difficulty).Title, d =>
            {
                S.Difficulty = (DifficultyLevel)Mathf.Clamp((int)S.Difficulty + d, 0, 2); Save();
                _lede.text = DifficultyProfile.For(S.Difficulty).Description;
            });
            l.AddValue("Подстройка сложности", () => S.AdaptiveDifficulty ? "Вкл" : "Выкл",
                d => { S.AdaptiveDifficulty = !S.AdaptiveDifficulty; Save(); }, "После тренировки игра предложит уровень по результатам");
            BackItem(l, 1);
            l.Select(0);
        }

        void ShowSound()
        {
            _title.text = "Звук";
            _lede.text = "Музыка тихая и не мешает сосредоточиться. Эффекты подтверждают каждое действие.";
            var l = NewList();
            l.AddValue("Музыка", () => Pct(S.Audio.Music), d => { S.Audio.Music = Mathf.Clamp01(S.Audio.Music + d * 0.1f); Save(); });
            l.AddValue("Эффекты", () => Pct(S.Audio.Effects), d => { S.Audio.Effects = Mathf.Clamp01(S.Audio.Effects + d * 0.1f); Save(); RostokApp.Instance.Audio.Play("seed_chime"); });
            BackItem(l, 2);
            l.Select(0);
        }

        void ShowComfort()
        {
            _title.text = "Удобство";
            _lede.text = "Для слабого зрения, чувствительности к движению и занятий с сопровождающим.";
            var a = S.Accessibility;
            var l = NewList();
            Toggle(l, "Крупный текст", () => a.LargeText, v => a.LargeText = v);
            Toggle(l, "Высокая контрастность", () => a.HighContrast, v => a.HighContrast = v);
            Toggle(l, "Меньше движения", () => a.ReduceMotion, v => a.ReduceMotion = v);
            Toggle(l, "Вибрация", () => a.Vibration, v => a.Vibration = v);
            Toggle(l, "Касания в меню", () => a.TouchMenus, v => a.TouchMenus = v, "Для сопровождающего. Сигналы работают всегда");
            BackItem(l, 3);
            l.Select(0);
        }

        void Toggle(TagList l, string label, Func<bool> get, Action<bool> set, string note = null)
        {
            var it = l.Add(label, note);
            it.GetValue = () => get() ? "Вкл" : "Выкл";
            it.Value = new Label(it.GetValue()); it.Value.AddToClassList("row__value");
            it.Root.Add(it.Value);
            it.OnConfirm = () => { set(!get()); Save(); };
        }

        void Save() => RostokApp.Instance.SaveSettings();

        static string Pct(float v) => $"{Mathf.RoundToInt(v * 100f)}%";
        static string Ms(float s) => $"{Mathf.RoundToInt(s * 1000f)} мс";

        public void Handle(NavEvent e, float progress, ControlState ch) => _list?.Handle(e, progress, ch);
    }
}
