using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    // Work against the retained imported meshes, including after static batching.
    public static class ArtFixtureGeometry
    {
        public static Renderer Named(Transform root, string suffix)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r.name.EndsWith(suffix, StringComparison.Ordinal)) return r;
            return null;
        }
        public static Bounds Bounds(Transform root)
        {
            bool first = true; var bounds = new Bounds();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            { if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds); }
            return bounds;
        }
        // Imported glTF handedness is irrelevant: the luminous body determines the front.
        public static Vector3 LampFront(Transform lamp)
        {
            var plate = Named(lamp, "_WallPlate");
            if (!plate) return lamp.forward;
            var front = Bounds(lamp).center - plate.bounds.center; front.y = 0;
            return front.normalized;
        }
        static Vector3 RearPoint(Transform lamp)
        {
            var plate = Named(lamp, "_WallPlate");
            var bounds = plate ? plate.bounds : Bounds(lamp);
            Vector3 front = LampFront(lamp);
            float radius = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(front.x), 0, Mathf.Abs(front.z)));
            return bounds.center - front * radius;
        }
        public static void AddLampLink(Transform lamp, GameObject hangingLamp)
        {
            var bracket=Named(lamp,"_Bracket");var cap=Named(lamp,"_Caps");
            var chain=Named(hangingLamp.transform,"_Chain");
            if(!bracket || !cap || !chain) throw new InvalidOperationException("Missing authored lantern bracket, cap or chain");
            var go=new GameObject("Латунные звенья между кронштейном и фонарём",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(lamp,false);
            go.GetComponent<MeshFilter>().sharedMesh=chain.GetComponent<MeshFilter>().sharedMesh;
            go.GetComponent<MeshRenderer>().sharedMaterials=chain.sharedMaterials;
            var bounds=Bounds(go.transform);
            float bottom=cap.bounds.max.y-.025f,top=bracket.bounds.min.y+.025f;
            // Keep the source link profile and its kit brass material.
            var scale=go.transform.localScale;scale.x*=.08f/bounds.size.x;scale.z*=.08f/bounds.size.z;scale.y*=(top-bottom)/bounds.size.y;
            go.transform.localScale=scale;bounds=Bounds(go.transform);
            go.transform.position+=new Vector3(cap.bounds.center.x-bounds.center.x,bottom-bounds.min.y,cap.bounds.center.z-bounds.center.z);
        }
        public static Transform MountLamp(Transform lamp, Transform support, Vector3 front)
        {
            if(TryMountLamp(lamp,support,front,out var saddle))return saddle;
            throw new InvalidOperationException("No vertical mounting surface for " + lamp.name);
        }
        // Runtime scenery may be statically batched or use a different assembly. A
        // missing readable face is a failed candidate, never a scene-loading error.
        public static bool TryMountLamp(Transform lamp, Transform support, Vector3 front, out Transform saddle)
        {
            saddle=null;if(!lamp||!support||!Named(lamp,"_WallPlate"))return false;
            var position=lamp.position;var rotation=lamp.rotation;
            front=front.normalized;
            lamp.rotation=Quaternion.FromToRotation(LampFront(lamp),front)*lamp.rotation;
            Vector3 rear=RearPoint(lamp);
            if(!Surface(support,rear+front*10f,-front,out float distance,out _))
            {lamp.SetPositionAndRotation(position,rotation);return false;}
            lamp.position+=front*(10f-distance+.065f);
            saddle=MakeSaddle(lamp,support,front);
            if(saddle)return true;
            lamp.SetPositionAndRotation(position,rotation);return false;
        }
        static Transform MakeSaddle(Transform lamp,Transform support,Vector3 front)
        {
            var plate=Named(lamp,"_WallPlate");var b=plate.bounds;
            var go=new GameObject("Седло настенного кронштейна",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(support,false);go.transform.position=RearPoint(lamp);go.transform.rotation=Quaternion.LookRotation(front);
            var vertices=new List<Vector3>();var triangles=new List<int>();
            Vector3 side=Vector3.Cross(Vector3.up,front).normalized;
            float width=Vector3.Dot(b.extents,new Vector3(Mathf.Abs(side.x),0,Mathf.Abs(side.z)))*.8f;
            const int columns=8,rows=4;int layerSize=(columns+1)*(rows+1);
            for(int layer=0;layer<2;layer++)for(int y=0;y<=rows;y++)for(int x=0;x<=columns;x++)
            {
                var point=go.transform.position+side*Mathf.Lerp(-width,width,x/(float)columns)+Vector3.up*Mathf.Lerp(-b.extents.y,b.extents.y,y/(float)rows);
                if(layer==0)
                {
                    if(!Surface(support,point+front*.2f,-front,out float d,out _))
                    {if(Application.isPlaying)UnityEngine.Object.Destroy(go);else UnityEngine.Object.DestroyImmediate(go);return null;}
                    point+=front*(.2f-d+.0015f);
                }
                vertices.Add(go.transform.InverseTransformPoint(point));
            }
            Action<int,int,int,int> quad=(a,c,d,e)=>{triangles.Add(a);triangles.Add(c);triangles.Add(d);triangles.Add(a);triangles.Add(d);triangles.Add(e);};
            for(int y=0;y<rows;y++)for(int x=0;x<columns;x++)
            {
                int a=y*(columns+1)+x,c=a+1,d=c+columns+1,e=a+columns+1;
                quad(a,e,d,c);quad(a+layerSize,c+layerSize,d+layerSize,e+layerSize);
            }
            for(int x=0;x<columns;x++)
            {int a=x,c=x+1;quad(a,c,c+layerSize,a+layerSize);a=rows*(columns+1)+x;c=a+1;quad(a,a+layerSize,c+layerSize,c);}
            for(int y=0;y<rows;y++)
            {int a=y*(columns+1),c=a+columns+1;quad(a,a+layerSize,c+layerSize,c);a+=columns;c+=columns;quad(a,c,c+layerSize,a+layerSize);}
            var mesh=new Mesh{name="Curved brass saddle fitted to column"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<MeshRenderer>().sharedMaterials=plate.sharedMaterials;
            go.GetComponent<MeshRenderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
        public static bool WallContact(Transform lamp, Transform support, out float gap)
        {
            Vector3 front = LampFront(lamp), rear = RearPoint(lamp);
            var plate = Named(lamp, "_WallPlate"); var bounds = plate ? plate.bounds : Bounds(lamp);
            Vector3 side = Vector3.Cross(Vector3.up, front).normalized;
            float halfWidth = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(side.x), 0, Mathf.Abs(side.z)));
            gap = float.PositiveInfinity;
            // Centre and four points inside the rear plate must touch the same vertical face.
            foreach (var offset in new[] { Vector3.zero, side * halfWidth * .65f, -side * halfWidth * .65f,
                Vector3.up * bounds.extents.y * .65f, -Vector3.up * bounds.extents.y * .65f })
            {
                var sample=rear+offset;
                if(!plate)
                {
                    if(!Surface(lamp,sample-front*.3f,front,out float backDistance,out _))return false;
                    sample+=front*(backDistance-.3f);
                }
                if (!Surface(support, sample + front * .12f, -front, out float d, out var normal, lamp)) return false;
                float g = d - .12f; gap = g;
                if (Mathf.Abs(g) > .021f || Mathf.Abs(normal.y) > .1f || Mathf.Abs(Vector3.Dot(normal, front)) < .5f) return false;
            }
            return true;
        }
        public static bool Surface(Transform root, Vector3 origin, Vector3 direction, out float distance, out Vector3 normal, Transform exclude = null)
        {
            distance = float.PositiveInfinity; normal = Vector3.zero;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if(exclude && (filter.transform==exclude || filter.transform.IsChildOf(exclude)))continue;
                var mesh = filter.sharedMesh; if (!mesh || !mesh.isReadable) continue;
                var vertices = mesh.vertices; var triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = filter.transform.TransformPoint(vertices[triangles[i]]);
                    var b = filter.transform.TransformPoint(vertices[triangles[i+1]]);
                    var c = filter.transform.TransformPoint(vertices[triangles[i+2]]);
                    var e1 = b-a; var e2 = c-a; var h = Vector3.Cross(direction,e2); float det = Vector3.Dot(e1,h);
                    if (Mathf.Abs(det) < .000001f) continue;
                    var s = origin-a; float u = Vector3.Dot(s,h)/det; if (u < -.00001f || u > 1.00001f) continue;
                    var q = Vector3.Cross(s,e1); float v = Vector3.Dot(direction,q)/det;
                    if (v < -.00001f || u+v > 1.00001f) continue;
                    float t = Vector3.Dot(e2,q)/det;
                    if (t < 0 || t >= distance) continue;
                    distance = t; normal = Vector3.Cross(e1,e2).normalized;
                }
            }
            return !float.IsPositiveInfinity(distance);
        }
        public static void SeatReceiver(Transform receiver, Transform pedestal)
        {
            receiver.rotation = Quaternion.Euler(0, receiver.eulerAngles.y, 0);
            var body = Named(receiver, "_Static_Body");
            var baseBounds = body ? body.bounds : Bounds(receiver);
            var top = Bounds(pedestal);
            receiver.position += new Vector3(top.center.x-baseBounds.center.x, top.max.y-baseBounds.min.y, top.center.z-baseBounds.center.z);
        }
    }
}
