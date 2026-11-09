using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    public sealed class WorldHintIcon : MonoBehaviour
    {
        public Transform Target;
        public string Icon = HintIcons.Grip;
        public Vector3 Offset = Vector3.up * .6f;
        public float ReferenceDistance = 12, Size = 64;
        public bool Visible = true;
        VisualElement _icon;
        UiRoot _ui;
        float _opacity;
        void OnEnable() => TryAttach();
        void TryAttach()
        {
            _ui = FindFirstObjectByType<UiRoot>();
            if (!_ui) return;
            _icon = HintIcons.Create(Icon, Size); _icon.style.position = Position.Absolute; _icon.style.opacity = 0;
            _ui.Root.Add(_icon);
        }
        void LateUpdate()
        {
            if (_icon == null || _icon.panel == null) { _icon?.RemoveFromHierarchy(); TryAttach(); if (_icon == null) return; }
            var camera = Camera.main;
            if (!camera || !Target || _ui.Root.panel == null) { _icon.style.opacity = 0; return; }
            var world = Target.position + Offset;
            var screen = camera.WorldToScreenPoint(world);
            var panel = RuntimePanelUtils.CameraTransformWorldToPanel(_ui.Root.panel, world, camera);
            var safe = _ui.Safe.worldBound;
            bool onScreen = Visible && screen.z > 0 && safe.Contains(panel);
            _opacity = Mathf.MoveTowards(_opacity, onScreen ? 1 : 0, Time.unscaledDeltaTime / .2f);
            _icon.style.opacity = _opacity;
            float scale = Mathf.Clamp(ReferenceDistance / Mathf.Max(.01f, Vector3.Distance(camera.transform.position, world)), .65f, 1.4f);
            _icon.style.scale = new Scale(Vector3.one * scale);
            _icon.style.left = panel.x - _ui.Root.worldBound.xMin - Size / 2;
            _icon.style.top = panel.y - _ui.Root.worldBound.yMin - Size / 2;
        }
        void OnDisable() { _icon?.RemoveFromHierarchy(); _icon = null; _opacity = 0; }
    }
}
