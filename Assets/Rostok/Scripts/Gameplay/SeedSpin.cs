using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Семя на маршруте: медленно вращается и покачивается, мягко пульсирует.</summary>
    public sealed class SeedSpin : MonoBehaviour
    {
        public float DegreesPerSecond = 45f;
        public float BobAmplitude = 0.08f;
        Vector3 _base; float _phase;

        void Start() { _base = transform.position; _phase = Random.value * 6.28f; }

        void Update()
        {
            transform.Rotate(Vector3.up, DegreesPerSecond * Time.deltaTime, Space.World);
            transform.position = _base + Vector3.up * Mathf.Sin(Time.time * 1.8f + _phase) * BobAmplitude;
        }
    }
}
