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
        bool _touch, _precisionMode;
        int _forceChannel;
        bool _strengthDirections;
        public void SetStrengthDirections(bool enabled)
        {
            _strengthDirections = enabled;
            _g1.Band.WideBand = _g2.Band.WideBand = enabled;
            if(enabled) { _gesture?.RemoveFromHierarchy(); _gesture=null; }
        }
        float? _debugPreviewLevel;
        VisualElement _gesture;
        float _gestureStart;


        sealed class Gauge
        {
            public int Channel;
            public VisualElement Root, Tube, Threshold;
            public CapsuleGaugeVisual Fill, Band;
            public Label Value, Word, Mode;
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
            g.Value.style.display = DisplayStyle.None;
            g.Tube = new VisualElement(); g.Tube.AddToClassList("gauge__tube");
            g.Tube.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                // A huge CSS radius is normalised per axis by UI Toolkit and becomes an ellipse.
                float radius = Mathf.Min(g.Tube.resolvedStyle.width, g.Tube.resolvedStyle.height) * .5f;
                if (!(radius > 0f)) return;
                g.Tube.style.borderTopLeftRadius = g.Tube.style.borderTopRightRadius = radius;
                g.Tube.style.borderBottomLeftRadius = g.Tube.style.borderBottomRightRadius = radius;
            });
            g.Fill = new CapsuleGaugeVisual(); g.Fill.AddToClassList("gauge__fill");
            g.Band = new CapsuleGaugeVisual(true); g.Band.AddToClassList("gauge__band"); g.Band.style.display = DisplayStyle.None;
            g.Threshold = new VisualElement { pickingMode = PickingMode.Ignore }; g.Threshold.AddToClassList("gauge__threshold");
            g.Tube.Add(g.Fill); g.Tube.Add(g.Band); g.Tube.Add(g.Threshold);
            var n = new Label(num) { pickingMode = PickingMode.Ignore }; n.AddToClassList("gauge__num");
            var w = g.Word = new Label(word) { pickingMode = PickingMode.Ignore }; w.AddToClassList("gauge__word");
            g.Mode = new Label { pickingMode = PickingMode.Ignore }; g.Mode.AddToClassList("gauge__mode"); g.Mode.style.display = DisplayStyle.None;
            g.Root.Add(g.Mode); g.Root.Add(g.Value); g.Root.Add(g.Tube); g.Root.Add(n); g.Root.Add(w);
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

        /// <summary>Rooms display the same calibrated, sensitivity-adjusted intensity used by precision mechanics.</summary>
        public void SetPrecisionMode(bool on)
        {
            _precisionMode = on;
            // Intensity already starts at the activation threshold; the raw threshold has no meaning in this space.
            _g1.Threshold.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            _g2.Threshold.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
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
            float value = CapsuleGaugeVisual.LevelAtY(g.Tube.contentRect.size, local.y);
            float amp = value;
            if (_precisionMode)
            {
                var settings = RostokApp.Instance.Settings.Channels;
                float off = (g.Channel == 1 ? settings.Threshold1 : settings.Threshold2) - settings.Hysteresis;
                amp = off + value / Mathf.Max(.01f, settings.Sensitivity) * (1f - off);
            }
            RostokApp.Instance.Signals.Emulator.SetPad(g.Channel, Mathf.Clamp01(amp));
        }

        public void DebugTouchForce(int channel,float force) {
            if(!RostokApp.Instance)return;
            Lift(channel==1?_g2:_g1);
            if(channel==0){Lift(_g2);return;}
            var g=channel==1?_g1:_g2;
            var size=g.Tube.contentRect.size;
            var bounds=CapsuleGaugeVisual.LiquidBounds(size,force);
            Press(g,new Vector3(size.x*.5f,bounds.yMin,0));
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
            g.Band.SetBand(_bandMin, _bandMax);
        }

        /// <summary>Modes turn the relevant tube into a force control; the other tube remains touchable.</summary>
        public void SetForceContext(int activeChannel, string modeLabel)
        {
            _forceChannel = activeChannel == 1 || activeChannel == 2 ? activeChannel : 0;
            SetForceContext(_g1, modeLabel); SetForceContext(_g2, modeLabel);
        }
        void SetForceContext(Gauge gauge, string label)
        {
            bool active = _forceChannel == gauge.Channel;
            gauge.Root.EnableInClassList("gauge--force-active", active);
            gauge.Root.EnableInClassList("gauge--force-muted", _forceChannel != 0 && !active);
            gauge.Mode.text = "";
            gauge.Mode.style.whiteSpace=WhiteSpace.Normal;
            gauge.Mode.style.fontSize=26;
            gauge.Mode.style.position=Position.Absolute; gauge.Mode.style.top=-86; gauge.Mode.style.height=72;
            gauge.Mode.style.color=new Color(.96f,.96f,.86f); gauge.Mode.style.backgroundColor=new Color(.035f,.095f,.075f,.92f);
            gauge.Mode.BringToFront();
            gauge.Mode.style.width=152; gauge.Mode.style.marginLeft=0;
            bool left=(gauge.Channel==1)!=ControlTerms.GaugeMirrored;
            gauge.Mode.style.left=left?new StyleLength(0f):StyleKeyword.Auto;
            gauge.Mode.style.right=left?StyleKeyword.Auto:new StyleLength(0f);
            gauge.Mode.style.display = DisplayStyle.None;
        }

        public void SetReleaseCue(int channel)
        {
            foreach(var g in new[]{_g1,_g2}) {
                bool show=channel==g.Channel;
                g.Mode.text=show?ControlTerms.ReleaseHand:"";
                g.Mode.style.display=show?DisplayStyle.Flex:DisplayStyle.None;
            }
        }

        /// <summary>Opt-in capture preview; it changes rendering only and never feeds the game signal.</summary>
        public void DebugPreviewLevel(float? level) => _debugPreviewLevel = level;

        public void SetCalibrationCue(int channel)
        {
            _g1.Value.style.display = _g2.Value.style.display = channel >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _g1.Root.EnableInClassList("gauge--calibration", channel == 1 || channel == 0);
            _g2.Root.EnableInClassList("gauge--calibration", channel == 2 || channel == 0);
        }

        public void Refresh(ProcessedSignal s, ChannelSettings st)
        {
            bool mirror=ControlTerms.GaugeMirrored;
            _g1.Root.style.left=mirror?StyleKeyword.Auto:new StyleLength(20f);_g1.Root.style.right=mirror?new StyleLength(20f):StyleKeyword.Auto;
            _g2.Root.style.left=mirror?new StyleLength(20f):StyleKeyword.Auto;_g2.Root.style.right=mirror?StyleKeyword.Auto:new StyleLength(20f);
            Pulse(_g1);Pulse(_g2);
            bool reverse = _strengthDirections && ControlTerms.StrengthRiseChannel == ControlState.Down;
            _g1.Word.text = reverse ? ControlTerms.Current.GaugeDown : ControlTerms.Current.GaugeUp;
            _g2.Word.text = reverse ? ControlTerms.Current.GaugeUp : ControlTerms.Current.GaugeDown;
            Set(_g1, _debugPreviewLevel ?? (_precisionMode ? s.Intensity1 : s.Smoothed1), _debugPreviewLevel.HasValue || s.Active1, st.Threshold1, !_debugPreviewLevel.HasValue && s.State == ControlState.Both);
            Set(_g2, _debugPreviewLevel ?? (_precisionMode ? s.Intensity2 : s.Smoothed2), _debugPreviewLevel.HasValue || s.Active2, st.Threshold2, !_debugPreviewLevel.HasValue && s.State == ControlState.Both);
        }

        void Pulse(Gauge g)
        {
            bool active=_forceChannel==g.Channel || (_forceChannel==0 && (g.Channel==1?_bandChannel==ControlState.Up:_bandChannel==ControlState.Down));
            float wave=.5f+.5f*Mathf.Sin(Time.unscaledTime*4f);
            var color=Color.Lerp(new Color(.72f,.84f,.70f),new Color(1f,.88f,.55f),wave);
            g.Tube.style.borderLeftColor=g.Tube.style.borderRightColor=g.Tube.style.borderTopColor=g.Tube.style.borderBottomColor=active?new StyleColor(color):StyleKeyword.Null;
            g.Band.SetHighlight(active?.55f+.45f*wave:0f);
        }

        static void Set(Gauge g, float v, bool active, float threshold, bool both)
        {
            var mint = new Color(.51f, .80f, .65f);
            var amber = new Color(.91f, .69f, .33f);
            var lilac = new Color(.65f, .52f, .79f);
            g.Fill.SetLevel(v, both ? lilac : g.Channel == 1 ? mint : amber);
            g.Fill.EnableInClassList("gauge__fill--idle", !active);
            float height = g.Tube.contentRect.height, width = g.Tube.contentRect.width;
            g.Threshold.style.bottom = height > 0f ? width + threshold * Mathf.Max(0f, height - width) : 0f;
            g.Root.EnableInClassList("gauge--both", both);
            g.Value.text = $"{Mathf.RoundToInt(v * 100f)}%";
        }
    }
}
