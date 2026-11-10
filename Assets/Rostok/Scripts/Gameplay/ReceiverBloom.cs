using System.Collections.Generic;
using UnityEngine;
using Rostok.Gameplay.Levels;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Приёмник семян (23-seed-receiver): лепестки PIVOT_Receiver_Petal_1..4 закрыты, при доставке раскрываются
    /// до 62° (ось из catalog.json, axis_blender = Y), из центра вырастает лилия, вспыхивают искры.
    /// </summary>
    public sealed class ReceiverBloom : MonoBehaviour
    {
        [Tooltip("Ось раскрытия лепестков в локальных координатах шарнира в Unity (Blender Y → проверить по кадру).")]
        public Vector3 PetalAxis = Vector3.forward;
        public float OpenDeg = 62f;
        public float StartOpenFraction = 0.15f;
        public Transform Flower;
        public ParticleSystem Sparks;
        public float OpenSeconds = 0.8f;
        public float GrowSeconds = 1.2f;

        readonly List<Transform> _petals = new List<Transform>();
        readonly List<Quaternion> _closed = new List<Quaternion>();
        SeedPlantingPresentation _planting;
        public Transform SoilTarget=>_planting?_planting.Target:null;
        float _t = -1f;
        Vector3 _flowerScale = Vector3.one;

        void Awake()
        {
            if(BuildSoilReceiver())return;
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("PIVOT_Receiver_Petal")) { _petals.Add(t); _closed.Add(t.localRotation * Quaternion.AngleAxis(-OpenDeg, PetalAxis)); }
            if (Flower) { _flowerScale = Flower.localScale; Flower.localScale = Vector3.zero; }
            SetOpen(StartOpenFraction);
        }

        void SetOpen(float f)
        {
            for (int i = 0; i < _petals.Count; i++) _petals[i].localRotation = _closed[i] * Quaternion.AngleAxis(OpenDeg * f, PetalAxis);
        }

        /// <summary>Вызывается контроллером уровня по SendMessage("Bloom").</summary>
        public void Bloom()
        {
            if(_planting)
            {
                // M5's older visual coroutine has already instantiated its seed proxies
                // before Bloom. Reuse their actual count and hide only those old meshes;
                // their coroutine and the Core success event continue unchanged.
                int count=0;
                foreach(var item in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    if(item.name!="Доставь семя в приёмник"&&item.name!="Семя в приёмник")continue;count++;
                    foreach(var renderer in item.GetComponentsInChildren<Renderer>())renderer.enabled=false;
                }
                var tutorial=FindFirstObjectByType<TutorialController>();if(tutorial)tutorial.BeginSeedPlanting(_planting.Target,count>0?count:-1);
                return;
            }
            _t = 0f;
            if (Sparks) Sparks.Play();
        }

        bool BuildSoilReceiver()
        {
            var source=Resources.Load<GameObject>("PlantingReceiver");var seedling=Resources.Load<GameObject>("PlantingSeedling");
            var stand=GetComponent<ReceiverPedestalSupport>();if(!source||!seedling||!stand||!stand.ReceiverModel)return false;
            var legacy=stand.ReceiverModel;var body=ArtFixtureGeometry.Named(legacy,"_Static_Body");if(!body)return false;
            var seat=body.bounds;
            foreach(var renderer in legacy.GetComponentsInChildren<MeshRenderer>(true)){renderer.enabled=false;if(renderer.name.EndsWith("_Static_Body"))renderer.name+="_Legacy";}
            if(Flower)Flower.gameObject.SetActive(false);if(Sparks)Sparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var pot=Instantiate(source,legacy);pot.name="Кадка с землёй для посадки семян";
            var bounds=ArtFixtureGeometry.Bounds(pot.transform);pot.transform.localScale*=.52f/Mathf.Max(.001f,bounds.size.y);bounds=ArtFixtureGeometry.Bounds(pot.transform);
            pot.transform.position+=new Vector3(seat.center.x-bounds.center.x,seat.min.y-bounds.min.y,seat.center.z-bounds.center.z);
            Renderer soil=null;
            foreach(var renderer in pot.GetComponentsInChildren<MeshRenderer>())
            {if(renderer.name.Contains("Container"))renderer.name="Кадка_Static_Body";if(renderer.name.Contains("Soil"))soil=renderer;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;}
            Transform target=null;
            foreach(var part in legacy.GetComponentsInChildren<Transform>(true))if(part.name.StartsWith("SOCKET_SeedTarget")){target=part;break;}
            if(!target)target=new GameObject("SOCKET_SeedTarget").transform;
            target.SetParent(pot.transform,true);var sb=soil?soil.bounds:ArtFixtureGeometry.Bounds(pot.transform);target.position=new Vector3(sb.center.x,sb.max.y+.015f,sb.center.z);
            _planting=gameObject.AddComponent<SeedPlantingPresentation>();_planting.Configure(target,soil,seedling);stand.Refresh();return true;
        }
        void Update()
        {
            if(_planting)return;
            if (_t < 0f) { SetOpen(StartOpenFraction + Mathf.Sin(Time.time * 1.4f) * 0.03f); return; }
            _t += Time.deltaTime;
            float open = Mathf.Clamp01(_t / OpenSeconds);
            SetOpen(Mathf.Lerp(StartOpenFraction, 1f, 1f - Mathf.Pow(1f - open, 3f)));
            if (Flower)
            {
                float g = Mathf.Clamp01((_t - OpenSeconds * 0.5f) / GrowSeconds);
                // Пружинный «перелёт» в конце роста.
                float s = g <= 0f ? 0f : 1f + Mathf.Sin(g * Mathf.PI * 1.5f) * (1f - g) * 0.35f;
                s *= Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, g * 1.6f));
                Flower.localScale = _flowerScale * s;
            }
        }
    }
}
