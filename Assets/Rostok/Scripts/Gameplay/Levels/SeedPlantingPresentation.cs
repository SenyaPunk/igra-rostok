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
            public Transform Root;public Vector3 Scale;public float Age=-1;public Quaternion Rotation;
            public Mesh Leaf;public Vector3[] Open,Closed,Working;
        }
        readonly List<Sprout> _sprouts=new List<Sprout>();
        Transform _target;Renderer _soil;GameObject _template;Color _soilColor;float _wet;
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
            var sprout=_sprouts[index];sprout.Age=0;sprout.Root.gameObject.SetActive(true);sprout.Root.localScale=sprout.Scale*.001f;LandedCount++;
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
                float p=Mathf.Clamp01(sprout.Age/.58f),grow=Mathf.SmoothStep(0,1,p);
                float settle=Mathf.Sin(p*Mathf.PI)*.10f;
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
        void Clear(){foreach(var sprout in _sprouts){if(sprout.Root)Destroy(sprout.Root.gameObject);if(sprout.Leaf)Destroy(sprout.Leaf);}_sprouts.Clear();}
        void OnDestroy()=>Clear();
    }
}
