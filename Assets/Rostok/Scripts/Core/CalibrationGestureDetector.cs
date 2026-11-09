using System;

namespace Rostok.Core
{
    /// <summary>
    /// Local raw-signal gestures for calibration, independent of the thresholds being repaired.
    /// A short quiet window learns each channel's baseline/noise band. A new lower baseline
    /// restarts that window, so a held menu-confirm signal is not reused as a calibration command.
    /// </summary>
    public sealed class CalibrationGestureDetector
    {
        const float SettleSeconds = 0.3f;
        const float Margin = 0.015f;
        float _floor1, _floor2, _peak1, _peak2, _settled;
        bool _initialized;
        public bool IsReady => _initialized && _settled >= SettleSeconds;

        public void UseRest(float rest1, float rest2)
        {
            _floor1 = _peak1 = MathUtil.Clean(rest1);
            _floor2 = _peak2 = MathUtil.Clean(rest2);
            _initialized = true;
            _settled = SettleSeconds;
        }

        public ControlState Step(SignalFrame raw, float seconds)
        {
            if (!(seconds > 0f) || float.IsInfinity(seconds) ||
                float.IsNaN(raw.Channel1) || float.IsInfinity(raw.Channel1) ||
                float.IsNaN(raw.Channel2) || float.IsInfinity(raw.Channel2)) return ControlState.Rest;
            float a = MathUtil.Clean(raw.Channel1), b = MathUtil.Clean(raw.Channel2);
            if (!_initialized)
            {
                _floor1 = _peak1 = a; _floor2 = _peak2 = b;
                _initialized = true;
            }
            bool fell1 = a < _floor1 - 0.008f, fell2 = b < _floor2 - 0.008f;
            if (fell1) { _floor1 = _peak1 = a; _settled = 0f; }
            if (fell2) { _floor2 = _peak2 = b; _settled = 0f; }
            if (!IsReady)
            {
                _floor1 = Math.Min(_floor1, a); _floor2 = Math.Min(_floor2, b);
                _peak1 = Math.Max(_peak1, a); _peak2 = Math.Max(_peak2, b);
                _settled += Math.Min(seconds, 0.1f);
                return ControlState.Rest;
            }
            float threshold1 = _peak1 + Math.Max(Margin, (_peak1 - _floor1) * 1.5f);
            float threshold2 = _peak2 + Math.Max(Margin, (_peak2 - _floor2) * 1.5f);
            bool up = a > threshold1, down = b > threshold2;
            return up ? (down ? ControlState.Both : ControlState.Up) : (down ? ControlState.Down : ControlState.Rest);
        }
    }
}
