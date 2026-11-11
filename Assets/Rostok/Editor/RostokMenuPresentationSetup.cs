using Rostok.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Rostok.Editor
{
    public static class RostokMenuPresentationSetup
    {
        [MenuItem("Rostok/Configure RGB Edge Blur")]
        public static void Configure()
        {
            foreach (string name in new[] { "RostokMobileRenderer", "RostokEconomyRenderer" })
            {
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Rostok/Art/Generated/" + name + ".asset");
                if (!renderer) continue;
                bool found = renderer.rendererFeatures.Exists(feature => feature is MenuEdgeRendererFeature);
                if (found) continue;
                var feature = ScriptableObject.CreateInstance<MenuEdgeRendererFeature>();
                feature.name = "Soft RGB edges";
                AssetDatabase.AddObjectToAsset(feature, renderer);
                renderer.rendererFeatures.Add(feature);
                renderer.SetDirty();
                EditorUtility.SetDirty(renderer);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
