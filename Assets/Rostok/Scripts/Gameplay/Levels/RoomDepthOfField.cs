using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Far-only Gaussian focus, measured from the current gameplay plane.</summary>
    [DefaultExecutionOrder(950)]
    public sealed class RoomDepthOfField : MonoBehaviour
    {
        public bool Suppressed;
        public float StartDistance { get; private set; }
        public float EndDistance { get; private set; }
        public bool Active { get; private set; }
        Camera _camera; Transform _plane; Volume _volume; VolumeProfile _owned;
        public void Configure(Camera camera,Transform plane)
        {
            _camera=camera;_plane=plane;
            _volume=gameObject.AddComponent<Volume>();_volume.isGlobal=true;_volume.priority=30;
            _owned=ScriptableObject.CreateInstance<VolumeProfile>();_owned.name="Дальний Gaussian, игровой план резкий";
            _owned.Add<DepthOfField>(true);_volume.sharedProfile=_owned;
            camera.GetUniversalAdditionalCameraData().requiresDepthTexture=true;
            Refresh();
        }
        void LateUpdate()=>Refresh();
        public void Refresh()
        {
            if(!_camera||!_volume)return;
            var profile=_volume.profile;
            if(!profile.TryGet<DepthOfField>(out var dof))dof=profile.Add<DepthOfField>(true);
            var app=RostokApp.Instance;
            Active=!Suppressed&&app&&app.Graphics.ActiveQuality==GraphicsQualityLevel.High;
            float depth=Mathf.Max(.1f,Vector3.Dot(_plane.position-_camera.transform.position,_camera.transform.forward));
            // Furniture at z<=4 stays fully sharp. Only rear glass/arches and the garden soften.
            StartDistance=depth+4.35f;EndDistance=depth+10.5f;
            dof.mode.Override(Active?DepthOfFieldMode.Gaussian:DepthOfFieldMode.Off);
            dof.gaussianStart.Override(StartDistance);dof.gaussianEnd.Override(EndDistance);
            dof.gaussianMaxRadius.Override(1f);dof.highQualitySampling.Override(false);
        }
        void OnDisable(){if(_volume)_volume.enabled=false;}
        void OnEnable(){if(_volume)_volume.enabled=true;}
        void OnDestroy(){if(_owned){foreach(var c in _owned.components)if(c)Destroy(c);Destroy(_owned);}}
    }
}
