using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Боковая камера 2.5D: плавно следует за роботом по горизонтали, держит его в левой трети кадра.</summary>
    public sealed class FollowCamera : MonoBehaviour
    {
        public Vector3 Offset = new Vector3(2.6f, 0.4f, -9f);
        public float Smooth = 3.5f;
        public float VerticalFollow = 0.35f;
        public float BaseY = 2.4f;
        Vector3 _target;
        bool _init, _celebrating;
        float _celebrationBlend;
        Vector3 _normalPosition, _celebrationTarget;

        /// <summary>Ease to a shared robot/flower composition in .6s, then ease back.</summary>
        public void SetCelebration(bool active, Vector3 robot, Vector3 receiver)
        {
            if (active && !_celebrating)
            {
                _celebrationTarget = new Vector3((robot.x + receiver.x) * .5f,
                    (robot.y + receiver.y) * .5f + .5f, robot.z + Offset.z * .75f);
            }
            _celebrating = active;
        }

        public void Follow(Vector3 robot)
        {
            var desired = new Vector3(robot.x + Offset.x, BaseY + (robot.y - BaseY) * VerticalFollow + Offset.y, robot.z + Offset.z);
            if (!_init) { _target = desired; transform.position = desired; _normalPosition = desired; _init = true; }
            _target = desired;
        }

        /// <summary>Place a staged camera without carrying smoothing from the previous position.</summary>
        public void Snap(Vector3 robot)
        {
            Follow(robot);
            _normalPosition = _target;
            _celebrating = false;
            _celebrationBlend = 0f;
            transform.position = _target;
        }

        void LateUpdate()
        {
            if (!_init) return;
            _normalPosition = Vector3.Lerp(_normalPosition, _target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * Smooth));
            _celebrationBlend = Mathf.MoveTowards(_celebrationBlend, _celebrating ? 1f : 0f, Time.unscaledDeltaTime / .6f);
            float ease = _celebrationBlend * _celebrationBlend * (3f - 2f * _celebrationBlend);
            transform.position = Vector3.Lerp(_normalPosition, _celebrationTarget, ease);
        }
    }
}
