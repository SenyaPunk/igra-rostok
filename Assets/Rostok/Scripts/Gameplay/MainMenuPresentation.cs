using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Menu-only framing and soft spectral edges; the HUD is rendered afterwards.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class MainMenuPresentation : MonoBehaviour
    {
        public const float CompositionShift = .05f;
        Camera _camera;
        Vector3 _home;
        bool _hasHome;
        CameraEdgeBlur _edges;
        public Material EdgeMaterial => _edges ? _edges.EdgeMaterial : null;

        void OnEnable()
        {
            _camera = GetComponent<Camera>();
            if (!_hasHome) { _home = transform.localPosition; _hasHome = true; }
            _edges = CameraEdgeBlur.Attach(_camera);
            RefreshFraming();
        }

        public void RefreshFraming()
        {
            if (!_camera || !_hasHome) return;
            transform.localPosition = _home;
            float depth = Mathf.Max(.1f, Vector3.Dot(Vector3.zero - transform.position, transform.forward));
            Vector3 shift = _camera.ViewportToWorldPoint(new Vector3(.5f + CompositionShift, .5f, depth))
                - _camera.ViewportToWorldPoint(new Vector3(.5f, .5f, depth));
            transform.position -= shift;
            if (_edges) _edges.RefreshParameters();
        }

        void LateUpdate() => RefreshFraming();
        void OnDisable() { if (_hasHome) transform.localPosition = _home; }
    }
}
