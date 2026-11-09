namespace Rostok.Core
{
    /// <summary>
    /// Обработка двух каналов: очистка → сглаживание → dead-zone → гистерезис → подавление
    /// ложных срабатываний → дискретное состояние + нормированная сила.
    /// Чистый C#, без зависимостей от Unity: покрыт EditMode-тестами.
    /// </summary>
    public sealed class SignalProcessor
    {
        public ChannelSettings Settings { get; set; }
        /// <summary>Gesture streams have an exclusive signed axis and an explicit shared turn command.</summary>
        public bool PreserveExclusiveChannels { get; set; }
        public bool AllowAction3 { get; set; } = true;

        float _s1, _s2, _gestureAxis, _gestureTurn;
        bool _latch1, _latch2;
        float _above1, _above2;
        float _bothTime;
        ControlState _shown = ControlState.Rest;
        public ProcessedSignal Last { get; private set; }

        public SignalProcessor(ChannelSettings settings)
        {
            Settings = settings ?? new ChannelSettings();
        }

        public void Reset()
        {
            _s1 = _s2 = _gestureAxis = _gestureTurn = 0f;
            _latch1 = _latch2 = false;
            _above1 = _above2 = 0f;
            _bothTime = 0f; _shown = ControlState.Rest;
            Last = new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0);
        }

        public ProcessedSignal Step(SignalFrame raw, float dt)
        {
            if (!(dt > 0f)) return Last;
            if (dt > 0.1f) dt = 0.1f;
            var st = Settings;
            float alpha = MathUtil.ExpAlpha(dt, st.SmoothingSeconds);
            float raw1 = MathUtil.Clean(raw.Channel1), raw2 = MathUtil.Clean(raw.Channel2);
            if (!AllowAction3 && raw1 > 0f && raw2 > 0f) raw1 = raw2 = 0f;
            if (PreserveExclusiveChannels)
            {
                _gestureAxis += (raw1 - raw2 - _gestureAxis) * alpha;
                _gestureTurn += (System.Math.Min(raw1, raw2) - _gestureTurn) * alpha;
                _s1 = _gestureTurn + System.Math.Max(0f, _gestureAxis);
                _s2 = _gestureTurn + System.Math.Max(0f, -_gestureAxis);
            }
            else
            {
                _s1 += (raw1 - _s1) * alpha;
                _s2 += (raw2 - _s2) * alpha;
            }
            if (_s1 < 0.001f) _s1 = 0f;
            if (_s2 < 0.001f) _s2 = 0f;

            float v1 = _s1 < st.EffectiveDeadZone1 ? 0f : _s1;
            float v2 = _s2 < st.EffectiveDeadZone2 ? 0f : _s2;

            _latch1 = Latch(v1, st.Threshold1, st.Hysteresis, st.MinActivationSeconds, _latch1, ref _above1, dt);
            _latch2 = Latch(v2, st.Threshold2, st.Hysteresis, st.MinActivationSeconds, _latch2, ref _above2, dt);

            var state = _latch1 ? (_latch2 ? ControlState.Both : ControlState.Up) : (_latch2 ? ControlState.Down : ControlState.Rest);
            // Короткое перекрытие при переключении каналов — не совместное сокращение: держим прежнее состояние.
            if (state == ControlState.Both)
            {
                _bothTime += dt;
                if (_shown != ControlState.Both && _bothTime < st.CoActivationConfirmSeconds)
                    state = _shown == ControlState.Up || _shown == ControlState.Down ? _shown : (v1 >= v2 ? ControlState.Up : ControlState.Down);
            }
            else _bothTime = 0f;
            _shown = state;
            float off1 = st.Threshold1 - st.Hysteresis, off2 = st.Threshold2 - st.Hysteresis;
            float i1 = _latch1 ? MathUtil.Clamp01((v1 - off1) / (1f - off1)) : 0f;
            float i2 = _latch2 ? MathUtil.Clamp01((v2 - off2) / (1f - off2)) : 0f;
            Last = new ProcessedSignal(v1, v2, _latch1, _latch2, state, MathUtil.Clamp01(i1 * st.Sensitivity), MathUtil.Clamp01(i2 * st.Sensitivity));
            return Last;
        }

        static bool Latch(float v, float on, float hyst, float minActive, bool latched, ref float aboveTime, float dt)
        {
            if (latched)
            {
                if (v > on - hyst) return true;
                aboveTime = 0f;
                return false;
            }
            if (v > on)
            {
                aboveTime += dt;
                return aboveTime >= minActive;
            }
            aboveTime = 0f;
            return false;
        }
    }
}
