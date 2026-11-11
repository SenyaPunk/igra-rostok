using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Садовая табличка 3D-меню на двух верёвках, подвешенная к неподвижному латунному кронштейну.
    /// Физика подвеса на двух параллельных верёвках (а не жёсткий поворот вокруг одной точки):
    /// - качание вбок — параллелограмм: верёвки поворачиваются вокруг своих крюков, табличка смещается по дуге и остаётся горизонтальной;
    /// - качание к камере — вся подвеска поворачивается вокруг линии крюков;
    /// - кручение — бифилярный подвес (верёвки слегка наклоняются);
    /// - небольшой крен (≤2.5°) — только от рывка клешнёй, быстро гасится.
    /// Верёвки перестраиваются каждый кадр между неподвижным крюком и точкой крепления на табличке, поэтому никогда не отрываются.
    /// Частоты — маятник ω = √(g/L) по реальной длине верёвок. Пока игрок удерживает сигнал, прорастает росток, кант светится цветом канала.
    /// </summary>
    public sealed class MenuSign : MonoBehaviour
    {
        [Tooltip("Узел на линии крюков (ось качания к камере). Его дочерний Board — сама табличка.")]
        public Transform SwingPivot;
        [Tooltip("Табличка целиком (кант, доска, надписи, замок, росток, точка захвата). Начало — в середине верхнего края.")]
        public Transform Board;
        [Tooltip("Неподвижные крюки на кронштейне (вне SwingPivot).")]
        public Transform HookLeft, HookRight;
        [Tooltip("Точки крепления верёвок на табличке (внутри Board).")]
        public Transform AttachLeft, AttachRight;
        [Tooltip("Верёвки: цилиндры-примитивы (высота 2 по Y), дочерние к корню таблички. Ставятся кодом каждый кадр.")]
        public Transform RopeLeft, RopeRight;
        public float RopeRadius = 0.011f;

        public TMP_Text Label;
        public TMP_Text Note;
        [Tooltip("Росток на табличке: масштаб 0 → 1 по прогрессу удержания.")]
        public Transform Sprout;
        [Tooltip("Латунный кант, светится у выбранной таблички.")]
        public Renderer Rim;
        [Tooltip("Точка, к которой подлетает робот (слева от таблички).")]
        public Transform RobotAnchor;
        [Tooltip("Точка, которую берёт клешня.")]
        public Transform GripPoint;
        [Tooltip("Латунный замок: виден у недоступного пункта.")]
        public Transform Lock;

        [Header("Подвес")]
        [Tooltip("Длина верёвок в локальных единицах префаба (физическая длина учитывает масштаб).")]
        public float ChainLength = 0.40f;
        [Tooltip("Затухание (доля критического). 0.05–0.08 — воздух.")]
        public float Damping = 0.07f;
        [Tooltip("Амплитуда «сквозняка» в покое, градусы.")]
        public float BreezeDeg = 0.4f;
        [Tooltip("Предел крена таблички от рывка, градусы.")]
        public float MaxTiltDeg = 2.5f;

        [Header("Кронштейн")]
        public Transform SupportPost;
        public Transform SupportFoot;
        public Transform SupportRing;

        public float SwingDegrees => _swing * Mathf.Rad2Deg;
        public float PitchDegrees => _pitch * Mathf.Rad2Deg;
        public float TwistDegrees => _twist * Mathf.Rad2Deg;
        public float TiltDegrees => _tilt * Mathf.Rad2Deg;
        // Both ends are measured on the actual rendered cylinder, in world metres.
        public float RopeGapL => RopeGap(RopeLeft, HookLeft, AttachLeft);
        public float RopeGapR => RopeGap(RopeRight, HookRight, AttachRight);

        public Color RimIdle = new Color(0.72f, 0.57f, 0.35f);
        public Color RimSelected = new Color(0.44f, 0.83f, 0.69f);
        public Color RimHoldDown = new Color(0.91f, 0.71f, 0.36f);
        public Color LabelColor = new Color(0.09f, 0.22f, 0.18f);
        public Color LabelDisabled = new Color(0.09f, 0.22f, 0.18f, 0.6f);

        public float NudgeScale = 1f;
        public void SetNudgeScale(float scale) => NudgeScale = Mathf.Clamp01(scale);
        public void ResetSwing()
        {
            Initialize();
            _swing = _swingV = _pitch = _pitchV = _twist = _twistV = _tilt = _tiltV = 0f;
            SwingPivot.localRotation = _pivot0;
            if (Board != SwingPivot) { Board.localPosition = _board0Pos; Board.localRotation = _board0Rot; }
            PlaceRopes();
        }

        bool _selected, _enabled = true, _holdDown, _recommended;
        // Радианы. swing — угол верёвок вбок (параллелограмм), pitch — к камере, twist — вокруг вертикали, tilt — крен доски.
        float _swing, _swingV, _pitch, _pitchV, _twist, _twistV, _tilt, _tiltV;
        const float SproutThreshold = 0.06f;
        const float SproutFadeSeconds = 0.2f;
        float _progress, _pulse, _sproutShown, _seed;
        float _sproutFadeFrom, _sproutFadeElapsed = SproutFadeSeconds;
        float _pull, _pullSide;
        Quaternion _pivot0, _board0Rot;
        Vector3 _board0Pos;
        MaterialPropertyBlock _mpb;
        bool _initialized;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake() => Initialize();

        void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            _mpb = new MaterialPropertyBlock();
            if (SwingPivot == null) SwingPivot = transform;
            if (Board == null) Board = SwingPivot;
            _pivot0 = SwingPivot.localRotation;
            _board0Pos = Board.localPosition;
            _board0Rot = Board.localRotation;
            if (Sprout) Sprout.localScale = Vector3.zero;
            DisableDecorativeShadows();
            _seed = Random.value * 100f;
            // Таблички не висят идеально неподвижно с первого кадра.
            _swingV = Random.Range(-0.02f, 0.02f);
            _pitchV = Random.Range(-0.012f, 0.012f);
            PlaceRopes();
        }

        public void SetText(string label, string note)
        {
            if (Label) Label.text = label;
            _recommended = note == "подходит";
            if (Note)
            {
                Note.text = _recommended ? "подходит" : "";
                Note.gameObject.SetActive(_recommended);
                Note.fontSize = 2.0f;
                Note.rectTransform.sizeDelta = new Vector2(2.3f, .32f);
                Note.color = new Color(.10f, .28f, .20f);
                Note.transform.localPosition = new Vector3(.025f, -.57f, -.054f);
            }
            if (Label && _recommended)
            {
                Label.transform.localPosition = new Vector3(.025f, -.23f, -.052f);
                Label.rectTransform.sizeDelta = new Vector2(2.34f, .40f);
                Label.fontSizeMax = 3.7f;
            }
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (Lock) Lock.gameObject.SetActive(!enabled);
            if (Label) Label.color = enabled ? LabelColor : LabelDisabled;
            if (Note) Note.color = _recommended ? new Color(.10f, .28f, .20f) : enabled ? LabelColor * new Color(1, 1, 1, 0.75f) : LabelDisabled;
        }

        public void SetSelected(bool selected)
        {
            // Робот подлетает слева — поток воздуха от подов отталкивает табличку вправо и чуть от камеры.
            if (selected && !_selected) { _swingV += 0.25f; _pitchV += 0.07f; _twistV += 0.04f; }   // ≈ 2.5°
            if (!selected && _selected)
            {
                // Selection changes can arrive before Handle clears the previous hold.
                // Retire the actual displayed size over a fixed 0.2 seconds.
                _sproutFadeFrom = _sproutShown;
                _sproutFadeElapsed = 0f;
                _progress = _pulse = 0f;
            }
            else if (selected) _sproutFadeElapsed = SproutFadeSeconds;
            _selected = selected;
        }

        /// <summary>Прогресс удержания 0..1 и канал (Down — янтарный).</summary>
        public void SetProgress(float p, bool channelDown) { _progress = Mathf.Clamp01(p); _holdDown = channelDown; }

        /// <summary>Импульс угловой скорости (рад/с): вбок, к камере, кручение.</summary>
        public void Push(float sideways, float pitch = 0f, float twist = 0f) { _swingV += sideways * NudgeScale; _pitchV += pitch * NudgeScale; _twistV += twist * NudgeScale; }

        /// <summary>Совместимость: толчок вбок со знаком направления.</summary>
        public void Nudge(float strength) => Push(Mathf.Sign(strength) * Mathf.Min(0.3f, Mathf.Abs(strength) * 0.04f), 0.03f);

        /// <summary>Клешня взяла табличку за край: короткая тяга к роботу и лёгкий крен, затем естественный размах.</summary>
        public void Confirmed(Vector3 robotWorldPos)
        {
            _pulse = 1f;
            var axis = SwingPivot.parent ? SwingPivot.parent.right : Vector3.right;
            _pullSide = Mathf.Sign(Vector3.Dot(robotWorldPos - transform.position, axis));
            if (_pullSide == 0f) _pullSide = -1f;
            _pull = 0.3f;
            _tiltV += -_pullSide * 0.35f;   // клешня тянет за ближний край — он чуть проседает
        }
        public void Confirmed() => Confirmed(transform.position - (SwingPivot.parent ? SwingPivot.parent.right : Vector3.right));

        /// <summary>Пункт недоступен: табличка глухо дёргается, как запертая.</summary>
        public void Locked() { _swingV += 0.28f; _tiltV += 0.25f; _lockEcho = 0.12f; }
        float _lockEcho = -1f;

        void Update() => AdvanceMotion(Time.unscaledDeltaTime, Time.unscaledTime);

        /// <summary>Shared by gameplay and the deterministic capture/geometry checks.</summary>
        public void AdvanceMotion(float deltaTime, float time)
        {
            Initialize();
            float dt = Mathf.Clamp(deltaTime, 0f, 0.05f);
            if (_lockEcho >= 0f) { _lockEcho -= dt; if (_lockEcho < 0f) { _swingV -= 0.38f; _tiltV -= 0.3f; } }

            float pullForce = 0f;
            if (_pull > 0f) { _pull -= dt; pullForce = _pullSide * 2.8f; }   // ≈ 8° размаха верёвок после захвата

            // Физическая длина верёвок с учётом масштаба префаба.
            float L = Mathf.Max(0.05f, ChainLength * Mathf.Abs(transform.lossyScale.y));
            float w2 = 9.81f / L;
            float w = Mathf.Sqrt(w2);
            float c = 2f * Damping * w;
            float t = time + _seed;
            float breeze = BreezeDeg * Mathf.Deg2Rad * w2;
            float tiltMax = MaxTiltDeg * Mathf.Deg2Rad;
            int steps = Mathf.CeilToInt(dt / (1f / 120f));
            float h = dt / Mathf.Max(1, steps);
            for (int i = 0; i < steps; i++)
            {
                float bSide = (Mathf.PerlinNoise(t * 0.35f, 0.1f) - 0.5f) * 2f * breeze;
                float bPitch = (Mathf.PerlinNoise(0.7f, t * 0.27f) - 0.5f) * 2f * breeze * 0.6f;
                _swingV += (-w2 * Mathf.Sin(_swing) - c * _swingV + bSide + pullForce) * h;
                _swing += _swingV * h;
                _pitchV += (-w2 * Mathf.Sin(_pitch) - c * _pitchV + bPitch) * h;
                _pitch += _pitchV * h;
                // Бифилярное кручение: частота близка к маятниковой, затухает быстрее.
                _twistV += (-w2 * 0.9f * _twist - c * 2f * _twistV) * h;
                _twist = Mathf.Clamp(_twist + _twistV * h, -tiltMax, tiltMax);
                // Крен доски на двух верёвках: жёсткий и быстро гаснущий.
                _tiltV += (-w2 * 6f * _tilt - 2f * 0.3f * w * 2.45f * _tiltV) * h;
                _tilt = Mathf.Clamp(_tilt + _tiltV * h, -tiltMax, tiltMax);
            }

            // К камере: вся подвеска поворачивается вокруг линии крюков.
            SwingPivot.localRotation = _pivot0 * Quaternion.Euler(_pitch * Mathf.Rad2Deg, 0f, 0f);
            // Вбок: параллелограмм — доска смещается по дуге радиуса L и остаётся горизонтальной.
            if (Board != SwingPivot)
            {
                float Ll = ChainLength;   // в локальных единицах SwingPivot
                Board.localPosition = _board0Pos + new Vector3(Ll * Mathf.Sin(_swing), Ll * (1f - Mathf.Cos(_swing)), 0f);
                Board.localRotation = _board0Rot * Quaternion.Euler(0f, _twist * Mathf.Rad2Deg, _tilt * Mathf.Rad2Deg);
            }
            else
            {
                // Старый префаб без Board: хотя бы не поворачиваем вокруг пупа — только к камере и кручение.
                SwingPivot.localRotation = _pivot0 * Quaternion.Euler(_pitch * Mathf.Rad2Deg, _twist * Mathf.Rad2Deg, 0f);
            }
            PlaceRopes();

            // Ignore the first 6% of a hold: brief navigation pulses do not sprout a neighbour.
            // Confirmation changes the target rather than snapping the model to full size.
            if (!_selected && _sproutFadeElapsed < SproutFadeSeconds)
            {
                _sproutFadeElapsed = Mathf.Min(SproutFadeSeconds, _sproutFadeElapsed + dt);
                _sproutShown = _sproutFadeFrom * (1f - Mathf.SmoothStep(0f, 1f, _sproutFadeElapsed / SproutFadeSeconds));
            }
            else
            {
                float growth = _selected && _progress > SproutThreshold
                    ? Mathf.InverseLerp(SproutThreshold, 1f, _progress) : 0f;
                float target = Mathf.Max(growth, _pulse > 0f ? 1f : 0f);
                _sproutShown = Mathf.MoveTowards(_sproutShown, target, dt / SproutFadeSeconds);
            }
            if (Sprout)
            {
                float s = Mathf.SmoothStep(0f, 1f, _sproutShown);
                s *= 1f + _pulse * 0.25f * Mathf.Sin(_pulse * Mathf.PI);
                Sprout.localScale = Vector3.one * s;
            }
            _pulse = Mathf.MoveTowards(_pulse, 0f, dt * 1.5f);

            if (Rim)
            {
                Color target = !_enabled ? RimIdle * 0.2f : _progress > 0.01f ? (_holdDown ? RimHoldDown : RimSelected) : _selected ? RimSelected * 0.6f : _recommended ? RimSelected : Color.black;
                // Keep the bloom peak non-additive so the lettering stays readable.
                float intensity = _selected ? Mathf.Lerp(0.55f, 0.85f, _progress) : _recommended ? 0.40f : 0f;
                intensity = Mathf.Lerp(intensity, 1.05f, _pulse);
                Rim.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionId, target * intensity);
                _mpb.SetColor(BaseColorId, _recommended ? RimSelected : RimIdle);
                Rim.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Reset the real animation before a reproducible capture, without changing the prefab pose.</summary>
        public void ResetMotion(bool selected = false)
        {
            Initialize();
            _swing = _swingV = _pitch = _pitchV = _twist = _twistV = _tilt = _tiltV = 0f;
            _progress = _pulse = _sproutShown = _pull = 0f;
            _sproutFadeFrom = 0f;
            _sproutFadeElapsed = SproutFadeSeconds;
            _lockEcho = -1f;
            _selected = selected;
            if (Sprout) Sprout.localScale = Vector3.zero;
            SwingPivot.localRotation = _pivot0;
            Board.localPosition = _board0Pos;
            Board.localRotation = _board0Rot;
            PlaceRopes();
        }

        /// <summary>Join adjacent menu arms; the final segment reaches the greenhouse floor.</summary>
        public void ConfigureSupport(float spacingWorld, bool isBottom, float floorY)
        {
            if (!SupportPost || !SwingPivot) return;
            float topY = SwingPivot.localPosition.y + 0.05f;
            float bottomY = isBottom
                ? transform.InverseTransformPoint(new Vector3(transform.position.x, floorY, transform.position.z)).y
                : topY - spacingWorld / Mathf.Max(0.001f, Mathf.Abs(transform.lossyScale.y));
            float length = Mathf.Max(0.01f, topY - bottomY);
            var p = SupportPost.localPosition;
            SupportPost.localPosition = new Vector3(p.x, topY - length * 0.5f, p.z);
            SupportPost.localScale = new Vector3(0.09f, length * 0.5f, 0.09f);
            if (SupportRing)
            {
                p = SupportRing.localPosition;
                SupportRing.localPosition = new Vector3(p.x, topY - 0.07f, p.z);
            }
            if (SupportFoot)
            {
                SupportFoot.gameObject.SetActive(isBottom);
                p = SupportFoot.localPosition;
                SupportFoot.localPosition = new Vector3(p.x, bottomY + 0.025f, p.z);
            }
        }

        /// <summary>Thin ornament meshes never enter the shadow map, including imported seedlings.</summary>
        public void DisableDecorativeShadows()
        {
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                string part = renderer.gameObject.name;
                // Keep shadows only for the board and its substantial fixed support.
                bool sproutPart = Sprout && (renderer.transform == Sprout || renderer.transform.IsChildOf(Sprout));
                if (!sproutPart && (part == "CreamBoard" || part == "BrassRim" || part == "BracketArm" ||
                    part == "BracketElbow" || part == "SupportPost" || part == "SupportFoot")) continue;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        static float RopeGap(Transform rope, Transform hook, Transform attach)
        {
            if (!rope || !hook || !attach) return float.PositiveInfinity;
            return Mathf.Max(Vector3.Distance(rope.TransformPoint(Vector3.down), hook.position),
                Vector3.Distance(rope.TransformPoint(Vector3.up), attach.position));
        }

        /// <summary>Верёвка — цилиндр от неподвижного крюка до точки крепления на табличке.</summary>
        internal void SetBoardScale(Vector3 scale)
        {
            if (!Board || Board == transform) return;
            Board.localScale = scale;
            PlaceRopes();
        }

        void PlaceRopes()
        {
            Stretch(RopeLeft, HookLeft, AttachLeft);
            Stretch(RopeRight, HookRight, AttachRight);
        }

        void Stretch(Transform rope, Transform from, Transform to)
        {
            if (!rope || !from || !to) return;
            Vector3 a = transform.InverseTransformPoint(from.position);
            Vector3 b = transform.InverseTransformPoint(to.position);
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            if (rope.parent != transform) rope.SetParent(transform, false);
            rope.localPosition = (a + b) * 0.5f;
            rope.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
            rope.localScale = new Vector3(RopeRadius * 2f, len * 0.5f, RopeRadius * 2f);   // примитив Cylinder: высота 2, диаметр 1
        }
    }
}
