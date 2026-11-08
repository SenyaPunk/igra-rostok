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
        bool _init;

        public void Follow(Vector3 robot)
        {
            var desired = new Vector3(robot.x + Offset.x, BaseY + (robot.y - BaseY) * VerticalFollow + Offset.y, robot.z + Offset.z);
            if (!_init) { _target = desired; transform.position = desired; _init = true; }
            _target = desired;
        }

        void LateUpdate()
        {
            if (!_init) return;
            transform.position = Vector3.Lerp(transform.position, _target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * Smooth));
        }
    }
}
