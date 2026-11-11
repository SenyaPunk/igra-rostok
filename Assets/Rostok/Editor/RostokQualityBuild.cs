using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Rostok.Editor
{
    /// <summary>Repeatable quality setup; the authored High pipeline stays unchanged.</summary>
    public static class RostokQualityBuild
    {
        const string Root = "Assets/Rostok/Art/Generated/";

        [MenuItem("Rostok/Configure Graphics Quality")]
        public static void Configure()
        {
            var high = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Root + "RostokMobilePipeline.asset");
            var highRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Root + "RostokMobileRenderer.asset");
            if (!high || !highRenderer) throw new InvalidOperationException("Authored High URP assets are missing.");
            var renderer = Copy(highRenderer, "RostokEconomyRenderer");
            var economy = Object.Instantiate(high);
            economy.name = "RostokEconomyPipeline";
            economy.renderScale = .72f;
            economy.msaaSampleCount = 1;
            economy.shadowDistance = 16f;
            economy.shadowCascadeCount = 1;
            economy.mainLightShadowmapResolution = 512;
            economy.maxAdditionalLightsCount = 1;
            // Preserve HDR/ACES/color grading. Bloom is disabled by the runtime Volume policy.
            var serialized = new SerializedObject(economy);
            serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            serialized.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.PerVertex;
            serialized.FindProperty("m_SoftShadowsSupported").boolValue = false;
            serialized.FindProperty("m_EnableLODCrossFade").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            economy = Save(economy, Root + "RostokEconomyPipeline.asset");
            RostokMenuPresentationSetup.Configure();
            GraphicsSettings.defaultRenderPipeline = high;
            int selected = QualitySettings.GetQualityLevel();
            if (QualitySettings.names.Length != 2 || QualitySettings.names[0] != "High" || QualitySettings.names[1] != "Economy")
                throw new InvalidOperationException("Expected High/Economy QualitySettings; restore the committed quality asset.");
            for (int i = 0; i < 2; i++)
            {
                bool low = i == 1;
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = low ? economy : high;
                QualitySettings.vSyncCount = 0;
                QualitySettings.antiAliasing = low ? 0 : 4;
                QualitySettings.pixelLightCount = low ? 1 : 2;
                QualitySettings.shadows = low ? UnityEngine.ShadowQuality.HardOnly : UnityEngine.ShadowQuality.All;
                QualitySettings.shadowResolution = low ? UnityEngine.ShadowResolution.Low : UnityEngine.ShadowResolution.Medium;
                // Built-in fallback: 0 means a single shadow map; URP uses shadowCascadeCount = 1.
                QualitySettings.shadowCascades = low ? 0 : 2;
                QualitySettings.shadowDistance = low ? 16f : 25f;
                QualitySettings.lodBias = low ? .5f : .7f;
                QualitySettings.enableLODCrossFade = !low;
            }
            QualitySettings.SetQualityLevel(Mathf.Clamp(selected, 0, 1), false);
            PlayerSettings.enableFrameTimingStats = true;
            AssetDatabase.SaveAssets();
            Debug.Log("ROSTOK_QUALITY: High=authored URP/MSAA4/scale1; Economy=separate renderer/scale.72/MSAA1/hard512/1cascade/LOD.5.");
        }

        static T Copy<T>(T source, string name) where T : Object
        {
            var asset = Object.Instantiate(source);
            asset.name = name;
            return Save(asset, Root + name + ".asset");
        }

        static T Save<T>(T asset, string path) where T : Object
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!old) { AssetDatabase.CreateAsset(asset, path); return asset; }
            EditorUtility.CopySerialized(asset, old);
            Object.DestroyImmediate(asset);
            EditorUtility.SetDirty(old);
            return old;
        }
    }
}
