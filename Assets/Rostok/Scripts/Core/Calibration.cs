using System;

namespace Rostok.Core
{
    public enum CalibrationPhase { Rest, Channel1, Channel2, Complete }

    /// <summary>
    /// Independent raw-channel measurements: 3 s rest, 2 s maximum K1, 2 s maximum K2.
    /// Rest is the highest observed noise amplitude, not a filtered/menu activation value.
    /// </summary>
    public sealed class Calibration
    {
        public const float RestSeconds = 3f;
        public const float MaximumSeconds = 2f;
        public CalibrationPhase Phase { get; private set; }
        public float Elapsed { get; private set; }
        public float Rest1 { get; private set; }
        public float Rest2 { get; private set; }
        public float Maximum1 { get; private set; }
        public float Maximum2 { get; private set; }
        public float Duration => Phase == CalibrationPhase.Rest ? RestSeconds : MaximumSeconds;
        public float Progress => Phase == CalibrationPhase.Complete ? 1f : Elapsed / Duration;
        public bool IsComplete => Phase == CalibrationPhase.Complete;
        /// <summary>A silent or excessively noisy channel must not replace working settings.</summary>
        public bool HasUsableRange => IsComplete && Rest1 < 0.6f && Rest2 < 0.6f &&
            Maximum1 - Rest1 >= 0.05f && Maximum2 - Rest2 >= 0.05f &&
            Maximum1 > Math.Max(0.05f, Rest1 + 0.2f * (Maximum1 - Rest1)) &&
            Maximum2 > Math.Max(0.05f, Rest2 + 0.2f * (Maximum2 - Rest2));

        public void Step(SignalFrame raw, float seconds)
        {
            if (IsComplete || !(seconds > 0f) || float.IsInfinity(seconds)) return;
            float a = MathUtil.Clean(raw.Channel1), b = MathUtil.Clean(raw.Channel2);
            switch (Phase)
            {
                case CalibrationPhase.Rest:
                    Rest1 = Math.Max(Rest1, a); Rest2 = Math.Max(Rest2, b);
                    break;
                case CalibrationPhase.Channel1: Maximum1 = Math.Max(Maximum1, a); break;
                case CalibrationPhase.Channel2: Maximum2 = Math.Max(Maximum2, b); break;
            }
            Elapsed += seconds;
            if (Elapsed + 0.00001f < Duration) return;
            // Do not attribute a hitch's remaining time/sample to the next, not yet shown instruction.
            Phase = (CalibrationPhase)((int)Phase + 1);
            Elapsed = 0f;
        }

        public ChannelSettings BuildSettings(ChannelSettings previous = null)
        {
            if (!IsComplete) throw new InvalidOperationException("Complete all three measurements first.");
            var settings = previous?.Clone() ?? new ChannelSettings();
            settings.Threshold1 = Rest1 + 0.2f * Math.Max(0f, Maximum1 - Rest1);
            settings.Threshold2 = Rest2 + 0.2f * Math.Max(0f, Maximum2 - Rest2);
            settings.DeadZone1 = Rest1 * 1.5f;
            settings.DeadZone2 = Rest2 * 1.5f;
            settings.DeadZone = Math.Max(settings.DeadZone1, settings.DeadZone2);
            settings.Sanitize();
            // The release threshold must stay above measured rest even for a weak/noisy channel.
            float releaseGap = Math.Min(settings.Threshold1 - Rest1, settings.Threshold2 - Rest2);
            settings.Hysteresis = Math.Min(settings.Hysteresis, Math.Max(0f, releaseGap * 0.5f));
            return settings;
        }
    }
}
