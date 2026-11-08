using System.Collections.Generic;
using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Приёмник семян (23-seed-receiver): лепестки PIVOT_Receiver_Petal_1..4 закрыты, при доставке раскрываются
    /// до 62° (ось из catalog.json, axis_blender = Y), из центра вырастает лилия, вспыхивают искры.
    /// </summary>
    public sealed class ReceiverBloom : MonoBehaviour
    {
        [Tooltip("Ось раскрытия лепестков в локальных координатах шарнира в Unity (Blender Y → проверить по кадру).")]
        public Vector3 PetalAxis = Vector3.forward;
        public float OpenDeg = 62f;
        public float StartOpenFraction = 0.15f;
        public Transform Flower;
        public ParticleSystem Sparks;
        public float OpenSeconds = 0.8f;
        public float GrowSeconds = 1.2f;

        readonly List<Transform> _petals = new List<Transform>();
        readonly List<Quaternion> _closed = new List<Quaternion>();
        float _t = -1f;
        Vector3 _flowerScale = Vector3.one;

        void Awake()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("PIVOT_Receiver_Petal")) { _petals.Add(t); _closed.Add(t.localRotation * Quaternion.AngleAxis(-OpenDeg, PetalAxis)); }
            if (Flower) { _flowerScale = Flower.localScale; Flower.localScale = Vector3.zero; }
            SetOpen(StartOpenFraction);
        }

        void SetOpen(float f)
        {
            for (int i = 0; i < _petals.Count; i++) _petals[i].localRotation = _closed[i] * Quaternion.AngleAxis(OpenDeg * f, PetalAxis);
        }

        /// <summary>Вызывается контроллером уровня по SendMessage("Bloom").</summary>
        public void Bloom()
        {
            _t = 0f;
            if (Sparks) Sparks.Play();
        }

        void Update()
        {
            if (_t < 0f) { SetOpen(StartOpenFraction + Mathf.Sin(Time.time * 1.4f) * 0.03f); return; }
            _t += Time.deltaTime;
            float open = Mathf.Clamp01(_t / OpenSeconds);
            SetOpen(Mathf.Lerp(StartOpenFraction, 1f, 1f - Mathf.Pow(1f - open, 3f)));
            if (Flower)
            {
                float g = Mathf.Clamp01((_t - OpenSeconds * 0.5f) / GrowSeconds);
                // Пружинный «перелёт» в конце роста.
                float s = g <= 0f ? 0f : 1f + Mathf.Sin(g * Mathf.PI * 1.5f) * (1f - g) * 0.35f;
                s *= Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, g * 1.6f));
                Flower.localScale = _flowerScale * s;
            }
        }
    }
}
