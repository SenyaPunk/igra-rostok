using UnityEngine;
using UnityEngine.Rendering.Universal;
namespace Rostok.Gameplay
{
    /// <summary>Cheap unlit sprites after room post processing, before screen-space UI.</summary>
    [DefaultExecutionOrder(1200)]
    public sealed class DecorationOverlay : MonoBehaviour
    {
        public const int Layer=30;
        Camera _base,_overlay;
        public static void Attach(Camera camera)
        {
            if(!camera.GetComponent<DecorationOverlay>())camera.gameObject.AddComponent<DecorationOverlay>();
        }
        void Awake()
        {
            _base=GetComponent<Camera>();
            var go=new GameObject("PNG и частицы: после DOF, перед UI",typeof(Camera));go.transform.SetParent(transform,false);_overlay=go.GetComponent<Camera>();
            _overlay.CopyFrom(_base);_overlay.cullingMask=1<<Layer;_overlay.clearFlags=CameraClearFlags.Depth;
            var data=_overlay.GetUniversalAdditionalCameraData();data.renderType=CameraRenderType.Overlay;data.renderPostProcessing=false;data.renderShadows=false;data.volumeLayerMask=0;
            _base.cullingMask&=~(1<<Layer);_base.GetUniversalAdditionalCameraData().cameraStack.Add(_overlay);
        }
        void LateUpdate()
        {
            if(!_base||!_overlay)return;
            _overlay.fieldOfView=_base.fieldOfView;_overlay.orthographic=_base.orthographic;_overlay.orthographicSize=_base.orthographicSize;
            _overlay.nearClipPlane=_base.nearClipPlane;_overlay.farClipPlane=_base.farClipPlane;_overlay.rect=_base.rect;_overlay.projectionMatrix=_base.projectionMatrix;
        }
        void OnDestroy(){if(_base&&_overlay)_base.GetUniversalAdditionalCameraData().cameraStack.Remove(_overlay);if(_overlay)Destroy(_overlay.gameObject);}
    }
}
