using System;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>Offline credits notebook, fully navigable with the two signal channels.</summary>
    public sealed class AboutScreen
    {
        [Serializable] public sealed class Credit { public string title; public string text; }
        [Serializable] public sealed class Credits { public Credit[] documents; }
        readonly UiRoot _ui;
        readonly Action _onClose;
        readonly VisualElement _page, _scrim, _body;
        readonly Label _title, _lede, _hint;
        readonly Credit[] _credits;
        TagList _list;
        ScrollView _document;
        int _returnIndex;
        string Purpose => "Команда «Гойда» / «Росток»\n\n" + ControlTerms.Current.Masthead
            + "\n\nАрсений Кубинский | Данил Минниханов \nМы сделали игру для геймджема «Моторика: код движения». Без датчиков можно играть с экранными колбами по бокам или клавишами.\n\nВерсия: ";

        public AboutScreen(UiRoot ui, Action onClose)
        {
            _ui = ui; _onClose = onClose;
            _scrim = ui.AddScrim(false);
            _scrim.style.display = DisplayStyle.None;
            _page = new VisualElement { name = "about-notebook" };
            _page.AddToClassList("notebook");
            _page.style.display = DisplayStyle.None;
            var margin = new VisualElement { pickingMode = PickingMode.Ignore };
            margin.AddToClassList("notebook__margin");
            _title = new Label("Об игре"); _title.AddToClassList("notebook__title");
            _lede = new Label(); _lede.AddToClassList("notebook__lede");
            _body = new VisualElement { style = { flexGrow = 1, flexShrink = 1, flexBasis = 0, minHeight = 0 } };
            _hint = new Label(); _hint.AddToClassList("notebook__hint");
            _page.Add(margin); _page.Add(_title); _page.Add(_lede); _page.Add(_body); _page.Add(_hint);
            ui.Content.Add(_page);
            var asset = Resources.Load<TextAsset>("BuildCredits");
            _credits = asset ? JsonUtility.FromJson<Credits>(asset.text)?.documents ?? Array.Empty<Credit>() : Array.Empty<Credit>();
        }

        public void Show()
        {
            _scrim.style.display = DisplayStyle.Flex;
            _page.style.display = DisplayStyle.Flex;
            ShowContents();
        }
        public void Hide() { _scrim.style.display = DisplayStyle.None; _page.style.display = DisplayStyle.None; }

        void ShowContents()
        {
            _document = null;
            _title.text = "Об игре";
            _lede.text = "Команда, назначение и полные тексты лицензий.";
            _hint.text = ControlTerms.Current.MenuHint + "\n" + ControlTerms.Current.BackHint;
            _body.Clear();
            _list = new TagList(_ui, true);
            _body.Add(_list.Container);
            _list.AddBack("Назад в блокнот", _onClose);
            _list.Add("Команда и назначение", "Гойда | Арсений К | Данил М", () => ShowDocument("Росток", Purpose + BuildIdentity.VersionLabel, 0));
            for (int i = 0; i < _credits.Length; i++)
            {
                int index = i;
                _list.Add(_credits[i].title, null, () => ShowDocument(_credits[index].title, _credits[index].text, index + 1));
            }
            _list.Select(_returnIndex + 1);
        }

        void ShowDocument(string title, string text, int index)
        {
            _returnIndex = index;
            _title.text = "Об игре";
            _lede.text = title;
            // Документ листается теми же командами, что и любой пункт меню.
            // Оставляем одну формулировку, чтобы блокнот и главное меню не расходились.
            _hint.text = ControlTerms.Current.MenuHint + "\n" + ControlTerms.Current.BackHint;
            _body.Clear();
            _list = new TagList(_ui);
            _list.Container.style.flexGrow = 0;
            _list.AddBack("Назад к разделам", ShowContents);
            _list.Add(title, null, () => ScrollDocument(180f));
            _list.SelectFirstContent();
            _body.Add(_list.Container);
            _document = new ScrollView(ScrollViewMode.Vertical);
            ScrollAffordance.Attach(_document);
            _document.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _document.style.flexGrow = 1;
            _document.style.flexShrink = 1;
            _document.style.flexBasis = 0;
            _document.style.minHeight = 0;
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("notebook__lede");
            label.style.fontSize = 23;
            label.style.flexShrink = 0;
            _document.Add(label);
            _body.Add(_document);
        }

        void ScrollDocument(float delta)
        {
            var offset = _document.scrollOffset;
            offset.y = Mathf.Clamp(offset.y + delta, 0, Mathf.Max(0, _document.verticalScroller.highValue));
            _document.scrollOffset = offset;
            RostokApp.Instance.Audio.Play("ui_move", 0.6f);
        }

        public void Handle(NavEvent e, float hold, ControlState held)
        {
            if (_document == null) { _list.Handle(e, hold, held); return; }
            var hub = RostokApp.Instance.Signals;
            if (_list.HandleBack(hub.Current.State, Time.unscaledDeltaTime, UiRoot.BackPressedThisFrame)) return;
            if (e == NavEvent.Previous && _list.Index == 1 && _document.scrollOffset.y > 0) ScrollDocument(-180f);
            else if (e == NavEvent.Next && _list.Index == 1) ScrollDocument(180f);
            else _list.Handle(e, hold, held);
        }
    }
}
