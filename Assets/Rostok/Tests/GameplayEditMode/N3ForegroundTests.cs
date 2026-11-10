using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Gameplay.Levels;
using UnityEngine;
namespace Rostok.Tests
{
    public sealed class N3ForegroundTests
    {
        [Test] public void SilhouettesCannotEnterCentralGameplayArea()
        {
            var tiles=new List<Rect>();ForegroundFraming.BuildTiles(new Rect(0,0,1,1),new List<Rect>(),tiles,new List<Rect>());
            Assert.That(tiles.Count,Is.EqualTo(4));
            foreach(var t in tiles)Assert.That(t.Overlaps(new Rect(.18001f,.25001f,.63998f,.49998f)),Is.False);
            ForegroundFraming.BuildTiles(new Rect(0,0,1,1),new List<Rect>(),tiles,new List<Rect>(),true);
            foreach(var t in tiles)Assert.That(t.xMax<=ForegroundFraming.SideLimit+.00001f||t.xMin>=1-ForegroundFraming.SideLimit-.00001f,Is.True);
        }
        [Test] public void MovedMechanicAndHudAreExcludedFromEveryTile()
        {
            var blockers=new List<Rect>{new Rect(.01f,.01f,.08f,.14f),new Rect(.4f,0,.2f,.1f),new Rect(.88f,.2f,.12f,.65f)};
            var tiles=new List<Rect>();var scratch=new List<Rect>();
            for(int frame=0;frame<80;frame++)
            {
                blockers[1]=new Rect((frame+.37f)/83.71f,0,.083719f,.137812f);
                ForegroundFraming.BuildTiles(new Rect(0,0,1,1),blockers,tiles,scratch);
                foreach(var t in tiles)foreach(var b in blockers)Assert.That(t.Overlaps(b),Is.False);
            }
        }
        [Test] public void FullScreenIntroSuppressesAllForegroundGeometry()
        {
            var tiles=new List<Rect>();ForegroundFraming.BuildTiles(new Rect(-.1f,-.1f,1.2f,1.2f),new[]{new Rect(0,0,1,1)},tiles,new List<Rect>());
            Assert.That(tiles,Is.Empty);
        }
        [Test] public void ProtectionProjectsActualMovedBounds()
        {
            var go=new GameObject("foreground projection test");var camera=go.AddComponent<Camera>();camera.transform.position=new Vector3(0,0,-10);camera.aspect=2.22f;
            try
            {
                Assert.That(ForegroundFraming.ProjectBounds(camera,new Bounds(Vector3.zero,Vector3.one),out var first),Is.True);
                Assert.That(ForegroundFraming.ProjectBounds(camera,new Bounds(Vector3.right*2,Vector3.one),out var moved),Is.True);
                Assert.That(moved.xMin,Is.GreaterThan(first.xMin));
                Assert.That(ForegroundFraming.ProjectBounds(camera,new Bounds(Vector3.back*20,Vector3.one),out _),Is.False);
            }
            finally{Object.DestroyImmediate(go);}
        }
    }
}
