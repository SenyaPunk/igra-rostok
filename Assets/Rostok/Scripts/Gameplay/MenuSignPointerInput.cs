using Rostok.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rostok.Gameplay
{
    /// <summary>Connects the authored SignMenu.Tap contract to imported board colliders.</summary>
    [RequireComponent(typeof(SignMenu))]
    public sealed class MenuSignPointerInput : MonoBehaviour
    {
        SignMenu _menu;
        void Awake() => _menu = GetComponent<SignMenu>();
        void Update()
        {
            Vector2 point;
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
                point = touch.primaryTouch.position.ReadValue();
            else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                point = Mouse.current.position.ReadValue();
            else return;
            // Pointer positions and 3D projection both use full-screen pixels; Safe is a 2D panel inset.
            // Reject the notch/gesture strip without shifting the world-space ray.
            if (!UiRoot.EffectiveSafeArea.Contains(point)) return;
            var camera = Camera.main;
            if (!camera || !Physics.Raycast(camera.ScreenPointToRay(point), out var hit, 80f)) return;
            var sign = hit.collider.GetComponentInParent<MenuSign>();
            if (!sign) return;
            int index = _menu.IndexOf(sign);
            if (index >= 0) _menu.Tap(index);
        }
    }
}
