using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>
    /// Две стеклянные колбы по краям экрана — визуализация мышечной активации (требование ТЗ):
    /// уровень сигнала, порог включения (латунная черта), целевая зона силы, лиловый при совместной активации.
    /// На сенсорных экранах колбы — площадки эмулятора: высота касания задаёт силу сигнала.
    /// </summary>
    public sealed class ChannelGaugesView : VisualElement
    {
        readonly Gauge _g1, _g2;
        float _bandMin, _bandMax;
        ControlState _bandChannel = ControlState.Rest;
        bool _touch;
        VisualElement _gesture;
        float _gestureStart;


        sealed class Gauge
        {
            public int Channel;
            public VisualElement Root, Tube, Fill, Band, Threshold;
            public Label Value, Word;
            public int Pointer = -1;
        }

        public ChannelGaugesView()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0; style.right = 0; style.top = 0; style.bottom = 0;
            _g1 = Make(1, "gauge--up", "1", "вверх");
            _g2 = Make(2, "gauge--down", "2", "вниз");
        }

        Gauge Make(int ch, string cls, string num, string word)
        {
            var g = new Gauge { Channel = ch, Root = new VisualElement { pickingMode = PickingMode.Ignore } };
            g.Root.AddToClassList("gauge"); g.Root.AddToClassList(cls);
            g.Value = new Label("0%") { pickingMode = PickingMode.Ignore }; g.Value.AddToClassList("gauge__value");
            g.Tube = new VisualElement(); g.Tube.AddToClassList("gauge__tube");
            g.Fill = new VisualElement { pickingMode = PickingMode.Ignore }; g.Fill.AddToClassList("gauge__fill");
            g.Band = new VisualElement { pickingMode = PickingMode.Ignore }; g.Band.AddToClassList("gauge__band"); g.Band.style.display = DisplayStyle.None;
            g.Threshold = new VisualElement { pickingMode = PickingMode.Ignore }; g.Threshold.AddToClassList("gauge__threshold");
            g.Tube.Add(g.Fill); g.Tube.Add(g.Band); g.Tube.Add(g.Threshold);
            var n = new Label(num) { pickingMode = PickingMode.Ignore }; n.AddToClassList("gauge__num");
            var w = g.Word = new Label(word) { pickingMode = PickingMode.Ignore }; w.AddToClassList("gauge__word");
            g.Root.Add(g.Value); g.Root.Add(g.Tube); g.Root.Add(n); g.Root.Add(w);
            g.Tube.RegisterCallback<PointerDownEvent>(e => { if (!_touch) return; g.Pointer = e.pointerId; g.Tube.CapturePointer(e.pointerId); Press(g, e.localPosition); });
            g.Tube.RegisterCallback<PointerMoveEvent>(e => { if (e.pointerId == g.Pointer) Press(g, e.localPosition); });
            g.Tube.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId == g.Pointer) Lift(g); });
            g.Tube.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == g.Pointer) Lift(g); });
            g.Tube.RegisterCallback<PointerCaptureOutEvent>(_ => Lift(g));
            Add(g.Root);
            return g;
        }

        /// <summary>Включить приём касаний (телефон/планшет).</summary>
        public void SetTouch(bool on)
        {
            _touch = on;
            _g1.Tube.pickingMode = on ? PickingMode.Position : PickingMode.Ignore;
            _g2.Tube.pickingMode = on ? PickingMode.Position : PickingMode.Ignore;
        }

        /// <summary>A visual-only touch demonstration. It never changes the signal.</summary>
        public void ShowTouchSlide(ControlState channel)
        {
            if (!_touch || RostokApp.Instance.Settings.Accessibility.ReduceMotion) return;
            _gesture?.RemoveFromHierarchy();
            _gesture = new VisualElement { name = "touch-slide-hint", pickingMode = PickingMode.Ignore };
            _gesture.style.position = Position.Absolute;
            _gesture.style.width = 30; _gesture.style.height = 30;
            _gesture.style.left = Length.Percent(35);
            _gesture.style.borderTopLeftRadius = _gesture.style.borderTopRightRadius = 15;
            _gesture.style.borderBottomLeftRadius = _gesture.style.borderBottomRightRadius = 15;
            _gesture.style.backgroundColor = new Color(1f, .96f, .8f, .64f);
            _gesture.style.borderTopWidth = _gesture.style.borderBottomWidth = 2;
            _gesture.style.borderLeftWidth = _gesture.style.borderRightWidth = 2;
            _gesture.style.borderTopColor = _gesture.style.borderBottomColor = new Color(1f, .8f, .3f, .8f);
            _gesture.style.borderLeftColor = _gesture.style.borderRightColor = new Color(1f, .8f, .3f, .8f);
            (channel == ControlState.Down ? _g2 : _g1).Tube.Add(_gesture);
            _gestureStart = Time.unscaledTime;
            _gesture.schedule.Execute(() =>
            {
                float age = Time.unscaledTime - _gestureStart;
                if (age >= 3f) { _gesture?.RemoveFromHierarchy(); return; }
                float cycle = age % 1.5f / 1.5f;
                _gesture.style.top = Length.Percent(Mathf.Lerp(8f, 62f, Mathf.SmoothStep(0f, 1f, cycle)));
                _gesture.style.opacity = Mathf.Sin(cycle * Mathf.PI) * .85f;
            }).Every(16).Until(() => Time.unscaledTime - _gestureStart >= 3.1f);
        }

        void Press(Gauge g, Vector3 local)
        {
            float h = g.Tube.resolvedStyle.height;
            if (h <= 1f) return;
            float amp = Mathf.Lerp(0.18f, 1f, Mathf.Clamp01(1f - local.y / h));
            RostokApp.Instance.Signals.Emulator.SetPad(g.Channel, amp);
        }

        void Lift(Gauge g)
        {
            if (g.Pointer >= 0 && g.Tube.HasPointerCapture(g.Pointer)) g.Tube.ReleasePointer(g.Pointer);
            g.Pointer = -1;
            RostokApp.Instance.Signals.Emulator.ReleasePad(g.Channel);
        }

        /// <summary>Показать целевую зону силы на колбе канала (Rest — скрыть).</summary>
        public void SetBand(ControlState channel, float min, float max)
        {
            _bandChannel = channel; _bandMin = min; _bandMax = max;
            ShowBand(_g1, channel == ControlState.Up);
            ShowBand(_g2, channel == ControlState.Down);
        }

        void ShowBand(Gauge g, bool on)
        {
            g.Band.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;
            g.Band.style.bottom = Length.Percent(_bandMin * 100f);
            g.Band.style.height = Length.Percent((_bandMax - _bandMin) * 100f);
        }

        public void SetCalibrationCue(int channel)
        {
            _g1.Root.EnableInClassList("gauge--calibration", channel == 1 || channel == 0);
            _g2.Root.EnableInClassList("gauge--calibration", channel == 2 || channel == 0);
        }

        public void Refresh(ProcessedSignal s, ChannelSettings st)
        {
            _g1.Word.text = ControlTerms.Current.GaugeUp;
            _g2.Word.text = ControlTerms.Current.GaugeDown;
            Set(_g1, s.Smoothed1, s.Active1, st.Threshold1, s.State == ControlState.Both);
            Set(_g2, s.Smoothed2, s.Active2, st.Threshold2, s.State == ControlState.Both);
        }

        static void Set(Gauge g, float v, bool active, float threshold, bool both)
        {
            g.Fill.style.height = Length.Percent(v * 100f);
            g.Fill.EnableInClassList("gauge__fill--idle", !active);
            g.Threshold.style.bottom = Length.Percent(threshold * 100f);
            g.Root.EnableInClassList("gauge--both", both);
            g.Value.text = $"{Mathf.RoundToInt(v * 100f)}%";
        }
    }
}
