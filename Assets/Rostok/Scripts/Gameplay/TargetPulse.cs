using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Quiet halo motion makes the height goal distinct from the corridor guide.</summary>
    public sealed class TargetPulse : MonoBehaviour
    {
        Renderer _renderer;
        MaterialPropertyBlock _properties;
        Vector3 _scale;
        Color _color;
        static readonly int ColorId = Shader.PropertyToID("_BaseColor");
        void Awake()
        {
            _scale = transform.localScale;
            var billboard = GetComponent<Billboard>();
            if (billboard) billboard.Pulse = 0f;
            _renderer = GetComponent<Renderer>();
            _properties = new MaterialPropertyBlock();
            _color = _renderer && _renderer.sharedMaterial.HasProperty(ColorId) ? _renderer.sharedMaterial.GetColor(ColorId) : Color.white;
        }
        void Update()
        {
            bool reduce = Runtime.RostokApp.Instance && Runtime.RostokApp.Instance.Settings.Accessibility.ReduceMotion;
            float pulse = reduce ? 0f : Mathf.Sin(Time.unscaledTime * 2.6f);
            transform.localScale = _scale * (1f + .045f * pulse);
            if (!_renderer) return;
            Color color = _color * (1.35f + .12f * pulse);
            color.a = Mathf.Min(1f, _color.a * 1.08f);
            _properties.SetColor(ColorId, color);
            _renderer.SetPropertyBlock(_properties);
        }
    }
}
