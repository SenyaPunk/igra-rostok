using System.Collections.Generic;
using Rostok.Core;
using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Процедурная анимация 3D-робота по шарнирам модели (скелета и клипов у модели нет, только Empty-узлы).
    /// - Парение, наклон корпуса и поворот подов по тяге, моргание, качание ростка.
    /// - Клешня — главный «актёр»: в покое слегка «дышит», тянется к цели (табличка, семя, приёмник) настоящим
    ///   прицеливанием плеча, перед захватом раскрывается, хватает с пружинной отдачей, держит семя, бросает его в приёмник.
    /// - Победа: присед, прыжок со сжатием-растяжением, полный оборот, взмах клешнёй, золотое свечение, мягкая посадка.
    /// - Совместная активация: лиловая дрожь.
    /// Оси шарниров зависят от импорта, поэтому прицеливание плеча считается через направления в мире, а не через угол по оси.
    /// </summary>
    public sealed partial class RobotRig : MonoBehaviour
    {
        [Header("Модель")]
        [Tooltip("Корень модели (RST_Robot_ROOT или его родитель). Наклоняется, покачивается, сжимается при прыжке.")]
        public Transform Body;
        [Tooltip("Направление «вперёд» робота в мире (куда летит). Для 2.5D — +X.")]
        public Vector3 Forward = Vector3.right;

        [Header("Оси шарниров в локальных координатах узлов (проверить по кадру)")]
        public Vector3 PodTiltAxis = Vector3.right;
        public Vector3 WristAxis = Vector3.forward;
        public Vector3 FingerAxis = Vector3.forward;
        public float FingerOpenDeg = 26f;
        public float FingerClosedDeg = -6f;
        [Tooltip("Максимальный угол, на который плечо может довернуть клешню к цели.")]
        public float MaxReachDeg = 125f;
        [Tooltip("Телескопический ход предплечья в метрах: позволяет дотянуться через зазор до таблички.")]
        public float MaxReachExtension = 0.24f;

        [Header("Свечение")]
        public Color GlowCalm = new Color(0.44f, 0.83f, 0.69f);
        public Color GlowCoActivation = new Color(0.65f, 0.55f, 0.82f);
        public Color GlowJoy = new Color(0.98f, 0.84f, 0.42f);
        public float GlowBase = 1.4f;
        public float GlowBoost = 3.5f;

        [Header("Движение")]
        public float MaxTiltDeg = 14f;
        public float BobAmplitude = 0.05f;
        public float FollowSharpness = 30f;

        [Header("Эффекты (необязательно)")]
        public ParticleSystem CelebrateSparks;

        Transform _podL, _podR, _shoulder, _wrist, _fingerIn, _fingerOut, _payload;
        Transform _eyePivotL, _eyePivotR, _leafPivot;
        Transform _hookTarget, _gripPoint, _innerTip, _outerTip;
        bool _stationArmTarget;
        Vector3? _deliveryHover;bool _deferredDeliveryJoy;
        public void SetDeliveryHover(Vector3? target)
        {
            _deliveryHover=target;
            if(!target.HasValue&&_deferredDeliveryJoy){_deferredDeliveryJoy=false;Celebrate(false);}
        }
        Quaternion _podL0, _podR0, _shoulder0, _wrist0, _fingerIn0, _fingerOut0, _leaf0, _body0;
        Vector3 _bodyScale0 = Vector3.one;
        Vector3 _faceForwardLocal = Vector3.forward;
        Vector3 _armRestLocal, _wristPos0, _wristExtendAxis; // плечо → сокет и ход телескопического предплечья
        float _reachExtension, _forearmLength = 0.145815f;
        Transform _forearm;
        Vector3 _forearmPos0, _forearmScale0;
        readonly List<Transform> _telescopicTips = new List<Transform>();
        readonly List<Vector3> _telescopicTipPositions = new List<Vector3>();
        readonly List<Renderer> _glow = new List<Renderer>();
        MaterialPropertyBlock _mpb;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int EmissiveFactorId = Shader.PropertyToID("emissiveFactor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");

        Vector3 _pos; bool _hasPos;
        float _clock, _tilt, _podTilt, _shake, _glowLevel, _blink, _nextBlink = 2f;
        // Клешня
        Vector3? _reachTarget; float _reachWeight, _reachShown;
        float _grip, _gripVel, _gripTarget, _anticipate;
        Quaternion _shoulderAim = Quaternion.identity;
        // Радость
        float _joy, _celebrateT = -1f; bool _bigCelebrate;
        Color _modeGlow, _modeGlowFrom, _modeGlowTarget;
        float _modeGlowT = 1f;
        bool _usesModeGlow;
        float _effortPitch, _effortWeight, _effortShown, _flinchTime = -1f;
        float _wristPourTarget, _wristPourShown, _stationHeadingTarget, _stationHeading;
        float _stationHeadingFrom, _stationTurnAge; bool _stationFullTurn;
        Quaternion _stationFacingRotation=Quaternion.identity,_stationFacingFrom=Quaternion.identity,_stationFacingTarget=Quaternion.identity;
        public Vector3 StationFacingDirection => Body ? Body.rotation*Quaternion.Inverse((Body.parent?Body.parent.rotation:Quaternion.identity)*_body0)*Forward.normalized : Forward.normalized;
        Vector3 _flinchDirection;
        // Переносимый предмет и бросок
        GameObject _carried;
        GameObject _dropping; Vector3 _dropFrom, _dropTo, _dropScale; float _dropT = -1f; Transform _dropTarget;

        public bool InputFrozen { get; set; }
        public Transform PayloadSocket => _payload;
        public Transform GripPoint => _gripPoint ? _gripPoint : _payload;
        public bool IsCelebrating => _celebrateT >= 0f;

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if(!GetComponent<Levels.RobotArmSleeves>())gameObject.AddComponent<Levels.RobotArmSleeves>();
            if (Body == null) Body = transform.childCount > 0 ? transform.GetChild(0) : transform;
            _body0 = Body.localRotation;
            _bodyScale0 = Body.localScale;
            // Forward is the flight axis, not the model's face. Calibrate the face from
            // the rendered eyes and chassis so prefab/import rotations cannot reverse it.
            var eyeL = Find("RST_Eye_L")?.GetComponent<Renderer>();
            var eyeR = Find("RST_Eye_R")?.GetComponent<Renderer>();
            var chassis = Find("RST_Internal_chassis")?.GetComponent<Renderer>();
            if (eyeL && eyeR && chassis)
            {
                Vector3 face = Vector3.ProjectOnPlane((eyeL.bounds.center + eyeR.bounds.center) * 0.5f - chassis.bounds.center, Body.up);
                if (face.sqrMagnitude > 0.00001f) _faceForwardLocal = Body.InverseTransformDirection(face).normalized;
            }
            _podL = Find("RST_Pod_L_PIVOT"); _podR = Find("RST_Pod_R_PIVOT");
            _shoulder = Find("RST_Gripper_SHOULDER_PIVOT"); _wrist = Find("RST_Gripper_WRIST_PIVOT");
            _fingerIn = Find("RST_Finger_inner_PIVOT"); _fingerOut = Find("RST_Finger_outer_PIVOT");
            _payload = Find("RST_Payload_SOCKET");
            if (_wrist && _payload)
            {
                _innerTip = MakeFingerTip("RST_Gripper_finger_inner");
                _outerTip = MakeFingerTip("RST_Gripper_finger_outer");
                _gripPoint = new GameObject("GripPoint").transform;
                _gripPoint.SetParent(_wrist, false);
                RefreshGripPoint();
            }
            if (_podL) _podL0 = _podL.localRotation;
            if (_podR) _podR0 = _podR.localRotation;
            if (_shoulder) _shoulder0 = _shoulder.localRotation;
            if (_wrist)
            {
                _wrist0 = _wrist.localRotation; _wristPos0 = _wrist.localPosition;
                _wristExtendAxis = _wristPos0.normalized;
            }
            if (_fingerIn) _fingerIn0 = _fingerIn.localRotation;
            if (_fingerOut) _fingerOut0 = _fingerOut.localRotation;
            if (_shoulder && _payload && _shoulder.parent)
                _armRestLocal = _shoulder.parent.InverseTransformVector(_payload.position - _shoulder.position);
            _forearm = Find("RST_Gripper_forearm");
            if (_forearm)
            {
                _forearmPos0 = _forearm.localPosition; _forearmScale0 = _forearm.localScale;
                var mesh = _forearm.GetComponentInChildren<MeshFilter>();
                if (mesh && mesh.sharedMesh) _forearmLength = Mathf.Max(.01f, mesh.sharedMesh.bounds.size.y * _forearmScale0.y);
            }
            // The authored wrist housing is beside the wrist pivot in the GLB hierarchy.
            foreach (string name in new[] { "RST_Gripper_forearm_collar_distal", "RST_Gripper_wrist_axle", "RST_Gripper_wrist_ball", "RST_Gripper_wrist_hub" })
            {
                var tip = Find(name);
                if (tip) { _telescopicTips.Add(tip); _telescopicTipPositions.Add(tip.localPosition); }
            }

            // У глаз и ростка нет шарниров: создаём опорные точки по габаритам мешей.
            _eyePivotL = MakePivot(new[] { "RST_Eye_L" }, PivotAt.Center, "RST_Eye_L_PIVOT");
            _eyePivotR = MakePivot(new[] { "RST_Eye_R" }, PivotAt.Center, "RST_Eye_R_PIVOT");
            _leafPivot = MakePivot(new[] { "RST_Antenna_stem", "RST_Leaf_large", "RST_Leaf_small" }, PivotAt.Bottom, "Leaf_PIVOT");
            if (_leafPivot) _leaf0 = _leafPivot.localRotation;

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("eye") || n.Contains("light_disc") || n.Contains("light_inner") || n.Contains("nozzle_rim")) _glow.Add(r);
            }
        }

        Transform MakeFingerTip(string name)
        {
            var finger = Find(name);
            var filter = finger ? finger.GetComponent<MeshFilter>() : null;
            if (!filter || !filter.sharedMesh) return null;
            // Derive the contact from the actual distal finger geometry. The payload
            // socket is an item attachment point and need not coincide with the jaws.
            var bounds = filter.sharedMesh.bounds;
            Vector3 direction = finger.InverseTransformDirection(_payload.position - _wrist.position).normalized;
            Vector3 extent = bounds.extents;
            var tip = new GameObject(name + "_Contact").transform;
            tip.SetParent(finger, false);
            tip.localPosition = bounds.center + new Vector3(
                Mathf.Abs(direction.x) > .15f ? Mathf.Sign(direction.x) * extent.x : 0,
                Mathf.Abs(direction.y) > .15f ? Mathf.Sign(direction.y) * extent.y : 0,
                Mathf.Abs(direction.z) > .15f ? Mathf.Sign(direction.z) * extent.z : 0);
            return tip;
        }

        void RefreshGripPoint()
        {
            if (!_gripPoint) return;
            _gripPoint.position = _innerTip && _outerTip ? (_innerTip.position + _outerTip.position) * .5f : _payload.position;
        }

        enum PivotAt { Center, Bottom }

        Transform Find(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == name || t.name.StartsWith(name + "_Mesh") || t.name.StartsWith(name + ".")) return t;
            return null;
        }

        Transform MakePivot(string[] nodes, PivotAt at, string pivotName)
        {
            var parts = new List<Transform>();
            Bounds b = default; bool has = false;
            foreach (var n in nodes)
            {
                var t = Find(n);
                if (t == null) continue;
                parts.Add(t);
                foreach (var r in t.GetComponentsInChildren<Renderer>(true)) { if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds); }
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

        public void SetReachTarget(Transform target)
        {
            _stationArmTarget = false;
            _hookTarget = target;
            SetReachTarget(target ? (Vector3?)target.position : null, target ? 1f : 0f);
        }

        // ------------------------------------------------------------------ API

        /// <summary>Тянуть клешню к точке мира с весом 0..1 (null — вернуть в покой). Перед захватом пальцы раскрываются.</summary>
        public void SetReachTarget(Vector3? worldTarget, float weight)
        {
            _reachTarget = worldTarget;
            _reachWeight = worldTarget.HasValue ? Mathf.Clamp01(weight) : 0f;
            _anticipate = _gripTarget < 0.5f ? _reachWeight : 0f;
        }

        /// <summary>Совместимость: вытянуть клешню вперёд-вниз без конкретной цели.</summary>
        public void SetReach(float reach)
        {
            if (reach <= 0.001f) { SetReachTarget(null, 0f); return; }
            SetReachTarget(transform.position + Forward.normalized * 1.2f + Vector3.down * 0.5f, reach);
        }

        /// <summary>Сжать (true) или раскрыть (false) пальцы — с пружинной отдачей.</summary>
        public void Grip(bool closed)
        {
            if (closed && _gripTarget < 0.5f) _gripVel += 9f; // «щёлк» — быстрый замах пальцев
            _gripTarget = closed ? 1f : 0f;
            if (closed) _anticipate = 0f;
        }

        /// <summary>Радость. big = победа в конце уровня (прыжок, оборот, взмах клешнёй, искры), иначе — короткий кивок.</summary>
        public void Celebrate(bool big = false)
        {
            if(big&&_deliveryHover.HasValue){_deferredDeliveryJoy=true;return;}
            _celebrateT = 0f;
            _bigCelebrate = big;
            _joy = 1f;
            if (big && CelebrateSparks) CelebrateSparks.Play();
        }

        /// <summary>Есть ли предмет в клешне.</summary>
        public bool HasPayload => _carried != null;

        /// <summary>Прикрепить временный предмет к клешне.</summary>
        public void Carry(GameObject item)
        {
            if (_carried && _carried != item) _carried.transform.SetParent(null, true);
            _carried = item;
            if (item == null || _payload == null) { Grip(false); return; }
            item.transform.SetParent(_payload, false);
            item.transform.localPosition = Vector3.zero;
            Grip(true);
        }

        /// <summary>Отпустить переносимый объект и вернуть его.</summary>
        public GameObject Release()
        {
            var c = _carried;
            if (c) c.transform.SetParent(null, true);
            _carried = null;
            Grip(false);
            return c;
        }

        /// <summary>Разжать клешню над целью: предмет по дуге падает в неё и исчезает (семя ложится в приёмник).</summary>
        public void CancelPayloadDrop(){if(_dropping)Destroy(_dropping);_dropping=null;_dropT=-1;var item=Release();if(item)Destroy(item);}

        public void DropInto(Transform target)
        {
            var c = Release();
            if (c == null || target == null) { if (c) Destroy(c); return; }
            _dropping = c; _dropTarget = target; _dropFrom = c.transform.position;
            _dropTo = target.position; _dropScale = c.transform.localScale; _dropT = 0f;
        }

        /// <summary>Continuous level-station aim. Unlike a hanging hook this never teleports the body to the contact.</summary>
        public void SetArmTarget(Vector3? worldTarget, float weight = 1f)
        {
            _hookTarget = null; _stationArmTarget = worldTarget.HasValue;
            SetReachTarget(worldTarget, weight);
        }

        /// <summary>Close the actual finger pivots proportionally to the second channel.</summary>
        public void SetGripForce(float force)
        {
            _gripTarget = Mathf.Clamp01(force);
            _anticipate = 0f;
        }

        /// <summary>Change the mode colour over 0.3 seconds while preserving the tutorial's joy and blink animation.</summary>
        public void SetModeGlow(Color colour)
        {
            if (!_usesModeGlow)
            {
                _usesModeGlow = true; _modeGlow = GlowCalm;
                _modeGlowTarget = GlowCalm;
            }
            if ((_modeGlowTarget - colour).maxColorComponent < .0001f && (colour - _modeGlowTarget).maxColorComponent < .0001f) return;
            _modeGlowFrom = _modeGlow; _modeGlowTarget = colour; _modeGlowT = 0f;
        }

        /// <summary>Small body lean for watering or turning a gate handle, layered on the authored joint rig.</summary>
        public void SetEffortPose(float pitchDegrees, float weight)
        { _effortPitch = pitchDegrees; _effortWeight = Mathf.Clamp01(weight); }

        public void SetWristPour(float amount) { _wristPourTarget = Mathf.Clamp01(amount); }

        /// <summary>Turn the actual eyes toward a menu target, keeping the body upright.</summary>
        public void SetMenuFacing(Vector3 worldDirection)
        {
            Quaternion authored = (Body.parent ? Body.parent.rotation : Quaternion.identity) * _body0;
            Vector3 face = Vector3.ProjectOnPlane(authored * _faceForwardLocal, Vector3.up);
            Vector3 toward = Vector3.ProjectOnPlane(worldDirection, Vector3.up);
            if (face.sqrMagnitude < 0.00001f || toward.sqrMagnitude < 0.00001f) return;
            float yaw = Vector3.SignedAngle(face, toward, Vector3.up);
            SetStationFacing(transform.position + Quaternion.AngleAxis(yaw, Vector3.up) * Forward, true);
        }

        public void SetStationFacing(Vector3? worldTarget, bool fullTurn = false, Vector3? fromPosition = null)
        {
            if (_menuChoiceOwned && !_applyingMenuChoice) return;
            float target = 0f;Quaternion facing=Quaternion.identity;
            if(worldTarget.HasValue){
                Vector3 delta=worldTarget.Value-(fromPosition??transform.position);
                if(delta.sqrMagnitude>.005f)facing=Quaternion.LookRotation(delta.normalized,Vector3.up)*Quaternion.Inverse(Quaternion.LookRotation(Forward.normalized,Vector3.up));
                if(new Vector2(delta.x,delta.z).sqrMagnitude>.005f)
                    target=fullTurn?Mathf.Atan2(-delta.z,delta.x)*Mathf.Rad2Deg
                        :Mathf.Clamp(Mathf.Atan2(-delta.z,Mathf.Abs(delta.x)+.15f)*Mathf.Rad2Deg,-18f,18f);
            }
            if(fullTurn!=_stationFullTurn||(fullTurn?Quaternion.Angle(_stationFacingTarget,facing)>.5f:Mathf.Abs(Mathf.DeltaAngle(_stationHeadingTarget,target))>.5f)){
                _stationFacingFrom=_stationFullTurn?_stationFacingRotation:Quaternion.AngleAxis(_stationHeading,Vector3.up);_stationFacingTarget=facing;
                _stationHeadingFrom=_stationHeading;_stationTurnAge=0f;_stationHeadingTarget=target;
            }
            _stationFullTurn=fullTurn;
        }

        public void Flinch(Vector3 away)
        {
            _flinchDirection = away.sqrMagnitude > .001f ? away.normalized : -Forward.normalized;
            _flinchTime = 0f;_blink=1f;
            _reachWeight = 0f;
            _hookTarget = null;
            Grip(false);
        }

        // ------------------------------------------------------------------ Кадр

        /// <summary>Главный вызов каждый кадр.</summary>
        public void Apply(Vector3 worldPos, float verticalVelocity, ControlState state, float intensity, float dt)
        {
            if(InputFrozen){state=ControlState.Rest;intensity=0f;verticalVelocity=0f;_shake=0f;}
            if(_deliveryHover.HasValue){worldPos=_deliveryHover.Value;verticalVelocity=0;state=ControlState.Rest;intensity=0;}
            if (dt <= 0f) dt = 0.0001f;
            if (!_hasPos) { _pos = worldPos; _hasPos = true; }
            _pos = Vector3.Lerp(_pos, worldPos, 1f - Mathf.Exp(-dt * FollowSharpness));
            _clock += dt;
            AdvanceMenuChoice(dt);

            // ---- Победа / кивок: смещение, вращение, сжатие-растяжение поверх обычного движения
            Vector3 celebrateOffset = Vector3.zero; float spin = 0f, squash = 0f, armWave = 0f;
            if (_celebrateT >= 0f)
            {
                _celebrateT += dt;
                if (_bigCelebrate) CelebrateBig(_celebrateT, out celebrateOffset, out spin, out squash, out armWave);
                else CelebrateSmall(_celebrateT, out celebrateOffset, out squash);
                if (_celebrateT > (_bigCelebrate ? 2.6f : 0.9f)) _celebrateT = -1f;
            }

            bool rest = state == ControlState.Rest;
            float bob = (InputFrozen?0f:rest ? 1f : 0.3f) * Mathf.Sin(_clock * 2.1f) * BobAmplitude;
            Vector3 recoil = Vector3.zero;
            float recoilTilt = 0f;
            if (_flinchTime >= 0f)
            {
                _flinchTime += dt;
                float t = Mathf.Clamp01(_flinchTime / .32f);
                float kick = Mathf.Sin(t * Mathf.PI) * (1f - t);
                recoil = _flinchDirection * (.46f * kick);
                recoilTilt = -23f * kick;
                if (t >= 1f) _flinchTime = -1f;
            }
            _effortShown = Mathf.Lerp(_effortShown, _effortWeight, 1f - Mathf.Exp(-dt * 8f));
            _stationTurnAge+=dt;
            if(_stationFullTurn)_stationFacingRotation=Quaternion.Slerp(_stationFacingFrom,_stationFacingTarget,Mathf.SmoothStep(0f,1f,_stationTurnAge/.35f));
            _stationHeading = _stationFullTurn
                ? Mathf.LerpAngle(_stationHeadingFrom,_stationHeadingTarget,Mathf.SmoothStep(0f,1f,_stationTurnAge/.35f))
                : Mathf.LerpAngle(_stationHeading,_stationHeadingTarget,1f-Mathf.Exp(-dt*7f));
            transform.position = _pos + Vector3.up * bob + celebrateOffset + recoil;

            // ---- Корпус: наклон по вертикальной скорости, дрожь при совместной активации, оборот при победе
            float targetTilt = Mathf.Clamp(verticalVelocity / 2.6f, -1f, 1f) * MaxTiltDeg;
            _tilt = Mathf.Lerp(_tilt, targetTilt, 1f - Mathf.Exp(-dt * 8f));
            _shake = Mathf.MoveTowards(_shake, state == ControlState.Both ? 1f : 0f, dt * 4f);
            float wobble = _shake * Mathf.Sin(_clock * 38f) * 3f;
            Vector3 fwd = Forward.normalized;
            Vector3 pitchAxis = Vector3.Cross(Vector3.up, fwd);
            Body.localRotation = _body0;
            Body.rotation = Quaternion.AngleAxis(spin,Vector3.up) * (_stationFullTurn?_stationFacingRotation:Quaternion.AngleAxis(_stationHeading,Vector3.up)) * Quaternion.AngleAxis(-_tilt + wobble + (InputFrozen?0f:_effortPitch * _effortShown) + recoilTilt, pitchAxis) * Quaternion.AngleAxis(wobble * 0.6f, fwd) * Body.rotation;
            // Сжатие-растяжение с сохранением объёма.
            float sy = 1f + squash, sxz = 1f / Mathf.Sqrt(Mathf.Max(0.5f, sy));
            Body.localScale = new Vector3(_bodyScale0.x * sxz, _bodyScale0.y * sy, _bodyScale0.z * sxz);

            // ---- Поды: сопла поворачиваются по тяге, при радости — разводятся в стороны
            _podTilt = Mathf.Lerp(_podTilt, Mathf.Clamp(verticalVelocity / 2.6f, -1f, 1f) * 22f, 1f - Mathf.Exp(-dt * 6f));
            float podJoy = _joy * Mathf.Sin(_clock * 10f) * 10f;
            if (_podL) _podL.localRotation = _podL0 * Quaternion.AngleAxis(_podTilt + podJoy, PodTiltAxis);
            if (_podR) _podR.localRotation = _podR0 * Quaternion.AngleAxis(_podTilt - podJoy, PodTiltAxis);

            // ---- Росток на макушке: инерция от движения, качание в покое, «пружина» при радости
            if (_leafPivot)
            {
                float sway = Mathf.Sin(_clock * 1.7f) * 4f - _tilt * 0.6f + wobble * 1.5f + _joy * Mathf.Sin(_clock * 12f) * 9f - squash * 40f;
                _leafPivot.localRotation = _leaf0 * Quaternion.AngleAxis(sway, Body.InverseTransformDirection(pitchAxis));
            }

            // ---- Глаза: моргание раз в 2.5–5.5 с, при радости — довольный прищур
            _nextBlink -= dt;
            if (_nextBlink <= 0f) { _blink = 1f; _nextBlink = Random.Range(2.5f, 5.5f); }
            _blink = Mathf.MoveTowards(_blink, 0f, dt * 7f);
            float eyeY = 1f - Mathf.Sin(_blink * Mathf.PI) * 0.92f;
            if(_flinchTime>=0f)eyeY=Mathf.Min(eyeY,.08f);
            eyeY = Mathf.Min(eyeY, 1f - _joy * 0.6f);
            if (_eyePivotL) _eyePivotL.localScale = new Vector3(1f, eyeY, 1f);
            if (_eyePivotR) _eyePivotR.localScale = new Vector3(1f, eyeY, 1f);

            if (_hookTarget) SetReachTarget((Vector3?)_hookTarget.position, 1f);
            AnimateClaw(dt, armWave);
            AnimateDrop(dt);
            if (_stationArmTarget && _reachTarget.HasValue && _shoulder && GripPoint && _reachShown > .001f)
            {
                // The socket used by the tutorial is behind the physical finger tips.
                // Station contact is solved against those tips, while the body remains at
                // its smoothly followed position. This is separate from a hanging hook lock.
                RefreshGripPoint();
                Vector3 arm = GripPoint.position - _shoulder.position;
                Vector3 toward = _reachTarget.Value - _shoulder.position;
                if (arm.sqrMagnitude > .00001f && toward.sqrMagnitude > .00001f)
                {
                    var correction = Quaternion.FromToRotation(arm, toward);
                    _shoulder.rotation = Quaternion.Slerp(Quaternion.identity, correction, _reachShown) * _shoulder.rotation;
                }
                RefreshGripPoint();
            }
            if (_hookTarget && _shoulder && GripPoint)
            {
                RefreshGripPoint();
                Vector3 arm = GripPoint.position - _shoulder.position;
                Vector3 toward = _hookTarget.position - _shoulder.position;
                if (arm.sqrMagnitude > .00001f && toward.sqrMagnitude > .00001f)
                    _shoulder.rotation = Quaternion.FromToRotation(arm, toward) * _shoulder.rotation;
                RefreshGripPoint();
                transform.position += _hookTarget.position - GripPoint.position;
            }

            // ---- Свечение глаз и сопел
            _joy = Mathf.MoveTowards(_joy, 0f, dt * (_bigCelebrate ? 0.4f : 0.9f));
            float target = GlowBase + GlowBoost * (state == ControlState.Up || state == ControlState.Down ? intensity : 0f) + _joy * 2.5f;
            _glowLevel = Mathf.Lerp(_glowLevel, target, 1f - Mathf.Exp(-dt * 10f));
            _modeGlowT = Mathf.Min(1f, _modeGlowT + dt / .3f);
            if (_usesModeGlow) _modeGlow = Color.Lerp(_modeGlowFrom, _modeGlowTarget, _modeGlowT * _modeGlowT * (3f - 2f * _modeGlowT));
            var baseGlow = _usesModeGlow ? _modeGlow : GlowCalm;
            var col = Color.Lerp(Color.Lerp(baseGlow, GlowJoy, _joy), GlowCoActivation, _shake) * _glowLevel;
            foreach (var r in _glow)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                bool modeEye = _usesModeGlow && r.name.IndexOf("eye", System.StringComparison.OrdinalIgnoreCase) >= 0;
                var emitted = modeEye ? Color.Lerp(baseGlow, GlowJoy, _joy * .35f) * 1.5f : col;
                _mpb.SetColor(EmissionId, emitted);
                _mpb.SetColor(EmissiveFactorId, emitted);
                if (modeEye)
                {
                    // Distinct base tint survives bright greenhouse lighting; capped eye
                    // emission preserves mint / amber / blue instead of clipping to white.
                    var tint = Color.Lerp(baseGlow, GlowJoy, _joy * .3f);
                    _mpb.SetColor(BaseColorId, tint);
                    _mpb.SetColor(BaseColorFactorId, tint);
                }
                r.SetPropertyBlock(_mpb);
            }
        }

        void AnimateClaw(float dt, float armWave)
        {
            // Пальцы: пружина к цели (раскрыто/сжато) с недодемпфированием — щелчок с лёгкой отдачей.
            float gripGoal = Mathf.Clamp01(_gripTarget - _anticipate * 0.6f);
            // Keep the spring stable through mobile frame stalls, without losing its snap.
            float gripDt = Mathf.Min(dt, 0.05f);
            int steps = Mathf.Max(1, Mathf.CeilToInt(gripDt * 120f));
            float h = gripDt / steps;
            for (int i = 0; i < steps; i++)
            {
                _gripVel += ((gripGoal - _grip) * 180f - _gripVel * 14f) * h;
                _grip += _gripVel * h;
            }
            // В покое пальцы еле заметно «дышат».
            float breathe = _gripTarget < 0.5f && _reachWeight < 0.05f ? Mathf.Sin(_clock * 1.9f) * 0.08f : 0f;
            float finger = Mathf.LerpUnclamped(FingerOpenDeg, FingerClosedDeg, Mathf.Clamp(_grip + breathe, -0.12f, 1f)) + _anticipate * 10f;
            if (_fingerIn) _fingerIn.localRotation = _fingerIn0 * Quaternion.AngleAxis(finger, FingerAxis);
            if (_fingerOut) _fingerOut.localRotation = _fingerOut0 * Quaternion.AngleAxis(-finger, FingerAxis);

            // Запястье: лёгкое покачивание, при прицеливании выравнивается, при взмахе — крутится.
            _wristPourShown = Mathf.Lerp(_wristPourShown, _wristPourTarget, 1f - Mathf.Exp(-dt * 9f));
            if (_wrist) _wrist.localRotation = _wrist0 * Quaternion.AngleAxis(Mathf.Sin(_clock * 1.1f) * 8f * (1f - _reachShown) + armWave * 0.8f + _wristPourShown * 32f, WristAxis);

            // Плечо: прицеливание на цель через направления в мире (не зависит от осей импорта).
            _reachShown = Mathf.Lerp(_reachShown, _reachWeight, 1f - Mathf.Exp(-dt * 9f));
            // Rotation alone cannot bridge the body-to-sign gap: extend the existing
            // forearm along its authored chain, preserving the shoulder and wrist pivots.
            if (_wrist && _shoulder && _shoulder.parent)
            {
                var parent = _shoulder.parent;
                Vector3 rest = parent.TransformVector(_armRestLocal);
                Vector3 extension = parent.TransformVector(_shoulder0 * _wristExtendAxis);
                float scale = Mathf.Max(0.001f, extension.magnitude);
                float wanted = 0f;
                if (_reachTarget.HasValue)
                {
                    float radius = (_reachTarget.Value - _shoulder.position).magnitude;
                    float along = Vector3.Dot(rest, extension / scale);
                    wanted = Mathf.Sqrt(Mathf.Max(0f, along * along + radius * radius - rest.sqrMagnitude)) - along;
                    wanted = Mathf.Clamp(wanted, 0f, _stationArmTarget ? Mathf.Max(MaxReachExtension, .65f) : MaxReachExtension) * _reachShown;
                }
                _reachExtension = Mathf.Lerp(_reachExtension, wanted, 1f - Mathf.Exp(-dt * 12f));
                float localExtension = _reachExtension / scale;
                Vector3 delta = _wristExtendAxis * localExtension;
                _wrist.localPosition = _wristPos0 + delta;
                for (int i = 0; i < _telescopicTips.Count; i++)
                    _telescopicTips[i].localPosition = _telescopicTipPositions[i] + delta;
                if (_forearm)
                {
                    _forearm.localPosition = _forearmPos0 + delta * .5f;
                    _forearm.localScale = new Vector3(_forearmScale0.x,
                        _forearmScale0.y * (1f + localExtension / _forearmLength), _forearmScale0.z);
                }
            }
            if (_shoulder && _shoulder.parent && _armRestLocal != Vector3.zero)
            {
                Quaternion aim = Quaternion.identity;
                if (_reachTarget.HasValue && _reachShown > 0.001f)
                {
                    Vector3 extension = _wrist ? _shoulder0 * (_wrist.localPosition - _wristPos0) : Vector3.zero;
                    Vector3 rest = _shoulder.parent.TransformVector(_armRestLocal + extension);
                    Vector3 want = (_reachTarget.Value - _shoulder.position).normalized;
                    var full = Quaternion.FromToRotation(rest, want);
                    full.ToAngleAxis(out float ang, out Vector3 axis);
                    if (ang > 180f) ang -= 360f;
                    ang = Mathf.Clamp(ang, -MaxReachDeg, MaxReachDeg) * _reachShown;
                    aim = Quaternion.AngleAxis(ang, axis);
                }
                // Взмах «привет» при победе — вокруг оси вперёд робота.
                aim = Quaternion.AngleAxis(armWave, Forward.normalized) * aim;
                // Мягкое «дыхание» плеча в покое.
                aim = Quaternion.AngleAxis(Mathf.Sin(_clock * 1.3f) * 3f * (1f - _reachShown), Vector3.Cross(Vector3.up, Forward.normalized)) * aim;
                _shoulderAim = Quaternion.Slerp(_shoulderAim, aim, 1f - Mathf.Exp(-dt * 14f));
                _shoulder.localRotation = _shoulder0;
                _shoulder.rotation = _shoulderAim * _shoulder.rotation;
            }
        }

        void AnimateDrop(float dt)
        {
            if (_dropT < 0f || _dropping == null) return;
            _dropT += dt / 0.55f;
            float t = Mathf.Clamp01(_dropT);
            _dropTo = _dropTarget ? _dropTarget.position : _dropTo;
            // Дуга: лёгкий подброс вверх, затем падение с ускорением.
            Vector3 p = Vector3.Lerp(_dropFrom, _dropTo, t * t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.25f;
            _dropping.transform.position = p;
            _dropping.transform.Rotate(Vector3.up, 540f * dt, Space.World);
            _dropping.transform.localScale = _dropScale * Mathf.Lerp(1f, 0.6f, t);
            if (t >= 1f) { Destroy(_dropping); _dropping = null; _dropT = -1f; }
        }

        // Короткий кивок за выполненный урок: присел — подпрыгнул — пружина.
        static void CelebrateSmall(float t, out Vector3 offset, out float squash)
        {
            float k = Mathf.Clamp01(t / 0.9f);
            float hop = Mathf.Sin(k * Mathf.PI) * 0.18f * (1f - k * 0.3f);
            offset = Vector3.up * hop;
            squash = (k < 0.15f ? -0.12f * (k / 0.15f) : Mathf.Sin((k - 0.15f) * Mathf.PI * 2.4f) * 0.1f * (1f - k));
        }

        // Победа (≈2.6 с): присед-предвкушение → прыжок со вытягиванием и полным оборотом → взмах клешнёй в верхней точке →
        // приземление со сжатием → два затухающих подскока.
        static void CelebrateBig(float t, out Vector3 offset, out float spin, out float squash, out float armWave)
        {
            offset = Vector3.zero; spin = 0f; squash = 0f; armWave = 0f;
            if (t < 0.28f)
            {
                float k = t / 0.28f;                               // присед
                offset = Vector3.down * 0.12f * Smooth(k);
                squash = -0.16f * Smooth(k);
            }
            else if (t < 1.18f)
            {
                float k = (t - 0.28f) / 0.9f;                      // прыжок и оборот
                float h = 4f * k * (1f - k);                       // парабола 0→1→0
                offset = Vector3.up * (h * 0.85f - 0.12f * (1f - Smooth(Mathf.Min(1f, k * 4f))));
                spin = 360f * EaseInOut(k);
                squash = k < 0.25f ? Mathf.Lerp(-0.16f, 0.14f, Smooth(k / 0.25f)) : Mathf.Lerp(0.14f, 0f, Smooth((k - 0.25f) / 0.75f));
                armWave = Mathf.Sin(k * Mathf.PI * 3f) * 35f * Mathf.Sin(k * Mathf.PI);
            }
            else if (t < 1.42f)
            {
                float k = (t - 1.18f) / 0.24f;                     // приземление
                squash = -0.14f * Mathf.Sin(k * Mathf.PI);
                offset = Vector3.down * 0.06f * Mathf.Sin(k * Mathf.PI);
            }
            else
            {
                float k = (t - 1.42f) / 1.18f;                     // затухающие подскоки и довольное покачивание
                float decay = Mathf.Exp(-k * 3.2f);
                offset = Vector3.up * Mathf.Abs(Mathf.Sin(k * Mathf.PI * 3f)) * 0.16f * decay;
                squash = Mathf.Sin(k * Mathf.PI * 6f) * 0.06f * decay;
                armWave = Mathf.Sin(k * Mathf.PI * 4f) * 20f * decay;
            }
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float EaseInOut(float x) { x = Mathf.Clamp01(x); return x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) / 2f; }
    }
}
