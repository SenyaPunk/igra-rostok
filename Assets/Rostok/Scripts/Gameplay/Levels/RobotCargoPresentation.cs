using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Presentation only: authored service hatch and seed mesh, driven by success events.</summary>
    public sealed class RobotCargoPresentation : MonoBehaviour
    {
        RobotRig _rig;Camera _camera;GameObject _seedPrefab;Transform _hatch,_bezel,_cargo,_icon,_indicator,_liner;
        Vector3 _cargoScale,_iconScale,_from;Transform _destination;
        float _age=-1,_water=-1,_shake=-1;bool _delivery,_celebrated,_golden;int _stored;
        public const float PickupSeconds=.86f, DeliverySeconds=2.8f;
        SeedPlantingPresentation _planting;
        Vector3 _pocketLocal,_pocketOutward;
        Vector3 PocketNormal=>_rig.Body.TransformDirection(_pocketOutward).normalized;
        public float ActionAge=>_age;
        public Transform HatchSurface=>_hatch;
        public Vector3 HatchOutward=>PocketNormal;
        public float HatchRetraction=>_hatch?Vector3.Dot(_pocketLocal-_hatch.localPosition,_pocketOutward):0;
        readonly List<Transform> _delivered=new List<Transform>();Label _counter;
        public bool Busy=>_age>=0;
        public void Configure(RobotRig rig,GameObject seed,Camera camera)
        {
            _rig=rig;_seedPrefab=seed;_camera=camera;ClearFlying();_age=-1;_stored=0;
            if(_hatch)return;
            var filters=rig.GetComponentsInChildren<MeshFilter>();
            foreach(var f in filters)
            {
                if(f.name=="RST_Rear_service_hatch")_hatch=HullPanel(f,"Люк накопителя");
                else if(f.name=="RST_Rear_hatch_bezel")_bezel=HullPanel(f,"Латунная рамка накопителя");
                else if(f.name=="RST_Rear_hatch_latch")f.GetComponent<Renderer>().enabled=false;
            }
            if(_bezel)Tint(_bezel.GetComponent<Renderer>(),new Color(.68f,.42f,.12f),Color.black);
            if(_hatch)
            {
                _pocketLocal=_hatch.localPosition;
                // The authored rear hatch already matches the curved shell. Use its
                // native surface, rather than flattening a rotated duplicate onto it.
                _pocketOutward=new Vector3(_pocketLocal.x,0,_pocketLocal.z).normalized;
                if(_pocketOutward.sqrMagnitude<.1f)_pocketOutward=Vector3.back;
                var liner=new GameObject("Тёмный вход накопителя",typeof(MeshFilter),typeof(MeshRenderer));_liner=liner.transform;
                _liner.SetParent(rig.Body,false);liner.GetComponent<MeshFilter>().sharedMesh=_hatch.GetComponent<MeshFilter>().sharedMesh;
                liner.GetComponent<MeshRenderer>().sharedMaterials=_hatch.GetComponent<MeshRenderer>().sharedMaterials;
                _liner.localPosition=_pocketLocal-_pocketOutward*.008f;_liner.localScale=Vector3.one*.98f;Tint(liner.GetComponent<MeshRenderer>(),new Color(.12f,.20f,.18f),Color.black);
            }
        }
        static void Tint(Renderer renderer,Color color,Color emission)
        {
            var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetColor("_BaseColorFactor",color);block.SetColor("baseColorFactor",color);
            block.SetColor("_EmissionColor",emission);block.SetColor("_EmissiveFactor",emission);block.SetColor("emissiveFactor",emission);renderer.SetPropertyBlock(block);renderer.shadowCastingMode=ShadowCastingMode.Off;
        }
        Transform HullPanel(MeshFilter source,string title)
        {
            var go=new GameObject(title,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(_rig.Body,false);
            var mesh=new Mesh{name=title+": исходная кривизна корпуса"};
            mesh.CombineMeshes(new[]{new CombineInstance{mesh=source.sharedMesh,transform=_rig.Body.worldToLocalMatrix*source.transform.localToWorldMatrix}},true,true);
            var centre=mesh.bounds.center;var vertices=mesh.vertices;
            for(int i=0;i<vertices.Length;i++)vertices[i]-=centre;
            mesh.vertices=vertices;mesh.RecalculateBounds();go.GetComponent<MeshFilter>().sharedMesh=mesh;go.transform.localPosition=centre;
            var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterials=source.GetComponent<MeshRenderer>().sharedMaterials;renderer.shadowCastingMode=ShadowCastingMode.Off;
            source.GetComponent<Renderer>().enabled=false;return go.transform;
        }
        Vector3 PickupHand
        {
            get
            {
                float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.34f,_age));
                var above=_from+Vector3.up*((_golden?.45f:.28f)*lift);
                float carry=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.34f,.68f,_age));
                return Vector3.Lerp(above,Pocket+Vector3.down*.015f,carry);
            }
        }
        public void Aim()
        {
            if(_age<0)return;
            if(_delivery)
            {
                // The cargo hatch is on the robot's rear. During planting the body moves
                // ahead of each hole so the hatch can stay over it; aiming at that hole
                // would therefore turn the robot's back toward the camera. Keep its face
                // aligned with the flight direction while the hatch handles the delivery.
                _rig.SetStationFacing(_rig.transform.position + _rig.Forward.normalized, true, _rig.transform.position);
                _rig.SetArmTarget(Pocket+Vector3.right*.28f,.35f);_rig.SetGripForce(0);return;
            }
            _rig.SetArmTarget(PickupHand,1f);
            _rig.SetGripForce(1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,.77f,_age)));
        }
        Vector3 Pocket=>_rig.Body.TransformPoint(_pocketLocal);

        Vector3? DeliveryAimTarget()
        {
            if(!_delivery||!_destination)return null;
            if(_planting&&_delivered.Count>0)
            {
                float interval=1.35f/Mathf.Max(1,_delivered.Count-1);
                int index=Mathf.Clamp(Mathf.FloorToInt((_age-.32f)/interval),0,_delivered.Count-1);
                return _planting.Landing(index,_delivered.Count);
            }
            return _destination.position;
        }

        public void Collect(Vector3 from,bool golden=false)
        {
            if(!_rig||!_seedPrefab)return;ClearFlying();_golden=golden;_delivery=false;_celebrated=false;_age=0;_from=from;_stored++;
            _cargo=Instantiate(_seedPrefab).transform;_cargo.name="Семя: клешня поднимает и кладёт в люк";FitSeed(_cargo,golden?.34f:.24f);_cargoScale=_cargo.localScale;_cargo.position=from;
            foreach(var renderer in _cargo.GetComponentsInChildren<Renderer>())Tint(renderer,new Color(1,.73f,.26f),golden?new Color(1.6f,.8f,.08f):new Color(.28f,.14f,.015f));
            if(!_indicator)
            {
                _indicator=Instantiate(_seedPrefab,transform).transform;_indicator.name="Тёплый огонёк: семя внутри";FitSeed(_indicator,.055f);
                foreach(var renderer in _indicator.GetComponentsInChildren<Renderer>())Tint(renderer,new Color(1,.75f,.25f),new Color(.5f,.3f,.06f));
            }
            FindCounter();
        }
        public void Deliver(Transform target,int count)
        {
            if(!_seedPrefab||!target)return;ClearFlying();_delivery=true;_destination=target;_age=0;
            _planting=target.GetComponentInParent<SeedPlantingPresentation>();_planting?.Begin(Mathf.Clamp(count,0,10));
            _rig.SetDeliveryHover(target.position+Vector3.up*1.05f+Vector3.left*.12f);
            for(int i=0;i<Mathf.Clamp(count,0,10);i++){var seed=Instantiate(_seedPrefab).transform;FitSeed(seed,.19f);foreach(var renderer in seed.GetComponentsInChildren<Renderer>())Tint(renderer,new Color(1,.73f,.26f),new Color(.12f,.06f,.01f));seed.gameObject.SetActive(false);_delivered.Add(seed);}
            _stored=0;
        }
        public void WaterSip(){_water=0;}
        public void ShakeDry(){_shake=0;}
        public void Advance(float dt)
        {
            if(!_rig||!_camera)return;
            _planting?.Advance(dt);
            float open=0;
            if(_age>=0)
            {
                _age+=dt;float duration=_delivery?DeliverySeconds:PickupSeconds;float t=Mathf.Clamp01(_age/duration);
                open=_delivery?Mathf.SmoothStep(0,1,Mathf.Clamp01(_age/.3f))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.3f,2.75f,_age))):Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.34f,_age))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.70f,PickupSeconds,_age)));
                if(!_delivery&&_cargo)
                {
                    float reach=Mathf.SmoothStep(0,1,Mathf.Clamp01(_age/.18f));
                    Vector3 hand=_rig.GripPoint?_rig.GripPoint.position:PickupHand;
                    float enter=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.59f,.72f,_age));
                    _cargo.position=Vector3.Lerp(Vector3.Lerp(_from,hand,reach),Pocket,enter);
                    if(_golden)_cargo.rotation=Quaternion.Euler(0,_age*240f,Mathf.Sin(_age*4f)*20f);
                    float shrink=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.64f,.74f,_age));
                    _cargo.localScale=Vector3.Scale(_cargoScale,new Vector3(1-shrink*.92f,1+Mathf.Sin(shrink*Mathf.PI)*.25f-shrink*.92f,1-shrink*.92f));
                    if(_age>.74f){Destroy(_cargo.gameObject);_cargo=null;StartIcon();}
                }
                if(!_delivery&&!_celebrated&&_age>.79f){_celebrated=true;_rig.Celebrate(false);}

                if(_delivery&&_destination)
                {
                    float interval=1.35f/Mathf.Max(1,_delivered.Count-1),fallSeconds=Mathf.Min(.46f,interval*.8f);
                    int next=Mathf.Clamp(Mathf.FloorToInt((_age-.32f)/interval),0,Mathf.Max(0,_delivered.Count-1));
                    var hole=_planting?_planting.Landing(next,_delivered.Count):_destination.position;
                    var offset=Pocket-_rig.transform.position;
                    _rig.SetDeliveryHover(hole+Vector3.up*.82f-offset);
                    for(int i=0;i<_delivered.Count;i++)
                    {
                        var seed=_delivered[i];if(!seed)continue;
                        float start=.32f+i*interval;
                        float p=Mathf.Clamp01((_age-start)/fallSeconds);seed.gameObject.SetActive(_age>=start&&p<1);
                        var landing=_planting?_planting.Landing(i,_delivered.Count):_destination.position;
                        float fall=p*p;
                        // Fall vertically through the bottom hatch. The robot moves gently over each hole.
                        var mouth=landing+Vector3.up*Mathf.Max(.35f,Pocket.y-landing.y);
                        seed.position=Vector3.Lerp(mouth,landing,fall);
                        seed.rotation=Quaternion.Euler(p*22,i*137.5f,p*8);
                        if(p>=.93f)_planting?.Land(i);

                    }
                }
                float pulse=_delivery?Mathf.Sin(t*Mathf.PI):Mathf.Sin(Mathf.PI*Mathf.Clamp01((_age-.55f)/.28f));if(_rig.Body)_rig.Body.localScale=Vector3.Scale(_rig.Body.localScale,new Vector3(1+pulse*.07f,1-pulse*.06f,1+pulse*.04f));
                if(t>=1){_age=-1;_rig.SetArmTarget(null,0);if(_delivery){_rig.SetDeliveryHover(null);_rig.Celebrate(false);}foreach(var seed in _delivered)if(seed)Destroy(seed.gameObject);_delivered.Clear();}
            }
            if(_icon)
            {
                float t=Mathf.Clamp01((_age+.01f-.74f)/.12f); // HUD flight finishes with the same short action.
                if(_age<0)t=1;
                var target=CounterViewport();_icon.position=_camera.ViewportToWorldPoint(Vector3.Lerp(_camera.WorldToViewportPoint(Pocket),new Vector3(target.x,target.y,_camera.WorldToViewportPoint(Pocket).z),t));_icon.localScale=_iconScale*Mathf.Lerp(1,.25f,t);
                if(_counter!=null)_counter.style.scale=new Scale(Vector3.one*(1+Mathf.Sin(t*Mathf.PI)*.16f));
                if(t>=1){Destroy(_icon.gameObject);_icon=null;if(_counter!=null)_counter.style.scale=new Scale(Vector3.one);}
            }
            // Translation stays entirely behind the closed curved surface. There is
            // no outward hinge sweep through the pods, visor or robot silhouette.
            if(_hatch){_hatch.gameObject.SetActive(true);_hatch.localPosition=_pocketLocal-_pocketOutward*(open*.10f);_hatch.localRotation=Quaternion.identity;}
            if(_bezel)_bezel.gameObject.SetActive(true);
            if(_liner){_liner.gameObject.SetActive(_age>=0&&open>.02f);_liner.localPosition=_pocketLocal-_pocketOutward*.008f;}

            if(_indicator){_indicator.gameObject.SetActive(_stored>0&&(_age<0||_age>.74f));_indicator.position=Pocket+PocketNormal*.008f+Vector3.up*.025f;}
            if(_water>=0){_water+=dt;float p=Mathf.Sin(Mathf.PI*Mathf.Clamp01(_water/.45f));if(_rig.Body)_rig.Body.rotation=Quaternion.AngleAxis(p*7,_camera.transform.right)*_rig.Body.rotation;if(_water>.45f)_water=-1;}
            if(_shake>=0){_shake+=dt;float p=Mathf.Sin(_shake*24)*Mathf.Sin(Mathf.PI*Mathf.Clamp01(_shake/.5f))*3;if(_rig.Body)_rig.Body.rotation=Quaternion.AngleAxis(p,_camera.transform.forward)*_rig.Body.rotation;if(_shake>.5f)_shake=-1;}
        }
        static void FitSeed(Transform seed,float height)
        {
            foreach(var light in seed.GetComponentsInChildren<Light>(true))light.enabled=false;
            foreach(var spin in seed.GetComponentsInChildren<SeedSpin>(true))spin.enabled=false;
            bool found=false;Bounds b=default;
            foreach(var renderer in seed.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(renderer.name.IndexOf("halo",System.StringComparison.OrdinalIgnoreCase)>=0){renderer.enabled=false;continue;}
                if(!found){b=renderer.bounds;found=true;}else b.Encapsulate(renderer.bounds);
            }
            seed.localScale*=height/Mathf.Max(.001f,b.size.y);
        }
        void StartIcon(){if(!_seedPrefab)return;_icon=Instantiate(_seedPrefab).transform;FitSeed(_icon,.08f);_iconScale=_icon.localScale;}
        void FindCounter(){foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))foreach(var l in doc.rootVisualElement.Query<Label>().ToList())if(l.text!=null&&l.text.StartsWith("Семена ")){_counter=l;return;}}
        Vector2 CounterViewport(){if(_counter==null||_counter.panel==null)return new Vector2(.88f,.96f);var b=_counter.worldBound;var root=_counter.panel.visualTree.worldBound;return new Vector2(b.center.x/root.width,1-b.center.y/root.height);}
        void ClearFlying(){if(_rig)_rig.SetDeliveryHover(null);if(_cargo)Destroy(_cargo.gameObject);if(_icon)Destroy(_icon.gameObject);foreach(var s in _delivered)if(s)Destroy(s.gameObject);_delivered.Clear();}
        void OnDestroy(){ClearFlying();if(_hatch)Destroy(_hatch.GetComponent<MeshFilter>().sharedMesh);if(_bezel)Destroy(_bezel.GetComponent<MeshFilter>().sharedMesh);}
    }
}
