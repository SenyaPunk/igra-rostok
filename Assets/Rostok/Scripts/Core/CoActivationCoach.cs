using System.Collections.Generic;

namespace Rostok.Core
{
    public enum CoachCue { None, Warn, Tip }

    /// <summary>
    /// Решает, когда говорить игроку о совместном сокращении мышц.
    /// - Короткие перекрытия (переключение с одной мышцы на другую) не комментируются: игрок видит только лиловые колбы.
    /// - Предупреждение — если обе мышцы напряжены дольше SustainSeconds, и не чаще раза в CooldownSeconds.
    /// - Если долгие эпизоды повторяются (RepeatCount за RepeatWindowSeconds) — один развёрнутый совет за сессию.
    /// Метрики (TrainingMetrics) считают все эпизоды независимо от того, был ли показан текст.
    /// </summary>
    public sealed class CoActivationCoach
    {
        public static string WarnText => ControlTerms.Current.CoachWarn;
        public static string TipText => ControlTerms.Current.CoachTip;

        public float SustainSeconds = 0.35f;
        public float CooldownSeconds = 8f;
        public int RepeatCount = 3;
        public float RepeatWindowSeconds = 45f;
        /// <summary>false — эпизоды не комментируются (урок про совместное сокращение, намеренное «замирание» в уровнях).</summary>
        public bool Enabled = true;
        public bool Action3Available = true;

        public int Episodes { get; private set; }

        float _both, _sinceWarn = float.MaxValue, _clock;
        bool _counted, _tipGiven;
        readonly Queue<float> _recent = new Queue<float>();

        public void Reset()
        {
            _both = 0f; _sinceWarn = float.MaxValue; _clock = 0f;
            _counted = false; _tipGiven = false; Episodes = 0; _recent.Clear();
        }

        public CoachCue Step(ControlState state, float dt)
        {
            if (!(dt > 0f)) return CoachCue.None;
            _clock += dt;
            if (_sinceWarn < float.MaxValue) _sinceWarn += dt;
            if (state != ControlState.Both) { _both = 0f; _counted = false; return CoachCue.None; }

            _both += dt;
            if (!Enabled || !Action3Available || _counted || _both < SustainSeconds) return CoachCue.None;

            _counted = true;
            Episodes++;
            _recent.Enqueue(_clock);
            while (_recent.Count > 0 && _clock - _recent.Peek() > RepeatWindowSeconds) _recent.Dequeue();

            // The one-time tip shares the same cooldown as a short warning.
            if (_sinceWarn < CooldownSeconds) return CoachCue.None;
            if (!_tipGiven && _recent.Count >= RepeatCount) { _tipGiven = true; _sinceWarn = 0f; return CoachCue.Tip; }
            _sinceWarn = 0f;
            return CoachCue.Warn;
        }

        public static string TextFor(CoachCue cue) => cue == CoachCue.Tip ? TipText : cue == CoachCue.Warn ? WarnText : null;
    }
}
