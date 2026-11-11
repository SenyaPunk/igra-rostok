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
    /// По краям — колбы каналов.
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
        RostokApp _settingsApp;
        VisualElement _masthead, _scrim, _legend;
        readonly NotebookBackInput _menuBack = new NotebookBackInput();
        Label _mastheadLine;
        SettingsScreen _settings;
        AboutScreen _about;
        MetaScreen _meta;
        public MetaScreen MetaNotebook => _meta;
        CalibrationScreen _calibration;
        bool _settingsOpen, _aboutOpen, _metaOpen;
        float _settingsY;
        CalibrationGestureDetector _bootstrapInput = new CalibrationGestureDetector();
        readonly SignalNavigator _bootstrapNavigator = new SignalNavigator(0.9f);
        bool _bootstrapGesture, _bootstrapWeak;
        Vector3 _signsHome;
        Vector2Int _layoutScreen;

        void OnEnable() => ConfigureMenuRobot();

        void ConfigureMenuRobot()
        {
            var camera = UnityEngine.Camera.main;
            if (camera && !camera.GetComponent<MainMenuPresentation>()) camera.gameObject.AddComponent<MainMenuPresentation>();
            if (!Signs) return;
            Signs.ConfigureRobotAnimation();
        }

        void Start()
        {
            _ui = GetComponent<UiRoot>();
            var app = _settingsApp = RostokApp.Instance;
            app.EndMetaSession();
            app.Signals.NavigationSuspended = false;
            app.Signals.Coach.Enabled = true;
            app.Audio.PlayMusic("music_menu_catmint");
            app.Audio.SetLoop("thruster_loop", 0.1f, 0.95f);

            _scrim = _ui.AddScrim(false);

            _masthead = new VisualElement { pickingMode = PickingMode.Ignore };
            _masthead.AddToClassList("masthead");
            var title = new Label("Росток"); title.AddToClassList("masthead__title");
            var line = _mastheadLine = new Label("Тренажёр управления протезом");
            line.AddToClassList("masthead__line");
            _masthead.Add(title); _masthead.Add(line);
            _ui.Content.Add(_masthead);
            _legend = NavigationLegend(CanLeaveMenu ? (System.Action)Quit : null);
            _ui.Content.Add(_legend);
            _ui.Root.RegisterCallback<GeometryChangedEvent>(_ => RefreshHandLayout());

            var p = app.Progress;
            var entries = new List<MenuEntry>
            {
                new MenuEntry { Label = "Обучение", OnConfirm = StartTutorial },
                new MenuEntry { Label = "Оранжерея",
                    Enabled = p.TutorialCompleted, OnConfirm = LevelSession.OpenSelection,
                    DisabledReason = "Откроется после обучения" },
                new MenuEntry { Label = "Настройки", OnConfirm = OpenSettings },
                new MenuEntry { Label = "Блокнот", OnConfirm = OpenMetaNotebook }
            };
            // На iOS приложения не закрывают себя сами (правила App Store) — пункт «Выйти» только на остальных платформах.
            if (CanLeaveMenu)
                entries.Add(new MenuEntry { Label = "Выйти", OnConfirm = Quit });
            Signs.Message += (text, co) => _ui.Toast(text, co);
            _signsHome = Signs.transform.position;
            ConfigureMenuRobot();
            Signs.Build(entries);
            RefreshHandLayout();
            Signs.Select(0);

            _settings = new SettingsScreen(_ui, CloseSettings);
            _about = new AboutScreen(_ui, CloseAbout);
            _meta = new MetaScreen(_ui, CloseMetaNotebook, OpenAbout);
            _calibration = new CalibrationScreen(_ui);
            app.SettingsChanged += RefreshTerms;
        }

        static bool CanLeaveMenu => Application.platform != RuntimePlatform.IPhonePlayer || RostokApp.Instance.Host.Active;

        void RefreshTerms()
        {
            if (_mastheadLine != null) _mastheadLine.text = "Тренажёр управления протезом";
            RefreshLegendBack(_legend);
            RefreshHandLayout();
        }

        void RefreshHandLayout()
        {
            _layoutScreen = new Vector2Int(Screen.width, Screen.height);
            if (_masthead != null && _ui != null)
            {
                float width = _ui.Root.resolvedStyle.width;
                if (width > 0f) _masthead.style.translate = new Translate(width * MainMenuPresentation.CompositionShift, 0f);
            }
            var camera = UnityEngine.Camera.main;
            if (!camera || !Signs) return;
            Signs.transform.position = _signsHome;
            if (!_ui.TouchInput || RostokApp.Instance.Settings.HealthyHand != HealthyHand.Right || camera.aspect >= 1.7f) return;
            float depth = Vector3.Dot(Signs.Top.position - camera.transform.position, camera.transform.forward);
            Vector3 delta = camera.ViewportToWorldPoint(new Vector3(.34f, .5f, depth)) - camera.ViewportToWorldPoint(new Vector3(.5f, .5f, depth));
            Signs.transform.position = _signsHome + delta;
        }

        void OnDestroy() { if (_settingsApp) _settingsApp.SettingsChanged -= RefreshTerms; }

        public static VisualElement NavigationLegend(System.Action back = null)
        {
            var row = Legend("выше", "ниже", "подержи - выбрать");
            if (back != null)
            {
                var button = new Button(back) { name = "menu-legend-back" };
                button.AddToClassList("legend__button");
                row.Add(LegendItem("", "legend__key--back", button));
                RefreshLegendBack(row);
            }
            return row;
        }

        public static VisualElement Legend(string up, string down, string hold)
        {
            var row = new VisualElement { name = "menu-legend", pickingMode = PickingMode.Ignore };
            row.AddToClassList("legend");
            row.Add(LegendItem("1", "legend__key--up", new Label(up)));
            row.Add(LegendItem("2", "legend__key--down", new Label(down)));
            row.Add(LegendItem("•", "legend__key--hold", new Label(hold)));
            return row;
        }

        static void RefreshLegendBack(VisualElement legend)
        {
            var button = legend?.Q<Button>("menu-legend-back");
            if (button == null) return;
            var settings = RostokApp.Instance.Settings;
            var key = legend.Q<Label>(className: "legend__key--back");
            key.text = settings.HasAction3 ? settings.IsPattern ? "3" : "1+2" : "‹";
            button.text = settings.HasAction3 ? "2 с - назад" : "назад";
            button.tooltip = ControlTerms.Current.BackHint;
        }

        static VisualElement LegendItem(string key, string keyClass, TextElement text)
        {
            var it = new VisualElement { pickingMode = PickingMode.Ignore }; it.AddToClassList("legend__item");
            var k = new Label(key) { pickingMode = PickingMode.Ignore };
            k.AddToClassList("legend__key"); k.AddToClassList(keyClass);
            text.AddToClassList("legend__text");
            if (text is Label) text.pickingMode = PickingMode.Ignore;
            it.Add(k); it.Add(text);
            return it;
        }

        void StartTutorial()
        {
            LevelController.ResetStationLessons();
            if (!ControlTerms.Current.CalibrationApplies || RostokApp.Instance.Progress.CalibrationOffered)
            {
                SceneManager.LoadScene(TutorialScene);
                return;
            }
            SetNotebookVisible(true);
            _calibration.Show(() => SceneManager.LoadScene(TutorialScene), () => SetNotebookVisible(false), "Назад в меню", true);
        }

        void SetNotebookVisible(bool visible)
        {
            _ui.ClearRobotChoice();
            _masthead.style.display = visible ? DisplayStyle.None : DisplayStyle.Flex;
            _legend.style.display = visible ? DisplayStyle.None : DisplayStyle.Flex;
            Signs.SetVisible(!visible);
            _menuBack.Reset();
            _settingsY = 0f;
            _bootstrapInput = new CalibrationGestureDetector();
            _bootstrapNavigator.Reset();
            _bootstrapGesture = _bootstrapWeak = false;
        }

        public void OpenMetaNotebook()
        {
            var data=RostokApp.Instance.Meta.Progress;
            PlayerPrefs.SetInt("rostok.notebook.seenAchievements",data.UnlockedAchievementIds.Count);
            PlayerPrefs.SetInt("rostok.notebook.seenMissions",data.CompletedMissionIds.Count); PlayerPrefs.Save();
            _metaOpen = true;
            SetNotebookVisible(true);
            _meta.Show();
        }

        public void ShowMetaMissions() { OpenMetaNotebook(); _meta.ShowMissions(); }
        public void ShowMetaAchievements() { OpenMetaNotebook(); _meta.ShowAchievements(); }

        void CloseMetaNotebook()
        {
            _metaOpen = false;
            _meta.Hide();
            SetNotebookVisible(false);
            Signs.Select(3);
        }

        void OpenAbout()
        {
            _metaOpen = false;
            _meta.Hide();
            _aboutOpen = true;
            SetNotebookVisible(true);
            _about.Show();
        }

        void CloseAbout()
        {
            _aboutOpen = false;
            _about.Hide();
            OpenMetaNotebook();
        }

        void OpenSettings()
        {
            _settingsOpen = true;
            SetNotebookVisible(true);
            _settings.Show();
        }

        void CloseSettings()
        {
            _settingsOpen = false;
            _settings.Hide();
            SetNotebookVisible(false);
            Signs.Select(2);
        }

        void Quit()
        {
            if (RostokApp.Instance.Host.ReturnToHost()) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void HandleMenuNavigation(SignalHub hub)
        {
            var normal = hub.Navigator;
            if (!ControlTerms.Current.CalibrationApplies || RostokApp.Instance.Progress.CalibrationOffered)
            {
                Signs.Handle(hub.NavThisFrame, normal.HoldProgress, normal.HeldChannel);
                return;
            }

            // A weak real EMG contraction must be able to reach calibration before thresholds exist.
            // Ordinary signals retain the normal navigator, including its capture/hold feedback.
            float dt = Time.unscaledDeltaTime;
            var rawState = _bootstrapInput.Step(hub.Raw, dt);
            if (!_bootstrapInput.IsReady)
            {
                Signs.Handle(hub.NavThisFrame, normal.HoldProgress, normal.HeldChannel);
                return;
            }
            if (!_bootstrapGesture && rawState != ControlState.Rest)
            {
                var channels = RostokApp.Instance.Settings.Channels;
                _bootstrapGesture = true;
                _bootstrapWeak = hub.Current.State == ControlState.Rest &&
                    ((rawState == ControlState.Up && MathUtil.Clean(hub.Raw.Channel1) < channels.Threshold1) ||
                     (rawState == ControlState.Down && MathUtil.Clean(hub.Raw.Channel2) < channels.Threshold2));
                _bootstrapNavigator.Reset();
            }
            if (_bootstrapWeak)
            {
                // Keep a gesture on one route until release; suppress delayed normal events if it grows.
                normal.WaitForRelease();
                _bootstrapNavigator.HoldSeconds = RostokApp.Instance.Settings.Channels.HoldToConfirmSeconds;
                var e = _bootstrapNavigator.Step(rawState, dt);
                Signs.Handle(e, _bootstrapNavigator.HoldProgress, _bootstrapNavigator.HeldChannel);
            }
            else Signs.Handle(hub.NavThisFrame, normal.HoldProgress, normal.HeldChannel);
            if (rawState == ControlState.Rest) _bootstrapGesture = _bootstrapWeak = false;
        }

        void Update()
        {
            if (_layoutScreen.x != Screen.width || _layoutScreen.y != Screen.height) RefreshHandLayout();
            var hub = RostokApp.Instance.Signals;
            if (hub.Connection.Paused) return;
            var app = RostokApp.Instance;
            var nav = hub.Navigator;
            if (_calibration != null && _calibration.IsOpen) { _calibration.Tick(); AnimateNotebookRobot(hub); return; }
            if (_settingsOpen || _aboutOpen || _metaOpen)
            {
                if (_aboutOpen) _about.Handle(hub.NavThisFrame, nav.HoldProgress, nav.HeldChannel);
                else if (_metaOpen) _meta.Handle(hub.NavThisFrame, nav.HoldProgress, nav.HeldChannel);
                else _settings.Handle(hub.NavThisFrame, nav.HoldProgress, nav.HeldChannel);
                AnimateNotebookRobot(hub);
            }
            else
            {
                var backSignal = app.Settings.HasAction3 ? hub.Current.State : ControlState.Rest;
                if (CanLeaveMenu && _menuBack.Step(backSignal, Time.unscaledDeltaTime, app.Host.Active && UiRoot.BackPressedThisFrame))
                {
                    Quit();
                    return;
                }
                if (!CanLeaveMenu || backSignal != ControlState.Both) HandleMenuNavigation(hub);
            }
        }

        void AnimateNotebookRobot(SignalHub hub)
        {
            var s = hub.Current;
            float v = s.State == ControlState.Up ? 1.6f * s.Intensity1 : s.State == ControlState.Down ? -1.6f * s.Intensity2 : -_settingsY * 1.2f;
            _settingsY = Mathf.Clamp(_settingsY + v * Time.unscaledDeltaTime, -0.8f, 0.8f);
            if (Signs && Signs.Robot && SettingsRobotSpot)
                Signs.Robot.Apply(SettingsRobotSpot.position + Vector3.up * _settingsY, v, s.State, s.ActiveIntensity, Time.unscaledDeltaTime);
        }
    }
}
