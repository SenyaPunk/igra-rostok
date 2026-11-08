using System.Collections.Generic;
using Rostok.Core;
using Rostok.Gameplay;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>
    /// Главное меню. Пункты — 3D-таблички в оранжерее (SignMenu), Росток подлетает к выбранной.
    /// Слева — название и описание выбранного пункта прямо на сцене, по краям — колбы каналов.
    /// Настройки открываются страницей блокнота; робот при этом продолжает отзываться на сигналы.
    /// </summary>
    [RequireComponent(typeof(UiRoot))]
    public sealed class MainMenuScreen : MonoBehaviour
    {
        public const string TutorialScene = "Tutorial";

        [Tooltip("3D-меню из табличек в сцене.")]
        public SignMenu Signs;
        [Tooltip("Где парит робот, пока открыт блокнот настроек.")]
        public Transform SettingsRobotSpot;

        UiRoot _ui;
        VisualElement _masthead, _scrim, _legend;
        Label _focusTitle, _focusText;
        VisualElement _focus;
        SettingsScreen _settings;
        bool _settingsOpen;
        float _settingsY;

        void Start()
        {
            _ui = GetComponent<UiRoot>();
            var app = RostokApp.Instance;
            app.Signals.NavigationSuspended = false;
            app.Audio.PlayMusic("music_menu_catmint");
            app.Audio.SetLoop("thruster_loop", 0.1f, 0.95f);

            _scrim = _ui.Scrim(false);
            _ui.Content.Add(_scrim);

            _masthead = new VisualElement { pickingMode = PickingMode.Ignore };
            _masthead.AddToClassList("masthead");
            var title = new Label("Росток"); title.AddToClassList("masthead__title");
            var line = new Label("Тренажёр управления протезом. Первая мышца поднимает робота, вторая опускает, расслабление — зависание.");
            line.AddToClassList("masthead__line");
            _focus = new VisualElement(); _focus.AddToClassList("masthead__focus");
            _focusTitle = new Label(); _focusTitle.AddToClassList("masthead__focus-title");
            _focusText = new Label(); _focusText.AddToClassList("masthead__focus-text");
            _focus.Add(_focusTitle); _focus.Add(_focusText);
            _masthead.Add(title); _masthead.Add(line); _masthead.Add(_focus);
            _ui.Content.Add(_masthead);

            _legend = Legend("выше", "ниже", "удержи — выбрать");
            _ui.Content.Add(_legend);

            var p = app.Progress;
            var entries = new List<MenuEntry>
            {
                new MenuEntry { Label = p.TutorialCompleted ? "Обучение ещё раз" : "Обучение",
                    Note = p.TutorialCompleted ? "Семь коротких шагов: вверх, покой, вниз, сила сигнала, доставка семени. Около трёх минут."
                                               : "Начни здесь. Семь коротких шагов научат управлять Ростком двумя мышцами. Около трёх минут.",
                    OnConfirm = () => SceneManager.LoadScene(TutorialScene) },
                new MenuEntry { Label = "Оранжерея", Note = "Три комнаты тренировок: семена, водяные каналы и сердце оранжереи.",
                    Enabled = p.TutorialCompleted, OnConfirm = LevelSession.OpenSelection,
                    DisabledReason = "Сначала пройди обучение — оно откроет оранжерею" },
                new MenuEntry { Label = "Настройки", Note = "Пороги каналов, источник сигнала, сложность, звук и удобство.", OnConfirm = OpenSettings }
            };
            // На iOS приложения не закрывают себя сами (правила App Store) — пункт «Выйти» только на остальных платформах.
            if (Application.platform != RuntimePlatform.IPhonePlayer)
                entries.Add(new MenuEntry { Label = "Выйти", Note = "Прогресс сохраняется на устройстве.", OnConfirm = Quit });
            Signs.SelectionChanged += ShowFocus;
            Signs.Message += (text, co) => _ui.Toast(text, co);
            Signs.Build(entries);
            Signs.Select(0);

            _settings = new SettingsScreen(_ui, CloseSettings);
        }

        void ShowFocus(MenuEntry e)
        {
            _focusTitle.text = e.Label;
            _focusText.text = e.Enabled ? e.Note : e.DisabledReason;
            _focus.EnableInClassList("masthead__focus--locked", !e.Enabled);
        }

        public static VisualElement Legend(string up, string down, string hold)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore }; row.AddToClassList("legend");
            row.Add(LegendItem("1", "legend__key--up", up));
            row.Add(LegendItem("2", "legend__key--down", down));
            row.Add(LegendItem("•", "legend__key--hold", hold));
            return row;
        }

        static VisualElement LegendItem(string key, string cls, string text)
        {
            var it = new VisualElement { pickingMode = PickingMode.Ignore }; it.AddToClassList("legend__item");
            var k = new Label(key); k.AddToClassList("legend__key"); k.AddToClassList(cls);
            var t = new Label(text); t.AddToClassList("legend__text");
            it.Add(k); it.Add(t);
            return it;
        }

        void OpenSettings()
        {
            _settingsOpen = true;
            _masthead.style.display = DisplayStyle.None;
            Signs.SetVisible(false);
            _settingsY = 0f;
            _settings.Show();
        }

        void CloseSettings()
        {
            _settingsOpen = false;
            _settings.Hide();
            _masthead.style.display = DisplayStyle.Flex;
            Signs.SetVisible(true);
            Signs.Select(2);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Update()
        {
            var hub = RostokApp.Instance.Signals;
            var nav = hub.Navigator;
            if (_settingsOpen)
            {
                _settings.Handle(hub.NavThisFrame, nav.HoldProgress, nav.HeldChannel);
                // Пока открыт блокнот, робот рядом и показывает, как он слышит сигнал: поднимается и опускается.
                var s = hub.Current;
                float v = s.State == ControlState.Up ? 1.6f * s.Intensity1 : s.State == ControlState.Down ? -1.6f * s.Intensity2 : -_settingsY * 1.2f;
                _settingsY = Mathf.Clamp(_settingsY + v * Time.unscaledDeltaTime, -0.8f, 0.8f);
                if (Signs.Robot && SettingsRobotSpot)
                    Signs.Robot.Apply(SettingsRobotSpot.position + Vector3.up * _settingsY, v, s.State, s.ActiveIntensity, Time.unscaledDeltaTime);
            }
            else Signs.Handle(hub.NavThisFrame, nav.HoldProgress, nav.HeldChannel);
        }
    }
}
