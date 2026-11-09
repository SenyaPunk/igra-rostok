using NUnit.Framework;
using Rostok.Gameplay.Levels;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class N3SpanTests
    {
        GameObject _root;
        [SetUp] public void Setup(){_root=new GameObject("long fixture test");}
        [TearDown] public void Cleanup(){Object.DestroyImmediate(_root);}
        Transform Cube(string name,Vector3 centre,Vector3 size)
        {var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(_root.transform);g.transform.position=centre;g.transform.localScale=size;return g.transform;}
        [Test] public void OneCentralPostDoesNotSupportBothBeamEnds()
        {
            Cube("13-beam-horizontal",new Vector3(0,2,0),new Vector3(6,.2f,.3f));
            Cube("post",new Vector3(0,1,0),new Vector3(.3f,2,.3f));
            Assert.That(ArtLongSpanAudit.Inspect(_root.transform)[0].passed,Is.False);
        }
        [Test] public void TwoGroundedPostsSupportBothEnds()
        {
            Cube("13-beam-horizontal",new Vector3(0,2,0),new Vector3(6,.2f,.3f));
            foreach(float x in new[]{-3f,3f})Cube("post",new Vector3(x,1,0),new Vector3(.3f,2,.3f));
            Assert.That(ArtLongSpanAudit.Inspect(_root.transform)[0].passed,Is.True);
        }
        [Test] public void LongPipeNeedsIntermediateClamps()
        {
            Cube("36-pipe-straight",new Vector3(0,2,0),new Vector3(8,.2f,.3f));
            foreach(float x in new[]{-4f,4f})Cube("post",new Vector3(x,1,0),new Vector3(.3f,2,.3f));
            Assert.That(ArtLongSpanAudit.Inspect(_root.transform)[0].passed,Is.False);
            foreach(float x in new[]{-2f,0f,2f})Cube("clamp",new Vector3(x,1,0),new Vector3(.3f,2,.3f));
            Assert.That(ArtLongSpanAudit.Inspect(_root.transform)[0].passed,Is.True);
        }
    }
}
