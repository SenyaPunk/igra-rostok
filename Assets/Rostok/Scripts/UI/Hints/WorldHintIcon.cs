using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    public sealed class WorldHintIcon : MonoBehaviour
    {
        public static bool Suppressed;
        public Transform Target;
        public string Icon = HintIcons.Grip;
        public Vector3 Offset = Vector3.up * .6f;
        public float ReferenceDistance = 12, Size = 64;
        public bool Visible = true;
        VisualElement _icon;
        Label _arrow;
        UiRoot _ui;
        float _opacity;
        string _renderedIcon;
        void OnEnable() => TryAttach();
        void TryAttach()
        {
            _ui = FindFirstObjectByType<UiRoot>();
            if (!_ui) return;
            _renderedIcon=Icon; _icon = HintIcons.Create(Icon, Size); _icon.style.position = Position.Absolute; _icon.style.opacity = 0;
            _arrow=new Label("↓"){pickingMode=PickingMode.Ignore};_arrow.style.position=Position.Absolute;_arrow.style.left=Size*.3f;_arrow.style.top=-30;_arrow.style.fontSize=32;_arrow.style.color=new Color(.94f,.96f,.79f);_arrow.style.unityFontStyleAndWeight=FontStyle.Bold;_arrow.style.unityTextOutlineColor=new Color(.035f,.095f,.075f);_arrow.style.unityTextOutlineWidth=1.5f;_icon.Add(_arrow);
            _ui.Root.Add(_icon);
        }
        void LateUpdate()
        {
            if (_icon == null || _icon.panel == null) { _icon?.RemoveFromHierarchy(); TryAttach(); if (_icon == null) return; }
            if(_renderedIcon!=Icon) { _icon.RemoveFromHierarchy(); TryAttach(); }
            var camera = Camera.main;
            if (!camera || !Target || _ui.Root.panel == null) { _icon.style.opacity = 0; return; }
            bool blocked=Suppressed || HintOverlay.Active!=null;
            if(blocked){_opacity=0;_icon.style.opacity=0;return;}
            var world = Target.position + Offset;
            var screen = camera.WorldToScreenPoint(world);
            var panel = RuntimePanelUtils.CameraTransformWorldToPanel(_ui.Root.panel, world, camera);
            var safe = _ui.Safe.worldBound;
            bool onScreen = Visible && screen.z > 0;
            _arrow.text=panel.x<safe.xMin+Size?"←":panel.x>safe.xMax-Size?"→":"↓";
            // Keep an offscreen target at the edge instead of losing its marker.
            panel.x=Mathf.Clamp(panel.x,safe.xMin+Size,safe.xMax-Size);
            panel.y=Mathf.Clamp(panel.y,safe.yMin+Size,safe.yMax-Size);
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
