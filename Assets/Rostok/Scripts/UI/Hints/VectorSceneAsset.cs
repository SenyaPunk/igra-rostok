using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    [CreateAssetMenu(menuName = "Росток/Векторная сцена")]
    public sealed class VectorSceneAsset : ScriptableObject
    {
        [Serializable] public struct Drawing { public string path; public VectorImage vector; public Texture2D raster; }
        [TextArea] public string json;
        public Drawing[] drawings = Array.Empty<Drawing>();
        public void Apply(VisualElement element, string path)
        {
            foreach (var drawing in drawings)
                if (drawing.path == path)
                {
                    if (drawing.vector) element.style.backgroundImage = new StyleBackground(drawing.vector);
                    else if (drawing.raster) element.style.backgroundImage = new StyleBackground(drawing.raster);
                    return;
                }
        }
    }

}
