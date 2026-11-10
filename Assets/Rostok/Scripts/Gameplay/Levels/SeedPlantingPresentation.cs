using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Individual landings in actual soil, using the kit's two-leaf seedling.</summary>
    public sealed class SeedPlantingPresentation : MonoBehaviour
    {
        sealed class Sprout
        {
            public Transform Root,Hole;public Vector3 Scale;public float Age=-1;public Quaternion Rotation;
            public Mesh Leaf;public Vector3[] Open,Closed,Working;
        }
        readonly List<Sprout> _sprouts=new List<Sprout>();
        Transform _target;Renderer _soil;GameObject _template;Color _soilColor;float _wet;ParticleSystem _dust;
        public Transform Target=>_target;
        public int LandedCount{get;private set;}
        public void Configure(Transform target,Renderer soil,GameObject template)
        {
            _target=target;_soil=soil;_template=template;
            if(soil&&soil.sharedMaterial)_soilColor=soil.sharedMaterial.color;
        }
        public void Begin(int count)
        {
            Clear();LandedCount=0;_wet=0;
            if(!_template||!_target)return;
            for(int i=0;i<count;i++)
            {
                var root=Instantiate(_template,transform).transform;root.name="Два листика посаженного семени "+(i+1);root.gameObject.SetActive(true);
                var b=ArtFixtureGeometry.Bounds(root);root.localScale*=.40f/Mathf.Max(.001f,b.size.y);b=ArtFixtureGeometry.Bounds(root);
                root.position+=Landing(i,count)-new Vector3(b.center.x,b.min.y,b.center.z);
                var sprout=new Sprout{Root=root,Scale=root.localScale,Rotation=root.localRotation};
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var renderer=filter.GetComponent<MeshRenderer>();if(renderer){renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;}
                    if(!filter.name.Contains("Foliage"))continue;
                    var mesh=Instantiate(filter.sharedMesh);filter.sharedMesh=mesh;mesh.MarkDynamic();
                    sprout.Leaf=mesh;sprout.Open=mesh.vertices;sprout.Closed=(Vector3[])sprout.Open.Clone();sprout.Working=new Vector3[sprout.Open.Length];
                    var bounds=mesh.bounds;
                    for(int v=0;v<sprout.Closed.Length;v++)
                    {
                        var point=sprout.Open[v];var delta=point-bounds.center;
                        sprout.Closed[v]=new Vector3(bounds.center.x+delta.x*.10f,point.y+new Vector2(delta.x,delta.z).magnitude*.65f,bounds.center.z+delta.z*.10f);
                    }
                }
                var hole=new GameObject("Лунка в земле",typeof(MeshFilter),typeof(MeshRenderer));hole.transform.SetParent(transform,false);hole.transform.position=Landing(i,count)+Vector3.up*.002f;
                var meshHole=new Mesh{name="Небольшая лунка"};var verts=new Vector3[17];var triangles=new int[48];
                for(int v=0;v<16;v++){float a=v*Mathf.PI/8;verts[v+1]=new Vector3(Mathf.Cos(a)*.045f,0,Mathf.Sin(a)*.045f);triangles[v*3]=0;triangles[v*3+1]=(v+1)%16+1;triangles[v*3+2]=v+1;}
                meshHole.vertices=verts;meshHole.triangles=triangles;meshHole.RecalculateNormals();hole.GetComponent<MeshFilter>().sharedMesh=meshHole;
                var hr=hole.GetComponent<MeshRenderer>();hr.sharedMaterial=_soil?_soil.sharedMaterial:null;hr.shadowCastingMode=ShadowCastingMode.Off;
                var hb=new MaterialPropertyBlock();var hc=_soilColor*.5f;hb.SetColor("_BaseColor",hc);hb.SetColor("baseColorFactor",hc);hb.SetColor("_BaseColorFactor",hc);hr.SetPropertyBlock(hb);sprout.Hole=hole.transform;
                root.gameObject.SetActive(false);_sprouts.Add(sprout);
            }
        }
        public Vector3 Landing(int index,int count)
        {
            float a=index*2.399963f,r=count<=1?0:Mathf.Sqrt((index+.35f)/count);
            // The tutorial tub and room receiver have different soil sizes. Keep every
            // root inside the actual earth surface, including a full ten-seed delivery.
            var extent=_soil?_soil.bounds.extents:new Vector3(.28f,0,.20f);
            float rx=Mathf.Min(.31f,extent.x*.78f),rz=Mathf.Min(.20f,extent.z*.78f);
            return (_target?_target.position:transform.position)+new Vector3(Mathf.Cos(a)*r*rx,.012f,Mathf.Sin(a)*r*rz);
        }
        public void Land(int index)
        {
            if(index<0||index>=_sprouts.Count||_sprouts[index].Age>=0)return;
            var sprout=_sprouts[index];sprout.Age=0;Dust(sprout.Root.position);sprout.Root.gameObject.SetActive(true);sprout.Root.localScale=sprout.Scale*.001f;LandedCount++;
        }
        public void Advance(float dt)
        {
            _wet=Mathf.MoveTowards(_wet,_sprouts.Count>0?LandedCount/(float)_sprouts.Count:0,dt*2);
            if(_soil)
            {
                var block=new MaterialPropertyBlock();var color=Color.Lerp(_soilColor,_soilColor*.69f,_wet);
                block.SetColor("_BaseColor",color);block.SetColor("_BaseColorFactor",color);block.SetColor("baseColorFactor",color);_soil.SetPropertyBlock(block);
            }
            foreach(var sprout in _sprouts)
            {
                if(sprout.Age<0||!sprout.Root)continue;sprout.Age+=dt;
                if(sprout.Hole)sprout.Hole.localScale=Vector3.one*(1-Mathf.SmoothStep(0,1,Mathf.Clamp01(sprout.Age/.22f)));
                float p=Mathf.Clamp01((sprout.Age-.16f)/.64f),grow=Mathf.SmoothStep(0,1,p);
                float settle=Mathf.Sin(p*Mathf.PI)*.025f;
                sprout.Root.localScale=sprout.Scale*Mathf.Max(.001f,grow+settle);
                sprout.Root.localRotation=sprout.Rotation*Quaternion.Euler(0,0,Mathf.Sin(sprout.Age*5.2f)*Mathf.Exp(-sprout.Age*1.2f)*3f);
                if(sprout.Leaf&&p<1)
                {
                    float unfold=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.84f,p));
                    for(int v=0;v<sprout.Working.Length;v++)sprout.Working[v]=Vector3.Lerp(sprout.Closed[v],sprout.Open[v],unfold);
                    sprout.Leaf.vertices=sprout.Working;sprout.Leaf.RecalculateNormals();sprout.Leaf.RecalculateBounds();
                }
                else if(sprout.Leaf&&sprout.Working!=null){sprout.Leaf.vertices=sprout.Open;sprout.Leaf.RecalculateNormals();sprout.Leaf.RecalculateBounds();sprout.Working=null;}
            }
        }
        void Dust(Vector3 point)
        {
            if(!GardenAtmosphere.EffectsEnabled)return;
            if(!_dust)
            {
                var go=new GameObject("Земля мягко закрывает лунку");go.transform.SetParent(transform,false);_dust=go.AddComponent<ParticleSystem>();
                var main=_dust.main;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;main.startSpeed=0;main.maxParticles=24;
                var emission=_dust.emission;emission.enabled=false;var shape=_dust.shape;shape.enabled=false;
                var r=_dust.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=Resources.Load<Material>("Atmosphere/GardenParticles");r.shadowCastingMode=ShadowCastingMode.Off;_dust.Play();
            }
            for(int i=0;i<5;i++)_dust.Emit(new ParticleSystem.EmitParams{position=point+Random.insideUnitSphere*.025f,velocity=new Vector3(Random.Range(-.035f,.035f),Random.Range(.025f,.07f),Random.Range(-.025f,.025f)),startSize=.055f,startLifetime=.32f,startColor=new Color(.38f,.28f,.15f,.23f)},1);
        }
        void Clear(){foreach(var sprout in _sprouts){if(sprout.Hole){Destroy(sprout.Hole.GetComponent<MeshFilter>().sharedMesh);Destroy(sprout.Hole.gameObject);}if(sprout.Root)Destroy(sprout.Root.gameObject);if(sprout.Leaf)Destroy(sprout.Leaf);}_sprouts.Clear();}
        void OnDestroy()=>Clear();
    }
}
