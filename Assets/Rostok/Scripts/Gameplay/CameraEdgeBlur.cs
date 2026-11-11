using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Shared soft RGB edges for menu, tutorial and room cameras. Never changes framing.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraEdgeBlur : MonoBehaviour
    {
        Camera _camera;
        Material _material;
        public Material EdgeMaterial => _material;

        public static CameraEdgeBlur Attach(Camera camera)
        {
            if (!camera) return null;
            var effect = camera.GetComponent<CameraEdgeBlur>();
            if (!effect) effect = camera.gameObject.AddComponent<CameraEdgeBlur>();
            effect.RefreshParameters();
            return effect;
        }

        void OnEnable() => RefreshParameters();
        void LateUpdate() => RefreshParameters();

        public void RefreshParameters()
        {
            if (!_camera) _camera = GetComponent<Camera>();
            if (!_material)
            {
                var shader = Resources.Load<Shader>("MenuEdgeBlur");
                if (shader) _material = new Material(shader) { name = "Camera / soft RGB edges", hideFlags = HideFlags.HideAndDontSave };
            }
            if (!_material || !_camera) return;
            _material.SetVector("_MenuEdgeParams", new Vector4(8f, 3.5f, .72f, 1f));
            _material.SetVector("_MenuEdgePixelSize", new Vector4(1f / Mathf.Max(1, _camera.pixelWidth),
                1f / Mathf.Max(1, _camera.pixelHeight), _camera.aspect, 0f));
        }

        void OnDestroy() { if (_material) Destroy(_material); }
    }
}
