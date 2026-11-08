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
        readonly VisualElement _seeds, _line, _leaf;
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
            Add(_seeds); Add(_title); Add(_text); Add(vine); Add(_hint);
            schedule.Execute(Animate).Every(16);
        }

        public void Show(int index, int total, string title, string text)
        {
            RemoveFromClassList("caption--done");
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
            RemoveFromClassList("caption--done");
            _seeds.Clear();
            _title.text = title;
            _text.text = text;
            _hint.style.display = DisplayStyle.None;
            _target = 0f; _shown = 0f;
        }

        public void ShowHint(string hint)
        {
            if (string.IsNullOrEmpty(hint)) return;
            _hint.text = hint;
            _hint.style.display = DisplayStyle.Flex;
        }

        public void ShowDone(string praise)
        {
            AddToClassList("caption--done");
            _text.text = praise;
            _hint.style.display = DisplayStyle.None;
            _target = 1f;
        }

        public void SetProgress(float p) => _target = Mathf.Clamp01(p);

        void Animate()
        {
            _shown = Mathf.Lerp(_shown, _target, 0.25f);
            _line.style.width = Length.Percent(_shown * 100f);
            _leaf.style.left = Length.Percent(_shown * 100f);
            _leaf.style.opacity = _shown > 0.02f ? 1f : 0f;
        }
    }
}
