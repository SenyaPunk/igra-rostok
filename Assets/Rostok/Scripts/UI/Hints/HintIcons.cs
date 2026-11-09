using Rostok.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    public static class HintIcons
    {
        public const string Grip = "grip", GateBand = "gate_band", Water = "water";
        [System.Obsolete("Hooks were replaced by seed grip")] public const string Hook = "hook";
        [System.Obsolete("Gusts were removed from the first room")] public const string Gust = "gust";
        public const string Channel1 = "ch1", Channel2 = "ch2", Hold = "hold";
        public static VisualElement Create(string icon, float size = 64)
        {
            var element = new VisualElement { name = "hint-icon-" + icon, pickingMode = PickingMode.Ignore };
            element.style.width = size; element.style.height = size; element.style.flexShrink = 0;
            Resources.Load<VectorSceneAsset>("Hints/Icons")?.Apply(element, icon);
            return element;
        }
    }

}
