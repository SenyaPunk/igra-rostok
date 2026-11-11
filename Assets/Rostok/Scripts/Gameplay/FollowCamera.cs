using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Side camera shared by tutorial and levels. Interaction framing only activates when requested by a level.</summary>
    public sealed class FollowCamera : MonoBehaviour
    {
        void OnEnable() => CameraEdgeBlur.Attach(GetComponent<Camera>());

        public Vector3 Offset = new Vector3(2.6f, 0.4f, -9f);
        public float Smooth = 3.5f;
        public float VerticalFollow = 0.35f;
        public float BaseY = 2.4f;
        public bool ManualUpdate;
        public float BendY;
        float _bumpAge=1f;
        public void Bump(bool enabled) { if(enabled) _bumpAge=0f; }
        public float InteractionBlend => _interactionBlend;
        public bool InteractionActive => _interaction;
        Vector3 _target;
        bool _init, _celebrating, _interaction;
        float _celebrationBlend, _interactionBlend;
        Vector3 _normalPosition, _celebrationTarget, _interactionPosition, _interactionDesired;

        public void SetCelebration(bool active, Vector3 robot, Vector3 receiver)
        {
            if (active && !_celebrating)
                _celebrationTarget = new Vector3((robot.x + receiver.x) * .5f,
                    (robot.y + receiver.y) * .5f + .5f, robot.z + Offset.z * .75f);
            _celebrating = active;
        }

        /// <summary>Frame a station in .7 seconds. The HUD remains in its screen-space document.</summary>
        public void SetInteraction(bool active, Vector3 center, float distance)
        {
            if (active)
            {
                _interactionDesired = center + Vector3.back * Mathf.Max(.8f, distance);
                if (!_interaction && _interactionBlend <= 0f) _interactionPosition = _interactionDesired;
            }
            _interaction = active;
        }

        public void ResetInteraction()
        {
            _interaction = false; _interactionBlend = 0f;
        }

        public void Follow(Vector3 robot)
        {
            var desired = new Vector3(robot.x + Offset.x, BaseY + (robot.y - BaseY) * VerticalFollow + Offset.y, robot.z + Offset.z);
            desired.y += BendY;
            if (!_init) { _target = desired; transform.position = desired; _normalPosition = desired; _init = true; }
            _target = desired;
        }

        public void Snap(Vector3 robot)
        {
            Follow(robot);
            _normalPosition = _target;
            _celebrating = false; _celebrationBlend = 0f; ResetInteraction();
            transform.position = _target;
        }

        void LateUpdate() { if (!ManualUpdate) Advance(Time.unscaledDeltaTime); }

        /// <summary>The capture runner advances this same production algorithm at its fixed frame interval.</summary>
        public void Advance(float dt)
        {
            if (!_init) return;
            dt = Mathf.Max(0f, dt);
            _interactionPosition = Vector3.Lerp(_interactionPosition, _interactionDesired, 1f - Mathf.Exp(-dt * 8f));
            _normalPosition = Vector3.Lerp(_normalPosition, _target, 1f - Mathf.Exp(-dt * Smooth));
            _celebrationBlend = Mathf.MoveTowards(_celebrationBlend, _celebrating ? 1f : 0f, dt / .6f);
            _interactionBlend = Mathf.MoveTowards(_interactionBlend, _interaction ? 1f : 0f, dt / (_interaction ? .7f : .9f));
            float joy = Mathf.SmoothStep(0f, 1f, _celebrationBlend);
            float station = Mathf.SmoothStep(0f, 1f, _interactionBlend);
            transform.position = Vector3.Lerp(Vector3.Lerp(_normalPosition, _celebrationTarget, joy), _interactionPosition, station);
            _bumpAge += dt;
            if (_bumpAge < .13f) transform.position += Vector3.up * (Mathf.Sin(_bumpAge / .13f * Mathf.PI * 2f) * .035f * (1f-_bumpAge/.13f));
        }
    }
}
