using System;

namespace Rostok.Core
{
    /// <summary>
    /// Настраиваемые параметры Потока 1 (ТЗ): порог активации, время удержания,
    /// подавление ложных срабатываний, dead-zone, сглаживание.
    /// Значения по умолчанию совпадают с проверенной веб-пробой (фильтр 22 мс, гистерезис 14% / 10%).
    /// </summary>
    [Serializable]
    public class ChannelSettings
    {
        /// <summary>Порог включения канала 1 (доля 0..1).</summary>
        public float Threshold1 = 0.14f;
        /// <summary>Порог включения канала 2 (доля 0..1).</summary>
        public float Threshold2 = 0.14f;
        /// <summary>Гистерезис: канал выключается при значении ниже (порог − гистерезис).</summary>
        public float Hysteresis = 0.04f;
        /// <summary>Мёртвая зона: значения ниже считаются шумом покоя.</summary>
        public float DeadZone = 0.03f;
        /// <summary>Постоянная времени экспоненциального сглаживания, секунды.</summary>
        public float SmoothingSeconds = 0.022f;
        /// <summary>Подавление ложных срабатываний: канал должен превышать порог непрерывно столько секунд.</summary>
        public float MinActivationSeconds = 0.06f;
        /// <summary>Время удержания для выбора в меню и подтверждений, секунды.</summary>
        public float HoldToConfirmSeconds = 0.9f;

        public ChannelSettings Clone() => (ChannelSettings)MemberwiseClone();

        public void Sanitize()
        {
            Threshold1 = Clamp(Threshold1, 0.05f, 0.6f);
            Threshold2 = Clamp(Threshold2, 0.05f, 0.6f);
            Hysteresis = Clamp(Hysteresis, 0f, 0.1f);
            DeadZone = Clamp(DeadZone, 0f, 0.1f);
            SmoothingSeconds = Clamp(SmoothingSeconds, 0f, 0.2f);
            MinActivationSeconds = Clamp(MinActivationSeconds, 0f, 0.3f);
            HoldToConfirmSeconds = Clamp(HoldToConfirmSeconds, 0.4f, 2f);
        }

        static float Clamp(float v, float a, float b) => float.IsNaN(v) ? a : v < a ? a : v > b ? b : v;
    }
}
