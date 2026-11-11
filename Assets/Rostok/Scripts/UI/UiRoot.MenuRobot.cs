using Rostok.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    public sealed partial class UiRoot
    {
        RobotRig _menuRobot;
        object _menuChoiceOwner;

        public static bool IsMenuChoiceVisible(VisualElement element)
        {
            if (element == null || element.panel == null || !(element.worldBound.width > 0f && element.worldBound.height > 0f)) return false;
            for (var current = element; current != null; current = current.parent)
                if (current.resolvedStyle.display == DisplayStyle.None || current.resolvedStyle.visibility == Visibility.Hidden) return false;
            return true;
        }

        /// <summary>Point toward the nearest edge of a notebook row, without stretching through the page.</summary>
        public bool PresentRobotChoice(object owner, VisualElement element, float hold, bool changed = false, bool confirmed = false)
        {
            if (!IsMenuChoiceVisible(element)) { ClearRobotChoice(owner); return false; }
            if (!_menuRobot) _menuRobot = FindFirstObjectByType<RobotRig>();
            var camera = Camera.main;
            if (!_menuRobot || !camera || Root == null) return false;
            var root = Root.worldBound;
            if (!(root.width > 0f && root.height > 0f)) return false;
            float depth = Vector3.Dot(_menuRobot.transform.position - camera.transform.position, camera.transform.forward);
            if (depth <= camera.nearClipPlane) return false;
            if (_menuChoiceOwner != null && !ReferenceEquals(owner, _menuChoiceOwner)) _menuRobot.ClearMenuChoice();
            _menuChoiceOwner = owner;
            var bounds = element.worldBound;
            var screen = camera.WorldToScreenPoint(_menuRobot.transform.position);
            float x = Mathf.Clamp(root.x + screen.x / Screen.width * root.width, bounds.xMin, bounds.xMax);
            var pixel = new Vector3((x - root.x) / root.width * Screen.width,
                (1f - (bounds.center.y - root.y) / root.height) * Screen.height, depth);
            Vector3 target = camera.ScreenToWorldPoint(pixel);
            float radius = .8f * Mathf.Max(.5f, _menuRobot.transform.lossyScale.x);
            target = _menuRobot.transform.position + Vector3.ClampMagnitude(target - _menuRobot.transform.position, radius);
            _menuRobot.PresentMenuChoice(target, hold, changed, confirmed);
            return true;
        }

        public void ClearRobotChoice(object owner = null)
        {
            if (owner != null && !ReferenceEquals(owner, _menuChoiceOwner)) return;
            if (_menuRobot) _menuRobot.ClearMenuChoice();
            _menuChoiceOwner = null;
        }
    }
}
