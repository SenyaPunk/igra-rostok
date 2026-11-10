using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Gameplay.Levels;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class N3GateTransitTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject _fixture,_robot;
        LevelWorldView _world;
        LevelSpec _spec;

        [SetUp]
        public void SetUp()
        {
            _fixture=new GameObject("N3 actual gate transit fixture");
            _world=_fixture.AddComponent<LevelWorldView>();
            _spec=LevelCatalog.Create("water-channels");
            Set("_spec",_spec);Set("_origin",Vector3.zero);
            var mechanics=new GameObject("mechanics").transform;mechanics.SetParent(_fixture.transform,false);Set("_mechanics",mechanics);
            Invoke("MakeMaterials");
            string[] ids={"19-stone-portal","25-gate-emitter"};
            _world.EnvironmentModelIds=ids;_world.EnvironmentModels=new GameObject[ids.Length];
            for(int i=0;i<ids.Length;i++)
            {
                _world.EnvironmentModels[i]=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Art/Models/Environment/"+ids[i]+".glb");
                Assert.That(_world.EnvironmentModels[i],Is.Not.Null,ids[i]);
            }
            var robotPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab");
            Assert.That(robotPrefab,Is.Not.Null);
            _robot=Object.Instantiate(robotPrefab,_fixture.transform);_robot.transform.localScale=Vector3.one*.7f;
        }
        [TearDown]
        public void TearDown()
        {
            var meshes=(List<Mesh>)typeof(LevelWorldView).GetField("_ownedMeshes",Private).GetValue(_world);
            foreach(var mesh in meshes)if(mesh)Object.DestroyImmediate(mesh);meshes.Clear();
            var materials=(List<Material>)typeof(LevelWorldView).GetField("_ownedMaterials",Private).GetValue(_world);
            foreach(var material in materials)if(material)Object.DestroyImmediate(material);materials.Clear();
            if(_fixture)Object.DestroyImmediate(_fixture);
        }

        [TestCase(2.4f,1.4f)]
        [TestCase(3.9f,1.4f)]
        [TestCase(5.4f,1.4f)]
        public void RetractedGateClearsActualRobotBoundsAcrossFullLegalFlightBand(float y,float halfHeight)
        {
            Invoke("MakeGate",10f,y,halfHeight);
            _world.ArtPreviewGate(0,1f,true,1f);
            Assert.That(_world.GateVisualPassable(0),Is.True);
            var gate=_world.GateAssemblyRoot(0);
            float legalOffset=halfHeight-FlightModel.RobotRadius;
            foreach(float height in new[]{y-legalOffset,y,y+legalOffset})
                for(int i=0;i<=12;i++)
                {
                    float x=10f+Mathf.Lerp(-1.35f,1.35f,i/12f);
                    _robot.transform.position=new Vector3(x,height,0);
                    Bounds robotBounds=EnabledBounds(_robot.transform);
                    robotBounds.Expand(.06f); // Clearance includes a 3cm margin on all sides.
                    Assert.That(FirstIntersection(gate,robotBounds),Is.Null,"Robot intersects gate at "+_robot.transform.position);
                }
        }

        [Test]
        public void ClosedGatePhysicallyCoversCentrelineAndOpenGateRetractsEverySectionIntoCassette()
        {
            Invoke("MakeGate",10f,3.9f,1.4f);
            _robot.transform.position=_world.GatePassCenter(0);
            Bounds robot=EnabledBounds(_robot.transform);
            Assert.That(FirstIntersection(_world.GateAssemblyRoot(0),robot),Is.Not.Null,"Closed shutter must occupy the passage.");
            _world.ArtPreviewGate(0,1f,true,1f);
            Assert.That(FirstIntersection(_world.GateAssemblyRoot(0),robot),Is.Null);
            var moving=_world.GateAssemblyRoot(0).Find("Секционная подъемная створка");
            Assert.That(moving,Is.Not.Null);
            foreach(Transform slat in moving)Assert.That(slat.gameObject.activeSelf,Is.False,"Section remains exposed after full retraction.");
        }

        [TestCase(2.4f)]
        [TestCase(3.9f)]
        [TestCase(5.4f)]
        public void ShutterStaysInPortalPlaneWithoutIntersectingStoneAtAnyLift(float y)
        {
            Invoke("MakeGate",10f,y,1.4f);
            var gate=_world.GateAssemblyRoot(0);
            var portal=gate.Find("Портал: плоскость YZ, проход вдоль X");
            var shutter=gate.Find("Секционная подъемная створка");
            Assert.That(shutter.localPosition.x,Is.EqualTo(portal.localPosition.x).Within(.001f),"Shutter must run in the portal grooves.");
            foreach(float progress in new[]{0f,.6f,.75f,.9f,1f})
            {
                _world.ArtPreviewGate(0,progress,progress>=1f,1f);
                foreach(var renderer in shutter.GetComponentsInChildren<MeshRenderer>())
                {
                    var bounds=renderer.bounds;
                    Assert.That(FirstIntersection(portal,bounds),Is.Null,renderer.name+" intersects the stone at progress="+progress);
                }
            }
        }

        [Test]
        public void GateHasTraversalAlongXAndReadableConsoleHandleOutsideRobotDepth()
        {
            Invoke("MakeGate",10f,3.9f,1.4f);
            var frame=_world.GateAssemblyRoot(0).Find("Портал: плоскость YZ, проход вдоль X");
            Assert.That(Mathf.Abs(Vector3.Dot(frame.forward,Vector3.right)),Is.GreaterThan(.999f));
            var center=_world.GatePassCenter(0);var dock=_world.GateDockPoint(0);var handle=_world.GateHandleTarget(0);
            Assert.That(center.x,Is.EqualTo(10f).Within(.001f));Assert.That(center.z,Is.Zero.Within(.001f));
            Assert.That(dock.x,Is.LessThan(center.x-.8f));Assert.That(dock.y,Is.EqualTo(center.y).Within(.001f));
            Assert.That(handle.position.z,Is.LessThan(-.4f));
            Assert.That(Vector3.Distance(handle.position,dock),Is.LessThan(.65f),"Claw must be able to reach the actual handle.");
            _world.ArtPreviewGate(0,1f,true,1f);
            Assert.That(handle.position.z,Is.LessThan(-.95f),"The reachable handle must retract outside the shell before transit.");
            Assert.That(_world.GateVisualPassable(0),Is.True);
        }

        [TestCase(2.4f)]
        [TestCase(3.9f)]
        [TestCase(5.4f)]
        public void GateConsoleSitsBelowActualRobotShellWhileHandleRemainsReachable(float y)
        {
            Invoke("MakeGate",10f,y,1.4f);
            var dock=_world.GateDockPoint(0);_robot.transform.position=dock;
            var robot=EnabledBounds(_robot.transform);
            var console=_world.GateAssemblyRoot(0).Find("Пульт шлюза перед порталом");
            var body=console.Find("Мятный корпус прибора").GetComponent<Renderer>();
            Assert.That(body.bounds.max.y,Is.LessThan(robot.min.y-.035f),"The foreground instrument must leave the entire shell visible.");
            Assert.That(Vector3.Distance(_world.GateHandleTarget(0).position,dock),Is.LessThan(.65f));
            Assert.That(_world.GateHandleTarget(0).position.y,Is.LessThan(dock.y-.2f));
        }

        [Test]
        public void GateCentreAndHandleStayInViewAcrossTransitInspectionCameras()
        {
            Invoke("MakeGate",10f,3.9f,1.4f);
            var cameraObject=new GameObject("inspection camera");cameraObject.transform.SetParent(_fixture.transform,false);
            var camera=cameraObject.AddComponent<Camera>();camera.fieldOfView=42f;camera.aspect=20f/9f;
            var centre=_world.GatePassCenter(0);
            foreach(float angle in new[]{-4.8f,0f,4.8f})
            {
                camera.transform.position=centre+new Vector3(angle,1f,-11.2f);camera.transform.LookAt(centre);
                foreach(float offset in new[]{-.65f,0f,.65f})
                {
                    _robot.transform.position=centre+Vector3.right*offset;
                    var robotPoint=camera.WorldToViewportPoint(EnabledBounds(_robot.transform).center);
                    var handlePoint=camera.WorldToViewportPoint(_world.GateHandleTarget(0).position);
                    Assert.That(robotPoint.z,Is.GreaterThan(camera.nearClipPlane));Assert.That(robotPoint.x,Is.InRange(.1f,.9f));Assert.That(robotPoint.y,Is.InRange(.1f,.9f));
                    Assert.That(handlePoint.z,Is.GreaterThan(camera.nearClipPlane));Assert.That(handlePoint.x,Is.InRange(.1f,.9f));Assert.That(handlePoint.y,Is.InRange(.1f,.9f));
                }
            }
        }

        [Test]
        public void ValidHoldRaisesShutterSmoothlyBeforeCoreReleasesFlight()
        {
            Invoke("MakeGate",10f,3.9f,1.4f);
            _world.ArtPreviewGate(0,.4f,false,.1f);Assert.That(_world.GateVisualOpenFraction(0),Is.Zero);
            _world.ArtPreviewGate(0,.8f,false,.1f);
            Assert.That(_world.GateVisualOpenFraction(0),Is.GreaterThan(0).And.LessThan(1));
            for(int i=0;i<30;i++)_world.ArtPreviewGate(0,1f,true,1f/60f);
            Assert.That(_world.GateVisualPassable(0),Is.True);
        }

        [Test]
        public void RoundedMintPanelHasFlatCapNormalsAndFiniteBeveledRim()
        {
            var palette=(Material[])typeof(LevelWorldView).GetField("_modelPalette",Private).GetValue(_world);
            var panel=(GameObject)Invoke("ArtGateRoundedBox","test enamel lamella",_fixture.transform,Vector3.zero,new Vector3(.15f,.5f,3.35f),.045f,palette[1]);
            var mesh=panel.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var normals=mesh.normals;var indices=mesh.triangles;
            int flatFaceTriangles=0;
            for(int i=0;i<indices.Length;i+=3)
            {
                int a=indices[i],b=indices[i+1],c=indices[i+2];
                Assert.That(float.IsNaN(normals[a].x)||float.IsNaN(normals[a].y)||float.IsNaN(normals[a].z),Is.False);
                bool back=Mathf.Abs(normals[a].x+1f)<.0001f&&Mathf.Abs(normals[b].x+1f)<.0001f&&Mathf.Abs(normals[c].x+1f)<.0001f;
                bool front=Mathf.Abs(normals[a].x-1f)<.0001f&&Mathf.Abs(normals[b].x-1f)<.0001f&&Mathf.Abs(normals[c].x-1f)<.0001f;
                if(!back&&!front)continue;
                Assert.That(Mathf.Abs(vertices[a].x-vertices[b].x),Is.LessThan(.0001f));
                Assert.That(Mathf.Abs(vertices[a].x-vertices[c].x),Is.LessThan(.0001f));
                Assert.That(Vector3.Dot(Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]).normalized,normals[a]),Is.GreaterThan(.99f));
                flatFaceTriangles++;
            }
            Assert.That(flatFaceTriangles,Is.GreaterThan(30),"Both broad panel faces need independent constant normals.");
        }

        static Bounds EnabledBounds(Transform root)
        {
            var bounds=new Bounds();bool any=false;
            foreach(var renderer in root.GetComponentsInChildren<Renderer>())
                if(renderer.enabled&&renderer.gameObject.activeInHierarchy&&!(renderer is LineRenderer)&&!(renderer is ParticleSystemRenderer))
                {if(!any){bounds=renderer.bounds;any=true;}else bounds.Encapsulate(renderer.bounds);}
            Assert.That(any,Is.True,"Actual robot prefab has no visible geometry.");return bounds;
        }
        static string FirstIntersection(Transform root,Bounds box)
        {
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var renderer=filter.GetComponent<Renderer>();
                if(!renderer||!renderer.enabled||!renderer.gameObject.activeInHierarchy||!renderer.bounds.Intersects(box))continue;
                var mesh=filter.sharedMesh;if(!mesh)continue;
                Assert.That(mesh.isReadable,Is.True,filter.name);
                var vertices=mesh.vertices;var triangles=mesh.triangles;var matrix=filter.transform.localToWorldMatrix;
                for(int i=0;i<triangles.Length;i+=3)
                    if(TriangleIntersectsBox(matrix.MultiplyPoint3x4(vertices[triangles[i]]),matrix.MultiplyPoint3x4(vertices[triangles[i+1]]),matrix.MultiplyPoint3x4(vertices[triangles[i+2]]),box))return filter.name;
            }
            return null;
        }
        static bool TriangleIntersectsBox(Vector3 a,Vector3 b,Vector3 c,Bounds box)
        {
            a-=box.center;b-=box.center;c-=box.center;Vector3 ext=box.extents;
            if(Separated(Vector3.right,a,b,c,ext)||Separated(Vector3.up,a,b,c,ext)||Separated(Vector3.forward,a,b,c,ext))return false;
            Vector3 ab=b-a,bc=c-b,ca=a-c;
            if(Separated(Vector3.Cross(ab,bc),a,b,c,ext))return false;
            foreach(var edge in new[]{ab,bc,ca})
                if(Separated(Vector3.Cross(edge,Vector3.right),a,b,c,ext)||Separated(Vector3.Cross(edge,Vector3.up),a,b,c,ext)||Separated(Vector3.Cross(edge,Vector3.forward),a,b,c,ext))return false;
            return true;
        }
        static bool Separated(Vector3 axis,Vector3 a,Vector3 b,Vector3 c,Vector3 ext)
        {
            if(axis.sqrMagnitude<1e-12f)return false;
            float pa=Vector3.Dot(axis,a),pb=Vector3.Dot(axis,b),pc=Vector3.Dot(axis,c);
            float r=Mathf.Abs(axis.x)*ext.x+Mathf.Abs(axis.y)*ext.y+Mathf.Abs(axis.z)*ext.z;
            return Mathf.Min(pa,Mathf.Min(pb,pc))>r||Mathf.Max(pa,Mathf.Max(pb,pc))<-r;
        }
        object Invoke(string method,params object[] args)=>typeof(LevelWorldView).GetMethod(method,Private).Invoke(_world,args);
        void Set(string field,object value)=>typeof(LevelWorldView).GetField(field,Private).SetValue(_world,value);
    }
}
