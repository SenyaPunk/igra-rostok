using System;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>Строка на странице блокнота (настройки, пауза).</summary>
    public sealed class TagItem
    {
        public VisualElement Root;
        public Label Label, Note, Value;
        public VisualElement Mark, Fill;
        public bool Enabled = true;
        public bool IsBack;
        internal NotebookBackRing BackRing;
        public string DisabledReason;
        public Action OnConfirm;
        /// <summary>Для настраиваемых значений: шаг +1 / −1. Если задан, удержание входит в режим правки.</summary>
        public Action<int> OnAdjust;
        public Func<string> GetValue;

        public void RefreshValue() { if (Value != null && GetValue != null) Value.text = GetValue(); }
    }

    /// <summary>
    /// Список строк блокнота с управлением двумя сигналами:
    /// К1 коротко — строка выше, К2 коротко — ниже, удержание — выбрать (латунная закладка заполняется цветом канала).
    /// В режиме правки К1 — больше, К2 — меньше, удержание — сохранить. Касание тоже работает, если разрешено.
    /// </summary>
    public sealed class TagList
    {
        public VisualElement Container { get; }
        public ScrollView Scroll { get; }
        readonly List<TagItem> _items = new List<TagItem>();
        public IReadOnlyList<TagItem> Items => _items;
        public int Index { get; private set; }
        public bool Editing { get; private set; }
        public event Action<TagItem> SelectionChanged;
        readonly UiRoot _ui;
        Action _onBack;
        readonly NotebookBackInput _backInput = new NotebookBackInput();
        bool _hasInput, _confirming;
        IVisualElementScheduledItem _pendingConfirmation;

        public TagList(UiRoot ui, bool scrollable = false)
        {
            _ui = ui;
            if (scrollable)
            {
                Scroll = new ScrollView(ScrollViewMode.Vertical);
                ScrollAffordance.Attach(Scroll);
                Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                Scroll.AddToClassList("rows");
                Scroll.AddToClassList("rows--scroll");
                // Reflow (including large text) must preserve the selected row in the viewport.
                Scroll.contentContainer.style.paddingTop = 8; Scroll.contentContainer.style.paddingBottom = 36;
                Scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => ScrollToSelection());
                Scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => ScrollToSelection());
                Container = Scroll;
            }
            else
            {
                Container = new VisualElement();
                Container.AddToClassList("rows");
            }
            Container.RegisterCallback<DetachFromPanelEvent>(_ => {
                _pendingConfirmation?.Pause();
                _confirming = false;
                _ui?.ClearRobotChoice(this);
            });
        }

        public TagItem Add(string label, string note = null, Action onConfirm = null, bool compact = false)
        {
            var it = new TagItem { OnConfirm = onConfirm, Root = new VisualElement() };
            it.Root.AddToClassList("row");
            it.Mark = new VisualElement { pickingMode = PickingMode.Ignore }; it.Mark.AddToClassList("row__mark");
            it.Fill = new VisualElement { pickingMode = PickingMode.Ignore }; it.Fill.AddToClassList("row__fill");
            it.Mark.Add(it.Fill);
            var text = new VisualElement { pickingMode = PickingMode.Ignore }; text.AddToClassList("row__text");
            it.Label = new Label(label) { pickingMode = PickingMode.Ignore }; it.Label.AddToClassList("row__label");
            text.Add(it.Label);
            if (!string.IsNullOrEmpty(note))
            {
                it.Note = new Label(note) { pickingMode = PickingMode.Ignore }; it.Note.AddToClassList("row__note");
                text.Add(it.Note);
            }
            it.Root.Add(it.Mark); it.Root.Add(text);
            int idx = _items.Count;
            it.Root.RegisterCallback<ClickEvent>(_ => OnClick(idx));
            _items.Add(it);
            Container.Add(it.Root);
            foreach (var back in _items) if (back.IsBack) back.Root.BringToFront();
            if (_items.Count == 2 && _items[0].IsBack) Index = 1;
            Highlight();
            return it;
        }

        /// <summary>The first row of every notebook. The chevron and hold ring are vector UI geometry.</summary>
        public TagItem AddBack(string label, Action onBack)
        {
            _onBack = onBack;
            var it = Add(label, null, onBack);
            it.IsBack = true;
            it.Root.AddToClassList("row--back");
            var arrow = new NotebookChevron();
            arrow.AddToClassList("row__back-chevron");
            it.Root.Insert(0, arrow);
            it.BackRing = new NotebookBackRing();
            it.BackRing.AddToClassList("row__back-ring");
            it.Root.Add(it.BackRing);
            return it;
        }

        public void SetBackAction(Action onBack) => _onBack = onBack;
        public TagItem AddPlay(string label, Action action)
        {
            var item = Add(label, null, action);
            var play = new VisualElement { pickingMode = PickingMode.Ignore };
            play.style.width = 28; play.style.height = 32; play.style.marginRight = 10;
            play.generateVisualContent += context => {
                var p = context.painter2D; p.fillColor = new Color(.15f,.27f,.18f);
                p.BeginPath(); p.MoveTo(new Vector2(6,4)); p.LineTo(new Vector2(25,16)); p.LineTo(new Vector2(6,28)); p.ClosePath(); p.Fill();
            };
            item.Root.Insert(0, play); return item;
        }
        public void SelectFirstContent() => Select(_items.Count > 1 && _items[0].IsBack ? 1 : 0);

        public void SetBackProgress(float progress)
        {
            foreach (var it in _items) if (it.BackRing != null) it.BackRing.Progress = progress;
        }

        public bool HandleBack(ControlState state, float dt, bool escape = false)
        {
            if (_onBack == null) return false;
            bool triggered = _backInput.Step(state, dt, escape);
            SetBackProgress(_backInput.Progress);
            if (triggered)
            {
                if (Editing) ExitEdit();
                else { _ui?.ClearRobotChoice(this); RostokApp.Instance.Signals.Navigator.WaitForRelease(); RostokApp.Instance.Audio.Play("ui_back"); _onBack(); }
                return true;
            }
            return state == ControlState.Both;
        }

        public TagItem AddValue(string label, Func<string> getValue, Action<int> onAdjust, string note = null)
        {
            var it = Add(label, note);
            it.GetValue = getValue;
            it.OnAdjust = onAdjust;
            it.Value = new Label(getValue()) { pickingMode = PickingMode.Ignore };
            it.Value.AddToClassList("row__value");
            it.Root.Add(it.Value);
            return it;
        }

        public void SetEnabled(TagItem it, bool enabled, string reason = null)
        {
            it.Enabled = enabled;
            it.DisabledReason = reason;
            it.Root.EnableInClassList("row--disabled", !enabled);
        }

        public void Select(int index)
        {
            if (_items.Count == 0) return;
            int next = (index % _items.Count + _items.Count) % _items.Count;
            bool changed = next != Index && _hasInput;
            Index = next;
            Highlight();
            ScrollToSelection();
            Scroll?.schedule.Execute(ScrollToSelection);
            SelectionChanged?.Invoke(_items[Index]);
            if (_hasInput) PresentRobot(0f, changed);
        }

        bool PresentRobot(float hold, bool changed = false, bool confirmed = false)
            => _ui && _items.Count > 0 && _ui.PresentRobotChoice(this, _items[Index].Root, hold, changed, confirmed);

        void ScrollToSelection()
        {
            if (Scroll == null || Scroll.panel == null || _items.Count == 0) return;
            var selected = _items[Index].Root;
            Scroll.ScrollTo(selected);
            // Keep the selected row above the fade while more content follows it.
            float lowerEdge = selected.layout.yMax + 38 - Scroll.contentViewport.layout.height;
            if (lowerEdge > Scroll.scrollOffset.y)
                Scroll.scrollOffset = new Vector2(0, Mathf.Min(Scroll.verticalScroller.highValue, lowerEdge));
        }

        void Highlight()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                _items[i].Root.EnableInClassList("row--selected", i == Index);
                _items[i].Root.EnableInClassList("row--editing", i == Index && Editing);
                if (i != Index) SetFill(_items[i], 0f, ControlState.Rest);
            }
        }

        void OnClick(int idx)
        {
            if (!RostokApp.Instance.Settings.Accessibility.TouchMenus) return;
            if (_confirming) return;
            _hasInput = true;
            if (Editing && idx == Index) { ExitEdit(); return; }
            if (Editing) ExitEdit();
            Select(idx);
            Confirm();
        }

        /// <summary>Обработать навигационное событие кадра. Возвращает true, если событие использовано.</summary>
        public bool Handle(NavEvent e, float holdProgress, ControlState heldChannel)
        {
            _hasInput = true;
            if (_confirming) { PresentRobot(1f); return true; }
            var hub = RostokApp.Instance.Signals;
            PresentRobot(e == NavEvent.Confirm ? 1f : holdProgress);
            if (HandleBack(hub.Current.State, Time.unscaledDeltaTime, UiRoot.BackPressedThisFrame)) return true;
            var cue = hub.CoachThisFrame;
            if (_onBack == null && cue != CoachCue.None) { _ui.Toast(CoActivationCoach.TextFor(cue), true); RostokApp.Instance.Audio.Play("coactivation_soft", 0.7f); }
            if (_items.Count == 0) return false;
            var cur = _items[Index];
            SetFill(cur, holdProgress, heldChannel);
            var audio = RostokApp.Instance.Audio;
            switch (e)
            {
                case NavEvent.Previous:
                    if (Editing) { PresentRobot(0f, changed: true); cur.OnAdjust?.Invoke(+1); cur.RefreshValue(); audio.Play("ui_tick"); }
                    else { Select(Index - 1); audio.Play("ui_move"); }
                    return true;
                case NavEvent.Next:
                    if (Editing) { PresentRobot(0f, changed: true); cur.OnAdjust?.Invoke(-1); cur.RefreshValue(); audio.Play("ui_tick"); }
                    else { Select(Index + 1); audio.Play("ui_move", 1f, 0.92f); }
                    return true;
                case NavEvent.Confirm:
                    if (Editing) ExitEdit(); else Confirm();
                    return true;
                case NavEvent.CoActivation:
                        // Coaching is emitted only through SignalHub.CoachThisFrame.
                    return true;
            }
            return false;
        }

        void Confirm()
        {
            var cur = _items[Index];
            var audio = RostokApp.Instance.Audio;
            if (!cur.Enabled)
            {
                _ui.Toast(cur.DisabledReason ?? "Пока недоступно");
                audio.Play("ui_back", 0.7f);
                return;
            }
            if (cur.OnAdjust != null && cur.OnConfirm == null)
            {
                PresentRobot(1f, confirmed: true);
                Editing = true;
                Highlight();
                audio.Play("ui_toggle");
                _ui.Toast(ControlTerms.Current.EditHint);
                return;
            }
            audio.Play("ui_confirm");
            if (cur.OnConfirm != null && PresentRobot(1f, confirmed: true))
            {
                _confirming = true;
                _pendingConfirmation = Container.schedule.Execute(() => {
                    _confirming = false;
                    _ui.ClearRobotChoice(this);
                    if (UiRoot.IsMenuChoiceVisible(cur.Root)) { cur.OnConfirm?.Invoke(); cur.RefreshValue(); }
                }).StartingIn(350);
            }
            else
            {
                cur.OnConfirm?.Invoke();
                cur.RefreshValue();
            }
        }

        public void ExitEdit()
        {
            if (!Editing) return;
            PresentRobot(1f, confirmed: true);
            Editing = false;
            Highlight();
            RostokApp.Instance.Audio.Play("ui_confirm", 0.8f);
        }

        static readonly UnityEngine.Color Mint = new UnityEngine.Color(0.435f, 0.827f, 0.690f);
        static readonly UnityEngine.Color Amber = new UnityEngine.Color(0.914f, 0.714f, 0.361f);

        static void SetFill(TagItem it, float p, ControlState ch)
        {
            it.Fill.style.height = Length.Percent(p * 100f);
            it.Fill.style.backgroundColor = ch == ControlState.Down ? Amber : Mint;
        }

        public void RefreshValues() { foreach (var i in _items) i.RefreshValue(); }
    }

    /// <summary>One back action per gesture, with release required on entry and after returning.</summary>
    public sealed class NotebookBackInput
    {
        float _held;
        bool _ready;
        public float Progress => Mathf.Clamp01(_held / 2f);
        public void Reset() { _held = 0f; _ready = false; }
        public bool Step(ControlState state, float dt, bool escape = false)
        {
            if (escape) { Reset(); return true; }
            if (state == ControlState.Rest) { _held = 0f; _ready = true; return false; }
            if (!_ready || state != ControlState.Both) { _held = 0f; return false; }
            _held += Mathf.Max(0, dt);
            if (_held < 2f) return false;
            Reset();
            return true;
        }
    }

    sealed class NotebookChevron : VisualElement
    {
        public NotebookChevron()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += context =>
            {
                var p = context.painter2D;
                p.strokeColor = new Color(.15f, .27f, .18f);
                p.lineWidth = 3f;
                p.BeginPath();
                p.MoveTo(new Vector2(18, 5)); p.LineTo(new Vector2(7, 16)); p.LineTo(new Vector2(18, 27));
                p.Stroke();
            };
        }
    }

    sealed class NotebookBackRing : VisualElement
    {
        float _progress;
        public float Progress { get => _progress; set { _progress = Mathf.Clamp01(value); MarkDirtyRepaint(); } }
        public NotebookBackRing()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += context =>
            {
                var p = context.painter2D;
                p.lineWidth = 3f;
                const int steps = 40;
                for (int pass = 0; pass < 2; pass++)
                {
                    p.strokeColor = pass == 0 ? new Color(.2f, .3f, .17f, .2f) : new Color(.16f, .35f, .22f);
                    int n = pass == 0 ? steps : Mathf.CeilToInt(steps * _progress);
                    if (n == 0) continue;
                    p.BeginPath();
                    for (int i = 0; i <= n; i++)
                    {
                        float a = (-90 + 360f * i / steps) * Mathf.Deg2Rad;
                        var point = new Vector2(18 + Mathf.Cos(a) * 14, 18 + Mathf.Sin(a) * 14);
                        if (i == 0) p.MoveTo(point); else p.LineTo(point);
                    }
                    p.Stroke();
                }
            };
        }
    }

}
