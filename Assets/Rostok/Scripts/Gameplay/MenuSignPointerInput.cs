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
            if(!camera)return;
            // Glass and furniture have colliders too. Pick the nearest board owned by this menu.
            MenuSign selected=null;float nearest=float.PositiveInfinity;
            foreach(var hit in Physics.RaycastAll(camera.ScreenPointToRay(point),80f)) {
                var sign=hit.collider.GetComponentInParent<MenuSign>();
                if(sign && _menu.IndexOf(sign)>=0 && hit.distance<nearest){selected=sign;nearest=hit.distance;}
            }
            if(selected)_menu.Tap(_menu.IndexOf(selected));
        }
    }
}
