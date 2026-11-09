using System;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>Explain the seven-second measurement before offering actions. Raw signals drive both measurement and navigation.</summary>
    public sealed class CalibrationScreen
    {
        readonly UiRoot _ui;
        readonly VisualElement _page, _scrim, _body, _bar, _steps, _measurement;
        readonly ScrollView _scroll;
        readonly Label _step, _detail, _readings, _hint, _backHint, _purpose;
        Action _onFinished, _onBack;
        bool _wasSuspended, _coachEnabled, _released, _awaitingRelease, _allowWithoutMeasurement;
        float _restBeforeStart;
        string _backLabel;
        readonly SignalNavigator _choiceNavigator = new SignalNavigator(.9f);
        readonly NotebookBackInput _backInput = new NotebookBackInput();
        CalibrationGestureDetector _gestures;
        TagList _backList;

        public bool IsOpen { get; private set; }
        public bool IsMeasuring { get; private set; }
        public Calibration Session { get; private set; }

        public CalibrationScreen(UiRoot ui)
        {
            _ui = ui;
            _scrim = ui.AddScrim(false); _scrim.style.display = DisplayStyle.None;
            _page = new VisualElement { name = "calibration" }; _page.AddToClassList("notebook"); _page.AddToClassList("calibration");
            _page.style.display = DisplayStyle.None;
            var margin = new VisualElement { pickingMode = PickingMode.Ignore }; margin.AddToClassList("notebook__margin");
            var title = new Label("Калибровка"); title.AddToClassList("notebook__title");
            _scroll = new ScrollView(ScrollViewMode.Vertical) { name = "calibration-content" };
            _scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden; _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.style.flexGrow = 1; _scroll.style.flexShrink = 1; _scroll.style.flexBasis = 0; _scroll.style.minHeight = 0;
            _purpose = new Label(); _purpose.AddToClassList("notebook__lede");
            _steps = new VisualElement(); _steps.AddToClassList("calibration-steps");
            _measurement = new VisualElement(); _measurement.style.flexShrink = 0;
            _step = new Label(); _step.AddToClassList("calibration-countdown");
            _detail = new Label(); _detail.AddToClassList("notebook__lede");
            _readings = new Label(); _readings.AddToClassList("calibration-readings");
            var track = new VisualElement(); track.style.height = 8; track.style.marginBottom = 12; track.style.backgroundColor = new Color(.3f,.4f,.25f,.18f);
            _bar = new VisualElement(); _bar.style.height = Length.Percent(100); _bar.style.backgroundColor = new Color(.39f,.65f,.43f); track.Add(_bar);
            _measurement.Add(_step); _measurement.Add(_detail); _measurement.Add(_readings); _measurement.Add(track);
            _body = new VisualElement { name = "calibration-back" }; _body.style.flexShrink = 0;
            _hint = new Label(); _hint.AddToClassList("calibration-footer");
            _backHint = new Label(); _backHint.AddToClassList("calibration-footer");
            _scroll.Add(_purpose); _scroll.Add(_steps); _scroll.Add(_measurement); _scroll.Add(_body);
            _scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => ScrollToChoice());
            _page.Add(margin); _page.Add(title); _page.Add(_scroll); _page.Add(_hint); _page.Add(_backHint);
            ui.Content.Add(_page);
            ui.Safe.RegisterCallback<GeometryChangedEvent>(_ => ApplyLayout());
        }

        public void Show(Action onFinished, Action onBack = null, string backLabel = "Назад к настройкам", bool allowWithoutMeasurement = false)
        {
            if (IsOpen) return;
            if (!ControlTerms.Current.CalibrationApplies) { onFinished?.Invoke(); return; }
            var app = RostokApp.Instance;
            _onFinished = onFinished; _onBack = onBack ?? onFinished; _backLabel = backLabel; _allowWithoutMeasurement = allowWithoutMeasurement;
            _backInput.Reset(); _wasSuspended = app.Signals.NavigationSuspended; _coachEnabled = app.Signals.Coach.Enabled;
            app.Signals.NavigationSuspended = true; app.Signals.Coach.Enabled = false;
            app.Progress.CalibrationOffered = true; app.SaveProgress();
            _scrim.style.display = DisplayStyle.Flex; _page.style.display = DisplayStyle.Flex; _page.BringToFront(); IsOpen = true;
            ApplyLayout();
            Session = null; _gestures = new CalibrationGestureDetector();
            _purpose.text = ControlTerms.Current.CalibrationPurpose;
            _steps.Clear();
            foreach (string text in ControlTerms.Current.CalibrationSteps)
            {
                var card = new Label(text); card.AddToClassList("calibration-step"); _steps.Add(card);
            }
            var emulator = new Label("Без датчиков замер тоже работает: колбы на экране или клавиши W и S");
            emulator.AddToClassList("calibration-emulator");
            _steps.Add(emulator);
            _steps.style.display = DisplayStyle.Flex; _measurement.style.display = DisplayStyle.None;
            _hint.text = ControlTerms.Current.CalibrationNavigation; _backHint.text = ControlTerms.Current.BackHint;
            SetChoices("Начать замер, 7 секунд", Begin,
                _allowWithoutMeasurement ? "Без замера, сразу к обучению" : null, Finish);
            _scroll.scrollOffset = Vector2.zero;
        }

        void ApplyLayout()
        {
            float available = _ui.Safe.resolvedStyle.width;
            if (float.IsNaN(available) || available <= 0) return;
            bool left = RostokApp.Instance.Settings.HealthyHand == HealthyHand.Left;
            float side = _ui.TouchInput ? 300f : 40f;
            _page.style.width = Mathf.Min(1080f, available - side - 40f);
            _page.style.left = left ? side : StyleKeyword.Auto;
            _page.style.right = left ? StyleKeyword.Auto : side;
        }

        void SetChoices(string firstText, Action first, string secondText, Action second)
        {
            IsMeasuring = _awaitingRelease = false;
            _ui.Gauges.SetCalibrationCue(-1);
            _bar.style.width = Length.Percent(0); _released = false; _choiceNavigator.WaitForRelease();
            _body.Clear(); _backList = new TagList(_ui); _backList.Container.style.flexGrow = 0;
            _backList.AddBack(_backLabel, Cancel); _backList.Add(firstText, null, first);
            if (secondText != null) _backList.Add(secondText, null, second);
            _backList.SelectionChanged += _ => ScrollToChoice();
            _body.Add(_backList.Container); _backList.SelectFirstContent();
        }

        void ScrollToChoice()
        {
            if (_backList == null || _backList.Items.Count == 0 || _scroll.panel == null) return;
            _scroll.ScrollTo(_backList.Items[_backList.Index].Root);
        }

        void Begin()
        {
            Session = new Calibration(); _steps.style.display = DisplayStyle.None; _measurement.style.display = DisplayStyle.Flex;
            _body.Clear(); _backList = new TagList(_ui); _backList.Container.style.flexGrow = 0; _backList.AddBack(_backLabel, Cancel); _body.Add(_backList.Container);
            IsMeasuring = false; _awaitingRelease = true; _restBeforeStart = 0f;
            _step.text = "3 с"; _readings.text = "Отсчёт начнётся, когда колбы опустеют";
            ShowPhase(); _scroll.scrollOffset = Vector2.zero;
        }

        void ShowPhase()
        {
            int phase = Session.Phase == CalibrationPhase.Channel1 ? 1 : Session.Phase == CalibrationPhase.Channel2 ? 2 : 0;
            _detail.text = phase == 0 ? ControlTerms.Current.CalibrationRest : phase == 1 ? ControlTerms.Current.CalibrationFirst : ControlTerms.Current.CalibrationSecond;
            _ui.Gauges.SetCalibrationCue(phase);
        }

        public void Tick()
        {
            if (!IsOpen) return;
            var hub = RostokApp.Instance.Signals;
            var local = _gestures.Step(hub.Raw, Time.unscaledDeltaTime);
            bool back = _backInput.Step(local, Time.unscaledDeltaTime, UiRoot.BackPressedThisFrame);
            _backList.SetBackProgress(_backInput.Progress);
            if (back) { Cancel(); return; }
            if (_awaitingRelease)
            {
                _restBeforeStart = _gestures.IsReady && local == ControlState.Rest ? _restBeforeStart + Time.unscaledDeltaTime : 0f;
                if (_restBeforeStart >= .15f) { _awaitingRelease = false; IsMeasuring = true; }
                return;
            }
            if (IsMeasuring)
            {
                var before = Session.Phase; Session.Step(hub.Raw, Time.unscaledDeltaTime);
                if (Session.IsComplete) { ShowResult(); return; }
                if (before != Session.Phase) { ShowPhase(); RostokApp.Instance.Audio.Play("seed_chime", .45f); }
                _step.text = $"{Mathf.CeilToInt(Mathf.Max(0, Session.Duration - Session.Elapsed))} с";
                _readings.text = $"1: {Pct(hub.Raw.Channel1)}   ·   2: {Pct(hub.Raw.Channel2)}";
                _bar.style.width = Length.Percent(Session.Progress * 100); return;
            }
            if (!_released) { if (_gestures.IsReady && local == ControlState.Rest) _released = true; return; }
            _choiceNavigator.HoldSeconds = RostokApp.Instance.Settings.Channels.HoldToConfirmSeconds;
            var nav = _choiceNavigator.Step(local, Time.unscaledDeltaTime);
            _backList.Handle(nav, _choiceNavigator.HoldProgress, _choiceNavigator.HeldChannel);
        }

        void ShowResult()
        {
            IsMeasuring = false; _gestures.UseRest(Session.Rest1, Session.Rest2);
            _step.text = Session.HasUsableRange ? "Готово" : "Повтори замер";
            _readings.text = "";
            if (!Session.HasUsableRange)
            {
                _detail.text = "Не хватило разницы с покоем. Пороги остались прежними.";
                SetChoices("Измерить ещё раз", Begin, _allowWithoutMeasurement ? "Без замера, сразу к обучению" : null, Finish);
                return;
            }
            var app = RostokApp.Instance; app.Settings.Channels = Session.BuildSettings(app.Settings.Channels); app.SaveSettings();
            _detail.text = string.Format(ControlTerms.Current.CalibrationThresholds,
                Mathf.RoundToInt(app.Settings.Channels.Threshold1 * 100), Mathf.RoundToInt(app.Settings.Channels.Threshold2 * 100));
            SetChoices("Продолжить", Finish, "Измерить ещё раз", Begin);
            _scroll.scrollOffset = Vector2.zero;
        }

        void Cancel() { _onFinished = _onBack; Finish(); }
        void Finish()
        {
            if (!IsOpen) return;
            IsOpen = IsMeasuring = _awaitingRelease = false;
            _page.style.display = DisplayStyle.None; _scrim.style.display = DisplayStyle.None; _ui.Gauges.SetCalibrationCue(-1);
            var hub = RostokApp.Instance.Signals; hub.NavigationSuspended = _wasSuspended; hub.Coach.Enabled = _coachEnabled; hub.Navigator.WaitForRelease();
            var done = _onFinished; _onFinished = null; done?.Invoke();
        }
        static string Pct(float value) => $"{Mathf.RoundToInt(MathUtil.Clean(value) * 100)}%";
    }
}
