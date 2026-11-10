using Rostok.UI.Hints;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>
    /// Подпись урока прямо на сцене: ряд семян-шагов, крупный заголовок, одна строка задачи,
    /// прогресс — растущая лиана с листком на конце, подсказка — янтарной строкой.
    /// </summary>
    public sealed class LessonCaptionView : VisualElement
    {
        readonly Label _title, _text, _hint;
        readonly VisualElement _seeds, _line, _leaf, _body, _words;
        public VectorScenePlayer Diagram { get; private set; }
        public string LessonId { get; private set; }
        string _sceneId;
        float _layoutWidth = -1, _layoutHeight = -1;
        double _animationTime;
        float _shown, _target;

        public LessonCaptionView()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("caption");
            _seeds = new VisualElement { pickingMode = PickingMode.Ignore }; _seeds.AddToClassList("seeds");
            _title = new Label { pickingMode = PickingMode.Ignore }; _title.AddToClassList("caption__title");
            _text = new Label { pickingMode = PickingMode.Ignore }; _text.AddToClassList("caption__text");
            var vine = new VisualElement { pickingMode = PickingMode.Ignore }; vine.AddToClassList("vine");
            var track = new VisualElement { pickingMode = PickingMode.Ignore }; track.AddToClassList("vine__track");
            _line = new VisualElement { pickingMode = PickingMode.Ignore }; _line.AddToClassList("vine__line");
            _leaf = new VisualElement { pickingMode = PickingMode.Ignore }; _leaf.AddToClassList("vine__leaf");
            vine.Add(track); vine.Add(_line); vine.Add(_leaf);
            _hint = new Label { pickingMode = PickingMode.Ignore }; _hint.AddToClassList("caption__hint"); _hint.style.display = DisplayStyle.None;
            _body = new VisualElement(); _body.AddToClassList("caption__body");
            _words = new VisualElement(); _words.AddToClassList("caption__words");
            _words.Add(_seeds); _words.Add(_title); _words.Add(_text); _words.Add(vine); _words.Add(_hint);
            _body.Add(_words); Add(_body);
            Diagram = new VectorScenePlayer(); Diagram.AddToClassList("caption__diagram");
            Diagram.style.display = DisplayStyle.None; _body.Add(Diagram);
            RegisterCallback<AttachToPanelEvent>(_ => { _animationTime = Time.unscaledTimeAsDouble; LayoutDiagram(true); });
            RegisterCallback<GeometryChangedEvent>(_ => LayoutDiagram());
            schedule.Execute(Animate).Every(16);
        }

        public void Show(int index, int total, string title, string text, string lessonId = null)
        {
            RemoveFromClassList("caption--done");
            ShowDiagram(lessonId);
            _title.text = title;
            _text.text = text;
            _hint.style.display = DisplayStyle.None;
            _target = 0f; _shown = 0f;
            _seeds.Clear();
            for (int i = 0; i < total; i++)
            {
                var s = new VisualElement { pickingMode = PickingMode.Ignore }; s.AddToClassList("seed");
                if (i < index) s.AddToClassList("seed--done");
                if (i == index) s.AddToClassList("seed--current");
                _seeds.Add(s);
            }
            // Одно согласованное появление: подпись мягко «всплывает» при смене урока.
            style.opacity = 0f;
            experimental.animation.Start(0f, 1f, 260, (e, v) => { e.style.opacity = v; e.style.translate = new Translate(0, (1f - v) * 14f); });
        }

        public void ShowMessage(string title, string text)
        {
            ShowDiagram(null);
            RemoveFromClassList("caption--done");
            _seeds.Clear();
            _title.text = title;
            _text.text = text;
            _hint.style.display = DisplayStyle.None;
            _target = 0f; _shown = 0f;
        }

        public void UpdateAction(string title,string text,int channel)
        {
            _title.text=title;_text.text=text;
            // The band lesson already illustrates both numbered channels.
            // Its working channel must not exchange the physical gauge layout.
            Diagram.ConfigureGaugeSide(1,Rostok.Core.ControlTerms.GaugeMirrored);
            if (_sceneId == "lesson_band")
                Diagram.SetLoopRange(channel == 1 ? 0f : 2.6f, channel == 1 ? 2.5f : 5f);
        }

        public void ShowHint(string hint)
        {
            if (string.IsNullOrEmpty(hint)) return;
            _hint.text = hint;
            _hint.style.display = DisplayStyle.Flex;
        }

        public void ShowDone(string praise)
        {
            ShowDiagram(null);
            AddToClassList("caption--done");
            _text.text = praise;
            _hint.style.display = DisplayStyle.None;
            _target = 1f;
        }

        public void ShowQuietDone()
        {
            _title.text = "✓ " + _title.text;
            _hint.style.display = DisplayStyle.None;
            _target = 1f;
        }

        public void SetProgress(float p) => _target = Mathf.Clamp01(p);

        public static string SceneForLesson(string id, bool hover = false)
        {
            switch (id)
            {
                case "explore_left": return "lesson_explore_left";
                case "explore": return "lesson_explore_right";
                case "deliver": return "lesson_corridor";
                case "water": return "intro_heart";
                case "grip": return "lesson_deliver";
                case "up": case "rest": case "down": case "band": return "lesson_" + id;
                case "both": return "lesson_both";
                case "mode": case "hook": return "lesson_deliver";
                default: return null;
            }
        }
        void ShowDiagram(string id)
        {
            LessonId = id;
            var app = RostokApp.Instance;
            string scene = SceneForLesson(id, app && app.Settings != null && app.Settings.HoverHooks);
            bool visible = scene != null;
            if (visible && scene != _sceneId) { visible = Diagram.Load(scene); _sceneId = visible ? scene : null; }
            if (visible) { Diagram.ConfigureGaugeSide(1,Rostok.Core.ControlTerms.GaugeMirrored); Diagram.Seek(0); Diagram.Loop=true; Diagram.Play(); } else { Diagram.Pause(); _sceneId = null; }
            Diagram.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            EnableInClassList("caption--schema", visible);
            if (!visible) style.width = StyleKeyword.Null;
            _layoutWidth = -1; LayoutDiagram(true);
        }
        void LayoutDiagram(bool force = false)
        {
            if (_sceneId == null || parent == null) return;
            float width = parent.contentRect.width, height = parent.contentRect.height;
            if (width <= 0 || height <= 0 || float.IsNaN(width)) return;
            if (!force && Mathf.Abs(width - _layoutWidth) < 1 && Mathf.Abs(height - _layoutHeight) < 1) return;
            _layoutWidth = width; _layoutHeight = height;
            bool stacked = width / height < 1.7f;
            float left = resolvedStyle.left;
            if (float.IsNaN(left)) left = 300;
            float available = Mathf.Max(320, width - left - 300);
            style.width = Mathf.Min(stacked ? 760 : 1060, available);
            _body.style.flexDirection = stacked ? FlexDirection.ColumnReverse : FlexDirection.Row;
            _words.style.flexGrow = 1; _words.style.flexShrink = 1; _words.style.minWidth = 0;
            Diagram.style.width = stacked ? 240 : 288; Diagram.style.height = stacked ? 150 : 180;
            Diagram.style.flexGrow = 0; Diagram.style.flexShrink = 0;
            Diagram.style.marginLeft = stacked ? 0 : 24; Diagram.style.marginBottom = stacked ? 10 : 0;
            EnableInClassList("caption--stacked", stacked);
        }
        void Animate()
        {
            double now = Time.unscaledTimeAsDouble;
            float delta = Mathf.Max(0, (float)(now - _animationTime)); _animationTime = now;
            _shown = Mathf.Lerp(_shown, _target, 1f - Mathf.Exp(-17f * delta));
            _line.style.width = Length.Percent(_shown * 100f);
            _leaf.style.left = Length.Percent(_shown * 100f);
            _leaf.style.opacity = _shown > 0.02f ? 1f : 0f;
            LayoutDiagram();
        }
    }
}
