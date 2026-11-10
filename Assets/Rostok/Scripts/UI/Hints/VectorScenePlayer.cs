using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    public sealed class VectorScenePlayer : VisualElement
    {
        sealed class Blend { public float From, To, Elapsed; }
        sealed class Pose
        {
            public VisualElement Element;
            public readonly VectorSceneData.Track[] Tracks = new VectorSceneData.Track[7];
            public readonly Blend[] Params = new Blend[7];
        }
        readonly Dictionary<string, Pose> _poses = new Dictionary<string, Pose>();
        readonly List<Pose> _poseOrder = new List<Pose>();
        int _automaticFrame = -1;
        public int AutomaticSamples { get; private set; }
        public int MissedAutomaticFrames { get; private set; }
        public double MaximumAutomaticDelta { get; private set; }
        readonly VisualElement _canvas = new VisualElement { name = "vector-canvas", pickingMode = PickingMode.Ignore };
        readonly Dictionary<string, VisualElement> _layers = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, Blend> _parameters = new Dictionary<string, Blend>();
        IVisualElementScheduledItem _ticker;
        double _lastTime;
        bool _finished, _clockPending;
        public VectorSceneData Scene { get; private set; }
        public float Elapsed { get; private set; }
        public float Progress => Scene == null ? 0 : Mathf.Clamp01(Elapsed / Scene.Duration);
        public string Caption => Scene?.CaptionAt(Elapsed) ?? "";
        public bool Playing { get; private set; }
        public bool Loop { get; set; }
        public bool AutoAdvance { get; set; } = true;
        public event Action Completed;
        public event Action<string> CaptionChanged;
        string _caption;
        bool _swapGauges;
        float _gaugeSpacing, _loopStart, _loopEnd;
        public void ConfigureGaugeSide(int channel,bool mirror=false,int illustratedChannel=1){_swapGauges=(channel!=illustratedChannel)^mirror;Render();}

        public VectorScenePlayer()
        {
            name = "vector-scene"; pickingMode = PickingMode.Ignore;
            style.flexGrow = 1; style.minHeight = 0; style.overflow = Overflow.Hidden;
            _canvas.style.position = Position.Absolute;
            _canvas.style.transformOrigin = new TransformOrigin(0, 0);
            Add(_canvas);
            RegisterCallback<GeometryChangedEvent>(_ => Fit());
            RegisterCallback<AttachToPanelEvent>(_ => { ResetClock(); _ticker?.Resume(); });
            RegisterCallback<DetachFromPanelEvent>(_ => _ticker?.Pause());
            _ticker = schedule.Execute(() =>
            {
                if (!AutoAdvance || _automaticFrame == Time.frameCount) return;
                double now = Time.unscaledTimeAsDouble;
                // Start at the first panel update: loading/tessellation before the
                // first visible frame must not skip the opening pose.
                double delta = _clockPending ? 0 : Math.Max(0, now - _lastTime);
                _clockPending = false;
                if (Playing)
                {
                    AutomaticSamples++;
                    if (_automaticFrame >= 0) MissedAutomaticFrames += Math.Max(0, Time.frameCount - _automaticFrame - 1);
                    MaximumAutomaticDelta = Math.Max(MaximumAutomaticDelta, delta);
                }
                _automaticFrame = Time.frameCount;
                Advance((float)delta); _lastTime = now;
            }).Every(1); // UI Toolkit runs due items once per rendered panel frame, including 90/120 Hz.
        }
        void ResetClock() { _lastTime = Time.unscaledTimeAsDouble; _automaticFrame = Time.frameCount - 1; _clockPending = true; }
        public bool Load(string sceneId)
        {
            var asset = Resources.Load<VectorSceneAsset>("Hints/Scenes/" + sceneId);
            if (!asset) { Stop(); return false; }
            Load(asset); return true;
        }
        public void Load(VectorSceneAsset asset)
        {
            var data = VectorSceneData.Parse(asset.json);
            Stop(); _canvas.Clear(); _layers.Clear(); _parameters.Clear(); _poses.Clear(); _poseOrder.Clear(); Scene = data;
            AutomaticSamples = MissedAutomaticFrames = 0; MaximumAutomaticDelta = 0;
            _canvas.style.width = data.Size.x; _canvas.style.height = data.Size.y;
            foreach (var layer in data.Layers)
            {
                var element = new VisualElement { name = layer.Id, pickingMode = PickingMode.Ignore };
                element.style.position = Position.Absolute;
                element.style.left = 0; element.style.top = 0;
                element.style.width = data.Size.x; element.style.height = data.Size.y;
                element.style.transformOrigin = new TransformOrigin(layer.Pivot.x, layer.Pivot.y);
                asset.Apply(element, layer.Svg); _layers.Add(layer.Id, element);
                var pose = new Pose { Element = element }; _poses.Add(layer.Id, pose); _poseOrder.Add(pose);
            }
            foreach (var layer in data.Layers)
                (string.IsNullOrEmpty(layer.Parent) ? _canvas : _layers[layer.Parent]).Add(_layers[layer.Id]);
            foreach (var track in data.Tracks) _poses[track.Layer].Tracks[PropertyIndex(track.Prop)] = track;
            // Each authored canvas has its own gauge margins. Move complete gauges,
            // including their numbers, without reflecting their drawings.
            var leftGauge = data.Layers.Find(l => l.Id == "g1_fill");
            var rightGauge = data.Layers.Find(l => l.Id == "g2_fill");
            var singleGauge = data.Layers.Find(l => l.Id == "g_fill");
            _gaugeSpacing = leftGauge != null && rightGauge != null
                ? rightGauge.Pivot.x - leftGauge.Pivot.x
                : singleGauge != null ? 2f * singleGauge.Pivot.x - data.Size.x : 0f;
            _loopStart = 0; _loopEnd = data.Duration;
            Loop = data.Loop; Elapsed = 0; _finished = false; _caption = null;
            Render(); Fit(); Play();
        }
        public VisualElement Layer(string id) => _layers.TryGetValue(id, out var element) ? element : null;
        public void Play() { if (Scene == null) return; Playing = true; ResetClock(); }
        public void SetLoopRange(float start, float end)
        {
            if (Scene == null) return;
            if (start < 0 || end > Scene.Duration || end <= start) throw new ArgumentOutOfRangeException(nameof(end));
            _loopStart = start; _loopEnd = end;
            if (Elapsed < start || Elapsed >= end) { Elapsed = start; Render(); }
        }
        public void Pause() => Playing = false;
        public void Stop() { Playing = false; Elapsed = 0; _finished = false; }
        public void Seek(float seconds)
        {
            if (Scene == null) return;
            Elapsed = Mathf.Clamp(seconds, 0, Scene.Duration); _finished = false; Render();
        }
        public void Advance(float seconds)
        {
            if (Scene == null || seconds < 0) return;
            foreach (var blend in _parameters.Values) blend.Elapsed = Mathf.Min(.4f, blend.Elapsed + seconds);
            bool ended = false;
            if (Playing)
            {
                Elapsed += seconds;
                if (Loop) Elapsed = _loopStart + Mathf.Repeat(Elapsed - _loopStart, _loopEnd - _loopStart);
                else if (Elapsed >= Scene.Duration) { Elapsed = Scene.Duration; Playing = false; ended = !_finished; _finished = true; }
            }
            Render();
            if (ended) Completed?.Invoke();
        }
        public bool SetParameter(string name, string value, bool immediate = false)
        {
            if (Scene == null || !Scene.Params.TryGetValue(name, out var parameter) || !parameter.Values.TryGetValue(value, out var values)) return false;
            for (int i = 0; i < parameter.Layers.Length; i++)
            {
                string key = parameter.Layers[i] + "/" + parameter.Prop;
                float current = ParameterValue(key, 0f);
                var blend = new Blend { From = current, To = values[i], Elapsed = immediate ? .4f : 0 };
                _parameters[key] = blend; _poses[parameter.Layers[i]].Params[PropertyIndex(parameter.Prop)] = blend;
            }
            Render(); return true;
        }
        float ParameterValue(string key, float fallback)
        {
            return _parameters.TryGetValue(key, out var blend) ? Mathf.Lerp(blend.From, blend.To, VectorSceneData.Ease(blend.Elapsed / .4f, "inOut")) : fallback;
        }
        public float Value(string layer, string prop)
        {
            return _poses.TryGetValue(layer, out var pose) ? PoseValue(pose, PropertyIndex(prop)) : VectorSceneData.Default(prop);
        }
        static int PropertyIndex(string prop)
        {
            switch (prop) { case "x": return 0; case "y": return 1; case "rot": return 2; case "s": return 3; case "sx": return 4; case "sy": return 5; case "opacity": return 6; default: throw new ArgumentException("Unknown scene property: " + prop); }
        }
        float PoseValue(Pose pose, int property)
        {
            float fallback = property >= 3 ? 1 : 0;
            var track = pose.Tracks[property]; var parameter = pose.Params[property];
            float value = track == null ? fallback : VectorSceneData.Evaluate(track.Keys, Elapsed, fallback);
            return value + (parameter == null ? 0 : Mathf.Lerp(parameter.From, parameter.To, VectorSceneData.Ease(parameter.Elapsed / .4f, "inOut")));
        }
        void Render()
        {
            if (Scene == null) return;
            foreach (var pose in _poseOrder)
            {
                var element = pose.Element;
                float shift=0f;
                if(_swapGauges){if(element.name.StartsWith("g1_"))shift=_gaugeSpacing;else if(element.name.StartsWith("g2_")||element.name.StartsWith("g_"))shift=-_gaugeSpacing;}
                element.style.translate = new Translate(PoseValue(pose, 0)+shift, PoseValue(pose, 1));
                element.style.rotate = new Rotate(Angle.Degrees(PoseValue(pose, 2)));
                float scale = PoseValue(pose, 3);
                element.style.scale = new Scale(new Vector3(scale * PoseValue(pose, 4), scale * PoseValue(pose, 5), 1));
                element.style.opacity = Mathf.Clamp01(PoseValue(pose, 6));
            }
            if (_caption != Caption) { _caption = Caption; CaptionChanged?.Invoke(_caption); }
        }
        void Fit()
        {
            if (Scene == null) return;
            float width = contentRect.width, height = contentRect.height;
            if (width <= 0 || height <= 0) return;
            float scale = Mathf.Min(width / Scene.Size.x, height / Scene.Size.y);
            _canvas.style.scale = new Scale(new Vector3(scale, scale, 1));
            _canvas.style.left = (width - Scene.Size.x * scale) * .5f;
            _canvas.style.top = (height - Scene.Size.y * scale) * .5f;
        }
    }
}
