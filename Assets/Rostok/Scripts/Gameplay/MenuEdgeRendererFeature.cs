using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Rostok.Gameplay
{
    /// <summary>URP's RenderGraph-compatible fullscreen pass shared by every game camera.</summary>
    public sealed class MenuEdgeRendererFeature : FullScreenPassRendererFeature
    {
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (camera.cameraType != CameraType.Game || !camera.TryGetComponent<CameraEdgeBlur>(out var effect)
                || !effect.isActiveAndEnabled) return;
            effect.RefreshParameters();
            if (!effect.EdgeMaterial) return;
            passMaterial = effect.EdgeMaterial;
            injectionPoint = InjectionPoint.AfterRenderingPostProcessing;
            fetchColorBuffer = true;
            requirements = ScriptableRenderPassInput.None;
            base.AddRenderPasses(renderer, ref renderingData);
        }
    }
}
