using Rostok.Core;
using UnityEngine.InputSystem;

namespace Rostok.Runtime
{
    /// <summary>
    /// Эмулятор Потока 1: два аналоговых канала.
    /// Клавиатура: W/↑ — канал 1, S/↓ — канал 2, Shift — слабое сокращение (40%).
    /// Сенсорный экран: две вертикальные площадки; чем выше точка касания на площадке, тем сильнее сигнал.
    /// Геймпад: левый и правый триггеры.
    /// </summary>
    public sealed class ChannelEmulatorSource : ISignalSource
    {
        public const float KeyStrong = 0.8f;
        public const float KeyWeak = 0.4f;

        public string DisplayName => "Эмулятор двух каналов";

        // Значения с сенсорных площадок (обновляются UI), -1 = площадка не нажата.
        float _pad1 = -1f, _pad2 = -1f;

        public void SetPad(int channel, float amplitude)
        {
            if (channel == 1) _pad1 = amplitude; else _pad2 = amplitude;
        }

        public void ReleasePad(int channel)
        {
            if (channel == 1) _pad1 = -1f; else _pad2 = -1f;
        }

        public SignalFrame Read(float deltaTime)
        {
            float a = 0f, b = 0f;
            var kb = Keyboard.current;
            if (kb != null)
            {
                bool weak = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                float k = weak ? KeyWeak : KeyStrong;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) a = k;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) b = k;
            }
            var gp = Gamepad.current;
            if (gp != null)
            {
                if (gp.leftTrigger.ReadValue() > a) a = gp.leftTrigger.ReadValue();
                if (gp.rightTrigger.ReadValue() > b) b = gp.rightTrigger.ReadValue();
            }
            if (_pad1 >= 0f && _pad1 > a) a = _pad1;
            if (_pad2 >= 0f && _pad2 > b) b = _pad2;
            return new SignalFrame(a, b);
        }

        public void ResetSignals()
        {
            _pad1 = -1f; _pad2 = -1f;
        }
    }
}
