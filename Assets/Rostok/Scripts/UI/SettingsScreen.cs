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
        readonly CalibrationScreen _calibration;
        readonly VisualElement _listHost;
        TagItem _calibrationItem;

        GameSettings S => RostokApp.Instance.Settings;

        public SettingsScreen(UiRoot ui, Action onClose)
        {
            _ui = ui; _onClose = onClose;
            _calibration = new CalibrationScreen(ui);
            _scrim = ui.AddScrim(false);
            _scrim.style.display = DisplayStyle.None;

            _page = new VisualElement();
            _page.AddToClassList("notebook");
            _page.style.display = DisplayStyle.None;
            var margin = new VisualElement { pickingMode = PickingMode.Ignore }; margin.AddToClassList("notebook__margin");
            _title = new Label("Настройки"); _title.AddToClassList("notebook__title");
            _lede = new Label(); _lede.AddToClassList("notebook__lede");
            _listHost = new VisualElement { style = { flexGrow = 1, flexShrink = 1, flexBasis = 0, minHeight = 0 } };
            _hint = new Label(ControlTerms.Current.MenuHint + "\n" + ControlTerms.Current.BackHint);
            _hint.AddToClassList("notebook__hint");
            _page.Add(margin); _page.Add(_title); _page.Add(_lede); _page.Add(_listHost); _page.Add(_hint);
            ui.Content.Add(_page);
        }

        public void Show() { _scrim.style.display = DisplayStyle.Flex; _page.style.display = DisplayStyle.Flex; ShowSections(); }
        public void Hide() { _scrim.style.display = DisplayStyle.None; _page.style.display = DisplayStyle.None; }

        TagList NewList(string backLabel, Action back)
        {
            _listHost.Clear();
            _list = new TagList(_ui, true);
            _listHost.Add(_list.Container);
            _list.AddBack(backLabel, back);
            _calibrationItem = null;
            RefreshTerms();
            return _list;
        }

        void ShowSections()
        {
            _title.text = "Настройки";
            _lede.text = "Выбери раздел. Изменения сохраняются сразу.";
            var l = NewList("Назад в меню", _onClose);
            l.Add("Управление", "Источник сигнала, пороги, сглаживание", () => ShowControl());
            l.Add("Тренировка", "Режим и его подбор", () => ShowTraining());
            l.Add("Звук", "Громкость музыки и звуков", () => ShowSound());
            l.Add("Удобство", "Текст, контраст, движение, графика", () => ShowComfort());
            l.SelectFirstContent();
        }

        TagList SectionList(int returnIndex) => NewList("Назад к разделам", () => { ShowSections(); _list.Select(returnIndex + 1); });

        void RefreshTerms()
        {
            _hint.text = (_list != null && _list.Editing ? ControlTerms.Current.EditHint : ControlTerms.Current.MenuHint)
                + "\n" + ControlTerms.Current.BackHint;
            if (_calibrationItem != null)
            {
                bool applies = ControlTerms.Current.CalibrationApplies;
                _calibrationItem.Note.text = ControlTerms.Current.CalibrationMenuNote;
                _list.SetEnabled(_calibrationItem, applies, ControlTerms.Pattern.CalibrationMenuNote);
            }
        }

        void ShowControl()
        {
            _title.text = "Управление";
            _lede.text = "Черта на колбе — порог: слабее него сигнал не считается. Поставь её чуть выше уровня в покое.";
            var c = S.Channels;
            var l = SectionList(0);
            l.AddValue("Источник сигнала", () => ControlTerms.Current.SourceNames[(int)S.Source],
                d => { S.Source = (SignalSourceKind)(((int)S.Source + 1) % (RostokApp.Instance.Host.Active ? 4 : 2)); Save(); RefreshTerms(); },
                "Без датчиков: клавиатура, геймпад или колбы на экране");
            l.AddValue("Порог канала 1", () => Pct(c.Threshold1), d => { c.Threshold1 += d * 0.01f; Save(); });
            l.AddValue("Порог канала 2", () => Pct(c.Threshold2), d => { c.Threshold2 += d * 0.01f; Save(); });
            l.AddValue("Мёртвая зона", () => c.DeadZone1 < 0f && c.DeadZone2 < 0f ? Pct(c.DeadZone)
                    : $"К1 {Pct(c.EffectiveDeadZone1)} / К2 {Pct(c.EffectiveDeadZone2)}",
                d => { c.DeadZone += d * 0.01f; c.DeadZone1 = c.DeadZone2 = -1f; Save(); },
                "Слабый шум покоя не считается сигналом. Ручная правка задаёт одну зону обоим каналам");
            l.AddValue("Сглаживание", () => Ms(c.SmoothingSeconds), d => { c.SmoothingSeconds += d * 0.005f; Save(); }, "При большем значении сигнал меняется плавнее и откликается позже.");
            l.AddValue("Задержка срабатывания", () => Ms(c.MinActivationSeconds), d => { c.MinActivationSeconds += d * 0.01f; Save(); }, "Сколько сигнал должен держаться, чтобы стать командой");
            l.AddValue("Удержание для выбора", () => $"{c.HoldToConfirmSeconds:0.0} с", d => { c.HoldToConfirmSeconds += d * 0.1f; Save(); });
            l.Add("Сбросить параметры каналов", null, () => { S.Channels = new ChannelSettings(); Save(); ShowControl(); _list.Select(8); });
            _calibrationItem = l.Add("Калибровка", ControlTerms.Emg.CalibrationMenuNote, OpenCalibration);
            l.AddValue(ControlTerms.Current.PatternGesturesLabel, () => ControlTerms.Current.PatternGestureChoices[S.PatternGestures == 2 ? 0 : 1],
                d => { S.PatternGestures = S.PatternGestures == 2 ? 6 : 2; Save(); RefreshTerms(); }, ControlTerms.Current.PatternGesturesNote);
            l.AddValue(ControlTerms.Emg.CoContractionLabel, () => ControlTerms.Emg.CoContractionChoices[(int)S.CoContraction],
                d => { S.CoContraction = (CoContractionMode)(((int)S.CoContraction + d + 3) % 3); Save(); RefreshTerms(); }, ControlTerms.Emg.CoContractionNote);
            l.AddValue("Чувствительность", () => $"{c.Sensitivity:0.0}", d => { c.Sensitivity += d * 0.1f; Save(); }, "Меняет скорость подъёма и спуска после срабатывания порога");
            RefreshTerms();
            l.SelectFirstContent();
        }

        void OpenCalibration()
        {
            _page.style.display = DisplayStyle.None;
            _scrim.style.display = DisplayStyle.None;
            void ReturnToControl()
            {
                _scrim.style.display = DisplayStyle.Flex;
                _page.style.display = DisplayStyle.Flex;
                ShowControl();
                _list.Select(9);
            }
            _calibration.Show(ReturnToControl, ReturnToControl, "Назад к настройкам");
        }

        void ShowTraining()
        {
            _title.text = "Тренировка";
            _lede.text = DifficultyProfile.For(S.Difficulty).Description;
            var l = SectionList(1);
            l.AddValue("Режим", () => DifficultyProfile.For(S.Difficulty).Title, d =>
            {
                S.Difficulty = (DifficultyLevel)Mathf.Clamp((int)S.Difficulty + d, 0, 2); Save();
                _lede.text = DifficultyProfile.For(S.Difficulty).Description;
            });
            l.AddValue("Подбор режима", () => S.AdaptiveDifficulty ? "Вкл" : "Выкл",
                d => { S.AdaptiveDifficulty = !S.AdaptiveDifficulty; Save(); }, "После обучения игра предложит режим по результатам");
            Toggle(l, "Повторять вводные комнат", () => S.ShowRepeatedRoomIntros, v => S.ShowRepeatedRoomIntros = v,
                "При первом входе за занятие вводная показывается всегда");
            l.SelectFirstContent();
        }

        void ShowSound()
        {
            _title.text = "Звук";
            _lede.text = "Звуки подтверждают, что команда принята.";
            var l = SectionList(2);
            l.AddValue("Музыка", () => Pct(S.Audio.Music), d => { S.Audio.Music = Mathf.Clamp01(S.Audio.Music + d * 0.1f); Save(); });
            l.AddValue("Звуки", () => Pct(S.Audio.Effects), d => { S.Audio.Effects = Mathf.Clamp01(S.Audio.Effects + d * 0.1f); Save(); RostokApp.Instance.Audio.Play("seed_chime"); });
            l.SelectFirstContent();
        }

        void ShowComfort()
        {
            _title.text = "Удобство";
            _lede.text = "Настройки текста, контраста, движения и касаний.";
            var a = S.Accessibility;
            var l = SectionList(3);

            l.AddValue("Графика", () => S.GraphicsQuality == GraphicsQualityLevel.High ? "Высокая" : "Экономная",
                d => RostokApp.Instance.Graphics.SelectManually(
                    d > 0 ? GraphicsQualityLevel.High : GraphicsQualityLevel.Economy),
                "Высокая: до 60 кадров/с. Экономная: до 30 кадров/с, нагрузка ниже.");
            l.AddValue("Здоровая рука", () => S.HealthyHand == HealthyHand.Left ? "Левая" : "Правая",
                d => { S.HealthyHand = S.HealthyHand == HealthyHand.Left ? HealthyHand.Right : HealthyHand.Left; Save(); }, "Кнопка паузы и сенсорное меню будут с этой стороны");
            Toggle(l, "Крупный текст", () => a.LargeText, v => a.LargeText = v);
            Toggle(l, "Высокая контрастность", () => a.HighContrast, v => a.HighContrast = v);
            Toggle(l, "Всегда показывать коридор", () => a.ShowCorridor, a.SetAlwaysShowCorridor,
                "Края видны на всём пути. Полоса коридора впереди видна при любом выборе");
            Toggle(l, "Меньше движения", () => a.ReduceMotion, v => a.ReduceMotion = v);
            Toggle(l, "Вибрация", () => a.Vibration, v => a.Vibration = v);
            Toggle(l, "Касания в меню", () => a.TouchMenus, v => a.TouchMenus = v, "Таблички можно нажимать пальцем. Управление сигналами тоже работает");
            l.SelectFirstContent();
        }

        void Toggle(TagList l, string label, Func<bool> get, Action<bool> set, string note = null)
        {
            var it = l.Add(label, note);
            it.GetValue = () => get() ? "Вкл" : "Выкл";
            it.Value = new Label(it.GetValue()); it.Value.AddToClassList("row__value");
            it.Root.Add(it.Value);
            it.OnConfirm = () => { set(!get()); Save(); };
        }

        void Save()
        {
            RostokApp.Instance.SaveSettings();
            _list?.RefreshValues();
        }

        static string Pct(float v) => $"{Mathf.RoundToInt(v * 100f)}%";
        static string Ms(float s) => $"{Mathf.RoundToInt(s * 1000f)} мс";

        public void Handle(NavEvent e, float progress, ControlState ch)
        {
            if (_calibration.IsOpen) _calibration.Tick();
            else { _list?.Handle(e, progress, ch); RefreshTerms(); }
        }
    }
}
