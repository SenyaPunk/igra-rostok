using System.Collections.Generic;
using UnityEngine;
namespace Rostok.Gameplay.Levels
{
    /// <summary>Samples the actual imported stone opening in the common shutter plane.</summary>
    static class GateAperture
    {
        public static float[] Measure(Transform root,Transform portal,float height)
        {
            var widths=new float[160];
            if(!portal)return widths;
            var triangles=new List<Vector3>();
            foreach(var filter in portal.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=filter.sharedMesh;if(!mesh||!mesh.isReadable)continue;
                var vertices=mesh.vertices;
                foreach(int i in mesh.triangles)triangles.Add(root.InverseTransformPoint(filter.transform.TransformPoint(vertices[i])));
            }
            for(int row=0;row<widths.Length;row++)
            {
                var origin=new Vector3(0,height*row/(widths.Length-1),0);float radius=1.675f;
                for(int side=-1;side<=1;side+=2)
                {
                    var direction=Vector3.forward*side;
                    for(int i=0;i<triangles.Count;i+=3)
                    {
                        var e1=triangles[i+1]-triangles[i];var e2=triangles[i+2]-triangles[i];var h=Vector3.Cross(direction,e2);float determinant=Vector3.Dot(e1,h);
                        if(Mathf.Abs(determinant)<.000001f)continue;
                        float inverse=1/determinant;var s=origin-triangles[i];float u=inverse*Vector3.Dot(s,h);if(u<0||u>1)continue;
                        var q=Vector3.Cross(s,e1);float v=inverse*Vector3.Dot(direction,q);if(v<0||u+v>1)continue;
                        float distance=inverse*Vector3.Dot(e2,q);if(distance>=0)radius=Mathf.Min(radius,distance);
                    }
                }
                widths[row]=Mathf.Max(0,radius*2-.10f);
            }
            return widths;
        }
        public static float Width(float[] widths,float height,float lower,float upper)
        {
            float width=3.35f;
            for(int i=0;i<=4;i++)
            {
                int row=Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(lower,upper,i/4f)/height*(widths.Length-1)),0,widths.Length-1);
                width=Mathf.Min(width,widths[row]);
            }
            return width;
        }
    }
}
