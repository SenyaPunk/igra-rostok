using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Всегда повёрнут к камере; лёгкая пульсация масштаба (кольцо цели, точки маршрута).</summary>
    public sealed class Billboard : MonoBehaviour
    {
        public float Pulse = 0.06f;
        public float PulseSpeed = 2.4f;
        Vector3 _scale; Camera _cam;

        void Start() { _scale = transform.localScale; _cam = Camera.main; }

        void LateUpdate()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam) transform.rotation = Quaternion.LookRotation(transform.position - _cam.transform.position, Vector3.up);
            if (Pulse > 0f) transform.localScale = _scale * (1f + Mathf.Sin(Time.time * PulseSpeed) * Pulse);
        }
    }
}
