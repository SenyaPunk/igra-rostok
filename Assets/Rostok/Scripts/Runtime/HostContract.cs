using System;
using System.Collections.Generic;
using Rostok.Core;
using UnityEngine;

namespace Rostok.Runtime
{
    [Serializable] public sealed class HostCommand
    {
        public int version;
        public string hand;
        public int[] thresholds;
        public float sensitivity = -1f;
        public string source;
        public string lesson;
        public string level;

        public static bool TryParse(string json, out HostCommand command)
        {
            command = null;
            if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{")) return false;
            try
            {
                var c = JsonUtility.FromJson<HostCommand>(json);
                if (c == null || c.version != 1 || (c.hand != "left" && c.hand != "right") ||
                    c.thresholds == null || c.thresholds.Length != 2 ||
                    c.thresholds[0] < 0 || c.thresholds[0] > 255 || c.thresholds[1] < 0 || c.thresholds[1] > 255 ||
                    (c.source != "emg" && c.source != "pattern2" && c.source != "pattern6") ||
                    float.IsNaN(c.sensitivity) || float.IsInfinity(c.sensitivity) ||
                    (c.sensitivity != -1f && (c.sensitivity < 0.1f || c.sensitivity > 3f))) return false;
                command = c; return true;
            }
            catch (ArgumentException) { return false; }
        }
        public void Apply(GameSettings settings)
        {
            settings.HealthyHand = hand == "left" ? HealthyHand.Left : HealthyHand.Right;
            settings.Source = source == "emg" ? SignalSourceKind.HostEmg : SignalSourceKind.HostPattern;
            settings.PatternGestures = source == "pattern2" ? 2 : 6;
            settings.Channels.HostThresholdRange = true;
            settings.Channels.Threshold1 = thresholds[0] / 255f;
            settings.Channels.Threshold2 = thresholds[1] / 255f;
            settings.Channels.Hysteresis = Math.Min(settings.Channels.Hysteresis, Math.Min(settings.Channels.Threshold1, settings.Channels.Threshold2));
            settings.Channels.DeadZone = 0f;
            settings.Channels.DeadZone1 = settings.Channels.DeadZone2 = -1f;
            if (sensitivity != -1f) settings.Channels.Sensitivity = sensitivity;
            settings.Sanitize();
        }
    }

    [Serializable] public sealed class HostResult
    {
        public int version = 1;
        public string hand;
        public int[] thresholds;
        public float sensitivity;
        public TrainingMetrics metrics;
        public float channel1Share, channel2Share;
        public string[] completedLessons;
        public string[] completedLevels;
        public static HostResult Build(GameSettings settings, TrainingMetrics metrics, IEnumerable<string> lessons, IEnumerable<string> levels)
            => new HostResult {
                hand = settings.HealthyHand == HealthyHand.Left ? "left" : "right",
                thresholds = new[] { Mathf.RoundToInt(settings.Channels.Threshold1 * 255f), Mathf.RoundToInt(settings.Channels.Threshold2 * 255f) },
                sensitivity = settings.Channels.Sensitivity, metrics = metrics ?? new TrainingMetrics(),
                channel1Share = metrics != null && metrics.Seconds > 0f ? metrics.Channel1Seconds / metrics.Seconds : 0f,
                channel2Share = metrics != null && metrics.Seconds > 0f ? metrics.Channel2Seconds / metrics.Seconds : 0f,
                completedLessons = new List<string>(lessons).ToArray(), completedLevels = new List<string>(levels).ToArray()
            };
        public string ToJson() => JsonUtility.ToJson(this);
    }
}
