using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    public static class ArtLongSpanAudit
    {
        // Independent endpoint checks supplement the existing connection-to-floor graph.
        // A single support in the centre cannot certify two unconnected ends.
        public static List<LevelWorldView.ArtSupportResult> Inspect(Transform scene)
        {
            var results=new List<LevelWorldView.ArtSupportResult>();
            var renderers=scene.GetComponentsInChildren<MeshRenderer>(true);
            foreach(var t in scene.GetComponentsInChildren<Transform>(true))
            {
                string n=t.name;
                bool pipe=n=="36-pipe-straight",garland=n=="42-vine-garland",shelf=n.StartsWith("32-seed-shelf:",StringComparison.Ordinal);
                bool beam=n=="13-beam-horizontal"||n=="Несущая потолочная балка";
                if(!pipe&&!garland&&!shelf&&!beam)continue;
                var b=ArtFixtureGeometry.Bounds(t);bool alongX=b.size.x>=b.size.z;
                float length=alongX?b.size.x:b.size.z;if(length<1f)continue;
                var a=b.center;var z=b.center;
                if(alongX){a.x=b.min.x+.045f;z.x=b.max.x-.045f;}else{a.z=b.min.z+.045f;z.z=b.max.z-.045f;}
                a.y=z.y=garland?b.max.y:b.min.y;
                bool first=Contact(t,a,renderers,out string supportA),last=Contact(t,z,renderers,out string supportB);
                bool periodic=true;
                if(pipe||length>10f)
                {
                    float spacing=pipe?2.6f:8.1f;int intervals=Mathf.CeilToInt(length/spacing);
                    // Require supports along a long run, allowing up to half a bay's offset
                    // for structural beams; pipe clamps stay within a flange's width.
                    for(int i=1;i<intervals;i++)
                    {
                        var sample=Vector3.Lerp(a,z,i/(float)intervals);
                        bool found=Contact(t,sample,renderers,out _,pipe?.28f:4.1f);
                        periodic&=found;
                    }
                }
                results.Add(new LevelWorldView.ArtSupportResult{subject=n,rule="both endpoints supported; pipes have clamps within 2.6m",support=supportA+" / "+supportB,passed=first&&last&&periodic,minimum=b.min,maximum=b.max});
            }
            return results;
        }
        static bool Contact(Transform subject,Vector3 point,MeshRenderer[] parts,out string name,float horizontalTolerance=.28f)
        {
            name="none";
            foreach(var r in parts)
            {
                if(r.transform==subject||r.transform.IsChildOf(subject)||r.name.StartsWith("Оранжерея: секция",StringComparison.Ordinal))continue;
                if(!r.gameObject.activeInHierarchy)continue;
                var b=r.bounds;var closest=b.ClosestPoint(point);var delta=point-closest;
                if(Mathf.Abs(delta.y)>.28f||new Vector2(delta.x,delta.z).magnitude>horizontalTolerance)continue;
                if(b.size.y<.003f)continue;
                name=r.name;return true;
            }
            return false;
        }
    }
}
