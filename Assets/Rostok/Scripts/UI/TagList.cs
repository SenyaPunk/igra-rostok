using System;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Runtime;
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

        public TagList(UiRoot ui, bool scrollable = false)
        {
            _ui = ui;
            if (scrollable)
            {
                Scroll = new ScrollView(ScrollViewMode.Vertical);
                Scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                Scroll.AddToClassList("rows");
                Container = Scroll;
            }
            else
            {
                Container = new VisualElement();
                Container.AddToClassList("rows");
            }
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
            Highlight();
            return it;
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
            Index = (index % _items.Count + _items.Count) % _items.Count;
            Highlight();
            Scroll?.ScrollTo(_items[Index].Root);
            SelectionChanged?.Invoke(_items[Index]);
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
            if (Editing && idx == Index) { ExitEdit(); return; }
            if (Editing) ExitEdit();
            Select(idx);
            Confirm();
        }

        /// <summary>Обработать навигационное событие кадра. Возвращает true, если событие использовано.</summary>
        public bool Handle(NavEvent e, float holdProgress, ControlState heldChannel)
        {
            if (_items.Count == 0) return false;
            var cur = _items[Index];
            SetFill(cur, holdProgress, heldChannel);
            var audio = RostokApp.Instance.Audio;
            switch (e)
            {
                case NavEvent.Previous:
                    if (Editing) { cur.OnAdjust?.Invoke(+1); cur.RefreshValue(); audio.Play("ui_tick"); }
                    else { Select(Index - 1); audio.Play("ui_move"); }
                    return true;
                case NavEvent.Next:
                    if (Editing) { cur.OnAdjust?.Invoke(-1); cur.RefreshValue(); audio.Play("ui_tick"); }
                    else { Select(Index + 1); audio.Play("ui_move", 1f, 0.92f); }
                    return true;
                case NavEvent.Confirm:
                    if (Editing) ExitEdit(); else Confirm();
                    return true;
                case NavEvent.CoActivation:
                    _ui.Toast("Обе мышцы сразу не считаются. Расслабься и напряги одну.", true);
                    audio.Play("coactivation_soft", 0.7f);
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
                Editing = true;
                Highlight();
                audio.Play("ui_toggle");
                _ui.Toast("Канал 1 — больше, канал 2 — меньше. Удержи, чтобы сохранить.");
                return;
            }
            audio.Play("ui_confirm");
            cur.OnConfirm?.Invoke();
            cur.RefreshValue();
        }

        public void ExitEdit()
        {
            if (!Editing) return;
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
}
