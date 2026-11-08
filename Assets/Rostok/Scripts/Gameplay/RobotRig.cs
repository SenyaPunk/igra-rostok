using System.Collections.Generic;
using Rostok.Core;
using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Процедурная анимация 3D-робота по шарнирам модели (скелета и клипов у модели нет, только Empty-узлы):
    /// парение и наклон, поворот двигателей-подов по тяге, моргание, качание ростка на макушке,
    /// клешня (тянется, хватает, держит семя в RST_Payload_SOCKET), радость при успехе, лиловая дрожь при совместной активации.
    /// Узлы ищутся по именам из GLB (RST_*); если узла нет, соответствующая анимация просто пропускается.
    /// </summary>
    public sealed class RobotRig : MonoBehaviour
    {
        [Header("Модель")]
        [Tooltip("Корень модели (RST_Robot_ROOT или его родитель). Наклоняется и покачивается.")]
        public Transform Body;
        [Tooltip("Направление «вперёд» робота в пространстве мира (куда летит). Для 2.5D — +X.")]
        public Vector3 Forward = Vector3.right;

        [Header("Оси шарниров в локальных координатах узлов (проверить по кадру)")]
        public Vector3 PodTiltAxis = Vector3.right;
        public Vector3 ShoulderAxis = Vector3.forward;
        public Vector3 FingerAxis = Vector3.forward;
        public float FingerOpenDeg = 18f;
        public float FingerClosedDeg = -6f;

        [Header("Свечение")]
        public Color GlowCalm = new Color(0.44f, 0.83f, 0.69f);
        public Color GlowCoActivation = new Color(0.65f, 0.55f, 0.82f);
        public Color GlowJoy = new Color(0.95f, 0.85f, 0.45f);
        public float GlowBase = 1.4f;
        public float GlowBoost = 3.5f;

        [Header("Движение")]
        public float MaxTiltDeg = 14f;
        public float BobAmplitude = 0.05f;
        public float FollowSharpness = 30f;

        Transform _podL, _podR, _shoulder, _wrist, _fingerIn, _fingerOut, _payload;
        Transform _eyePivotL, _eyePivotR, _leafPivot;
        Quaternion _podL0, _podR0, _shoulder0, _fingerIn0, _fingerOut0, _leaf0, _body0;
        readonly List<Renderer> _glow = new List<Renderer>();
        readonly List<Renderer> _eyes = new List<Renderer>();
        MaterialPropertyBlock _mpb;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int EmissiveFactorId = Shader.PropertyToID("emissiveFactor");

        Vector3 _pos; bool _hasPos;
        float _clock, _tilt, _podTilt, _shake, _glowLevel, _joy, _blink, _nextBlink = 2f, _reach, _grip, _gripTarget;
        GameObject _carried;

        public Transform PayloadSocket => _payload;

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (Body == null) Body = transform.childCount > 0 ? transform.GetChild(0) : transform;
            _body0 = Body.localRotation;
            _podL = Find("RST_Pod_L_PIVOT"); _podR = Find("RST_Pod_R_PIVOT");
            _shoulder = Find("RST_Gripper_SHOULDER_PIVOT"); _wrist = Find("RST_Gripper_WRIST_PIVOT");
            _fingerIn = Find("RST_Finger_inner_PIVOT"); _fingerOut = Find("RST_Finger_outer_PIVOT");
            _payload = Find("RST_Payload_SOCKET");
            if (_podL) _podL0 = _podL.localRotation;
            if (_podR) _podR0 = _podR.localRotation;
            if (_shoulder) _shoulder0 = _shoulder.localRotation;
            if (_fingerIn) _fingerIn0 = _fingerIn.localRotation;
            if (_fingerOut) _fingerOut0 = _fingerOut.localRotation;

            // У глаз и ростка нет шарниров: создаём опорные точки по габаритам мешей.
            _eyePivotL = MakePivot("RST_Eye_L", PivotAt.Center);
            _eyePivotR = MakePivot("RST_Eye_R", PivotAt.Center);
            _leafPivot = MakePivot(new[] { "RST_Antenna_stem", "RST_Leaf_large", "RST_Leaf_small" }, PivotAt.Bottom, "Leaf_PIVOT");
            if (_leafPivot) _leaf0 = _leafPivot.localRotation;

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("eye")) _eyes.Add(r);
                if (n.Contains("eye") || n.Contains("light_disc") || n.Contains("light_inner") || n.Contains("nozzle_rim")) _glow.Add(r);
            }
        }

        enum PivotAt { Center, Bottom }

        Transform Find(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == name || t.name.StartsWith(name + "_Mesh") || t.name.StartsWith(name + ".")) return t;
            return null;
        }

        Transform MakePivot(string node, PivotAt at) => MakePivot(new[] { node }, at, node + "_PIVOT");

        Transform MakePivot(string[] nodes, PivotAt at, string pivotName)
        {
            var parts = new List<Transform>();
            Bounds b = default; bool has = false;
            foreach (var n in nodes)
            {
                var t = Find(n);
                if (t == null) continue;
                parts.Add(t);
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                {
                    if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                }
            }
            // Прожилки листьев — отдельные меши RST_Leaf_*_Vein/Midrib: двигаем их вместе с листом.
            if (pivotName == "Leaf_PIVOT")
                foreach (var t in GetComponentsInChildren<Transform>(true))
                    if ((t.name.StartsWith("RST_Leaf_") || t.name.StartsWith("RST_Antenna_stem")) && !parts.Contains(t) && t.GetComponent<Renderer>()) parts.Add(t);
            if (!has || parts.Count == 0) return null;
            var pivot = new GameObject(pivotName).transform;
            var parent = parts[0].parent;
            pivot.SetParent(parent, false);
            pivot.position = at == PivotAt.Center ? b.center : new Vector3(b.center.x, b.min.y, b.center.z);
            pivot.rotation = parent.rotation;
            foreach (var p in parts) p.SetParent(pivot, true);
            return pivot;
        }

        /// <summary>Главный вызов каждый кадр.</summary>
        public void Apply(Vector3 worldPos, float verticalVelocity, ControlState state, float intensity, float dt)
        {
            if (dt <= 0f) dt = 0.0001f;
            if (!_hasPos) { _pos = worldPos; _hasPos = true; }
            _pos = Vector3.Lerp(_pos, worldPos, 1f - Mathf.Exp(-dt * FollowSharpness));
            _clock += dt;

            bool rest = state == ControlState.Rest;
            float bob = (rest ? 1f : 0.3f) * Mathf.Sin(_clock * 2.1f) * BobAmplitude + _joy * Mathf.Abs(Mathf.Sin(_clock * 9f)) * 0.08f;
            transform.position = _pos + Vector3.up * bob;

            // Наклон корпуса: нос вверх при подъёме, вниз при спуске (вокруг оси, перпендикулярной полёту).
            float targetTilt = Mathf.Clamp(verticalVelocity / 2.6f, -1f, 1f) * MaxTiltDeg;
            _tilt = Mathf.Lerp(_tilt, targetTilt, 1f - Mathf.Exp(-dt * 8f));
            _shake = Mathf.MoveTowards(_shake, state == ControlState.Both ? 1f : 0f, dt * 4f);
            float wobble = _shake * Mathf.Sin(_clock * 38f) * 3f;
            Vector3 pitchAxis = Vector3.Cross(Vector3.up, Forward.normalized);
            Body.localRotation = _body0;
            Body.rotation = Quaternion.AngleAxis(-_tilt + wobble, pitchAxis) * Quaternion.AngleAxis(wobble * 0.6f, Forward) * Body.rotation;

            // Поды поворачивают сопла по тяге: при подъёме — вниз-назад, при спуске — наоборот.
            _podTilt = Mathf.Lerp(_podTilt, Mathf.Clamp(verticalVelocity / 2.6f, -1f, 1f) * 22f, 1f - Mathf.Exp(-dt * 6f));
            if (_podL) _podL.localRotation = _podL0 * Quaternion.AngleAxis(_podTilt, PodTiltAxis);
            if (_podR) _podR.localRotation = _podR0 * Quaternion.AngleAxis(_podTilt, PodTiltAxis);

            // Росток на макушке пружинит от движения и мягко качается в покое.
            if (_leafPivot)
            {
                float sway = Mathf.Sin(_clock * 1.7f) * 4f - _tilt * 0.6f + wobble * 1.5f + _joy * Mathf.Sin(_clock * 12f) * 8f;
                _leafPivot.localRotation = _leaf0 * Quaternion.AngleAxis(sway, pitchAxis == Vector3.zero ? Vector3.forward : Body.InverseTransformDirection(pitchAxis));
            }

            // Моргание раз в 2.5–5.5 с, при радости — довольный прищур.
            _nextBlink -= dt;
            if (_nextBlink <= 0f) { _blink = 1f; _nextBlink = Random.Range(2.5f, 5.5f); }
            _blink = Mathf.MoveTowards(_blink, 0f, dt * 7f);
            float eyeY = 1f - Mathf.Sin(_blink * Mathf.PI) * 0.92f;
            eyeY = Mathf.Min(eyeY, 1f - _joy * 0.55f);
            if (_eyePivotL) _eyePivotL.localScale = new Vector3(1f, eyeY, 1f);
            if (_eyePivotR) _eyePivotR.localScale = new Vector3(1f, eyeY, 1f);

            // Клешня: вытягивается к цели (_reach), пальцы раскрыты/сжаты (_grip).
            _grip = Mathf.MoveTowards(_grip, _gripTarget, dt * 5f);
            if (_shoulder) _shoulder.localRotation = _shoulder0 * Quaternion.AngleAxis(Mathf.Lerp(0f, -35f, _reach) + Mathf.Sin(_clock * 1.3f) * 3f, ShoulderAxis);
            float finger = Mathf.Lerp(FingerOpenDeg, FingerClosedDeg, _grip);
            if (_fingerIn) _fingerIn.localRotation = _fingerIn0 * Quaternion.AngleAxis(finger, FingerAxis);
            if (_fingerOut) _fingerOut.localRotation = _fingerOut0 * Quaternion.AngleAxis(-finger, FingerAxis);

            // Свечение глаз и сопел.
            _joy = Mathf.MoveTowards(_joy, 0f, dt * 0.6f);
            float target = GlowBase + GlowBoost * (state == ControlState.Up || state == ControlState.Down ? intensity : 0f) + _joy * 2f;
            _glowLevel = Mathf.Lerp(_glowLevel, target, 1f - Mathf.Exp(-dt * 10f));
            var col = Color.Lerp(Color.Lerp(GlowCalm, GlowJoy, _joy), GlowCoActivation, _shake) * _glowLevel;
            foreach (var r in _glow)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionId, col);
                _mpb.SetColor(EmissiveFactorId, col);
                r.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Насколько клешня тянется вперёд (0..1) — например, к табличке меню при удержании.</summary>
        public void SetReach(float reach) => _reach = Mathf.Clamp01(reach);
        /// <summary>Сжать (true) или раскрыть (false) пальцы.</summary>
        public void Grip(bool closed) => _gripTarget = closed ? 1f : 0f;
        /// <summary>Радость: подпрыгивание, прищур, тёплое свечение (успех урока, доставка).</summary>
        public void Celebrate() => _joy = 1f;

        /// <summary>Взять объект в клешню (семя при доставке). null — отпустить.</summary>
        public void Carry(GameObject item)
        {
            if (_carried && _carried != item) _carried.transform.SetParent(null, true);
            _carried = item;
            if (item == null || _payload == null) { Grip(false); return; }
            item.transform.SetParent(_payload, false);
            item.transform.localPosition = Vector3.zero;
            Grip(true);
        }

        /// <summary>Отпустить переносимый объект (например, в приёмник) и вернуть его.</summary>
        public GameObject Release()
        {
            var c = _carried;
            if (c) c.transform.SetParent(null, true);
            _carried = null;
            Grip(false);
            return c;
        }
    }
}
