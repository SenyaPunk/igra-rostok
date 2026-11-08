using TMPro;
using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Садовая табличка 3D-меню: висит на цепочках, качается при выборе, на ней прорастает росток,
    /// пока игрок удерживает сигнал. Префаб собирает сцена; ссылки назначаются в инспекторе.
    /// </summary>
    public sealed class MenuSign : MonoBehaviour
    {
        [Tooltip("Узел, вокруг которого табличка качается (точка подвеса).")]
        public Transform SwingPivot;
        public TMP_Text Label;
        public TMP_Text Note;
        [Tooltip("Росток на табличке: масштаб 0 → 1 по прогрессу удержания.")]
        public Transform Sprout;
        [Tooltip("Латунный обод/кант, светится у выбранной таблички.")]
        public Renderer Rim;
        [Tooltip("Точка, к которой подлетает робот (слева от таблички).")]
        public Transform RobotAnchor;
        [Tooltip("Точка, которую берёт клешня.")]
        public Transform GripPoint;

        public Color RimIdle = new Color(0.72f, 0.57f, 0.35f);
        public Color RimSelected = new Color(0.44f, 0.83f, 0.69f);
        public Color RimHoldDown = new Color(0.91f, 0.71f, 0.36f);
        public Color LabelColor = new Color(0.09f, 0.22f, 0.18f);
        public Color LabelDisabled = new Color(0.09f, 0.22f, 0.18f, 0.45f);

        bool _selected, _enabled = true;
        float _swing, _swingVel, _progress, _pulse, _lockShake, _sproutShown;
        Quaternion _swing0;
        MaterialPropertyBlock _mpb;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        bool _holdDown;

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (SwingPivot == null) SwingPivot = transform;
            _swing0 = SwingPivot.localRotation;
            if (Sprout) Sprout.localScale = Vector3.zero;
        }

        public void SetText(string label, string note)
        {
            if (Label) Label.text = label;
            if (Note) { Note.text = note ?? ""; Note.gameObject.SetActive(!string.IsNullOrEmpty(note)); }
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (Label) Label.color = enabled ? LabelColor : LabelDisabled;
            if (Note) Note.color = enabled ? LabelColor * new Color(1, 1, 1, 0.75f) : LabelDisabled;
        }

        public void SetSelected(bool selected)
        {
            if (selected && !_selected) Nudge(5f);
            _selected = selected;
        }

        /// <summary>Прогресс удержания 0..1 и канал (Down — янтарный).</summary>
        public void SetProgress(float p, bool channelDown)
        {
            _progress = Mathf.Clamp01(p);
            _holdDown = channelDown;
        }

        /// <summary>Толчок: табличка качается (выбор, касание клешнёй).</summary>
        public void Nudge(float strength) => _swingVel += strength * 60f;

        public void Confirmed() { _pulse = 1f; _sproutShown = 1f; Nudge(9f); }
        public void Locked() { _lockShake = 1f; }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            // Пружинное качание на цепочках.
            _swingVel += (-_swing * 60f - _swingVel * 5.5f) * dt;
            _swing += _swingVel * dt;
            _lockShake = Mathf.MoveTowards(_lockShake, 0f, dt * 2.5f);
            float shake = _lockShake * Mathf.Sin(Time.unscaledTime * 40f) * 4f;
            SwingPivot.localRotation = _swing0 * Quaternion.Euler(0f, shake, _swing);

            // Росток растёт с удержанием, после подтверждения остаётся распустившимся.
            _sproutShown = Mathf.MoveTowards(_sproutShown, Mathf.Max(_progress, _pulse > 0 ? 1f : 0f), dt * 4f);
            if (Sprout)
            {
                float s = Mathf.SmoothStep(0f, 1f, _sproutShown);
                s *= 1f + _pulse * 0.25f * Mathf.Sin(_pulse * Mathf.PI);
                Sprout.localScale = Vector3.one * s;
            }
            _pulse = Mathf.MoveTowards(_pulse, 0f, dt * 1.5f);

            if (Rim)
            {
                Color target = !_enabled ? RimIdle * 0.2f : _progress > 0.01f ? (_holdDown ? RimHoldDown : RimSelected) : _selected ? RimSelected * 0.6f : Color.black;
                float intensity = _selected ? 1.6f + _progress * 2.5f + _pulse * 3f : 0f;
                Rim.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionId, target * intensity);
                Rim.SetPropertyBlock(_mpb);
            }
        }
    }
}
