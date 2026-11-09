using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Rostok.Gameplay.Levels;
using UnityEngine;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class N3ArtSupportTests
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject _root;
        LevelWorldView _world;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("N3 support regression fixture");
            _world = _root.AddComponent<LevelWorldView>();
        }

        [TearDown]
        public void TearDown()
        {
            // Production cleanup uses deferred Destroy in play mode. Release generated test
            // meshes immediately before destroying the component in this EditMode fixture.
            var meshes = (List<Mesh>)typeof(LevelWorldView).GetField("_ownedMeshes", PrivateInstance).GetValue(_world);
            foreach (var mesh in meshes) if (mesh) Object.DestroyImmediate(mesh);
            meshes.Clear();
            if (_root) Object.DestroyImmediate(_root);
        }

        [Test]
        public void FloatingAssembliesCannotCertifyOneAnotherWithoutFloorConnection()
        {
            Root(Cube("floor", new Vector3(0, -.2f, 0), new Vector3(8, .4f, 8)));
            // These overlapping assemblies form mutual candidate links, but neither has
            // a route through physical supports to the registered floor.
            Register(Cube("hovering A", new Vector3(0, 3, 0), new Vector3(1, .2f, 1)));
            Register(Cube("hovering B", new Vector3(.3f, 3, 0), new Vector3(1, .2f, 1)));

            var report = _world.AuditArtSupports();

            Assert.That(report.checkedObjects, Is.EqualTo(3));
            Assert.That(report.passed, Is.EqualTo(1));
            Assert.That(report.failed, Is.EqualTo(2));
            Assert.That(Find(report, "hovering A").passed, Is.False);
            Assert.That(Find(report, "hovering B").passed, Is.False);
        }

        [Test]
        public void GroundedPedestalAndStackedPlanterReachTheFloor()
        {
            Root(Cube("floor", new Vector3(0, -.2f, 0), new Vector3(8, .4f, 8)));
            Register(Cube("pedestal", new Vector3(0, .5f, 0), new Vector3(1, 1, 1)));
            Register(Cube("planter", new Vector3(0, 1.2f, 0), new Vector3(.8f, .4f, .8f)));

            var report = _world.AuditArtSupports();

            Assert.That(report.failed, Is.Zero);
            Assert.That(Find(report, "pedestal").support, Is.EqualTo("floor"));
            Assert.That(Find(report, "planter").support, Is.EqualTo("pedestal"));
        }

        [Test]
        public void SuspendedClampCanIntersectTheVolumeOfItsCeilingBeam()
        {
            Root(Cube("ceiling beam", new Vector3(0, 8.5f, 0), new Vector3(8, .22f, .34f)));
            // Top 8.60 lies inside the beam. It is 0.21 above the underside, reproducing
            // the real clamp that the original face-gap audit incorrectly rejected.
            Register(Cube("suspended fixture and clamp", new Vector3(0, 6.3f, 0), new Vector3(.2f, 4.6f, .2f)), true);

            var report = _world.AuditArtSupports();

            Assert.That(report.failed, Is.Zero);
            Assert.That(Find(report, "suspended fixture and clamp").support, Is.EqualTo("ceiling beam"));
        }

        [TestCase(.4f, true)]
        [TestCase(.35f, false)]
        [TestCase(1.5f, false)]
        public void WallLampRequiresPhysicalContactWithItsRegisteredColumn(float lampX, bool expected)
        {
            Root(Cube("floor", new Vector3(0, -.2f, 0), new Vector3(8, .4f, 8)));
            var column = Cube("column", new Vector3(0, 2, 0), new Vector3(.5f, 4, .5f));
            Register(column);
            var lamp = Cube("wall lamp", new Vector3(0, 2, -lampX), new Vector3(.3f, .6f, .3f));
            lamp.rotation = Quaternion.Euler(0,180,0);
            Invoke("RegisterArtWallMount", lamp, column);

            var report = _world.AuditArtSupports();

            Assert.That(Find(report, "wall lamp").passed, Is.EqualTo(expected));
            Assert.That(report.failed, Is.EqualTo(expected ? 0 : 1));
        }

        [Test]
        public void WallLampCannotUseSideOrBottomContactAsRearMount()
        {
            Root(Cube("floor", new Vector3(0,-.2f,0), new Vector3(8,.4f,8)));
            var column = Cube("column",new Vector3(0,2,0),new Vector3(.5f,4,.5f));Register(column);
            var lamp = Cube("side-only lamp",new Vector3(.4f,2,0),new Vector3(.3f,.6f,.3f));
            Invoke("RegisterArtWallMount",lamp,column);
            Assert.That(Find(_world.AuditArtSupports(),"side-only lamp").passed,Is.False);
        }

        [Test]
        public void DecorationBeyondFloorExtentIsUnsupported()
        {
            Root(Cube("floor", new Vector3(0, -.2f, 0), new Vector3(4, .4f, 4)));
            Register(Cube("last bay outside floor", new Vector3(3, .5f, 0), Vector3.one));

            var report = _world.AuditArtSupports();

            Assert.That(report.failed, Is.EqualTo(1));
            Assert.That(Find(report, "last bay outside floor").passed, Is.False);
        }

        [Test]
        public void UnregisteredOpaqueSceneryIsAuditedAutomatically()
        {
            var scenery = new GameObject("scenery").transform;
            scenery.SetParent(_root.transform, false);
            typeof(LevelWorldView).GetField("_scenery", PrivateInstance).SetValue(_world, scenery);
            var floor = Cube("floor", new Vector3(0, -.2f, 0), new Vector3(8, .4f, 8), scenery);
            Root(floor);
            Cube("unregistered grounded trim", new Vector3(0, .1f, 0), new Vector3(1, .2f, 1), scenery);
            Cube("unregistered floating trim", new Vector3(2, 3, 0), new Vector3(1, .2f, 1), scenery);

            var report = _world.AuditArtSupports();

            Assert.That(report.checkedObjects, Is.EqualTo(3));
            Assert.That(Find(report, "unregistered grounded trim").passed, Is.True);
            Assert.That(Find(report, "unregistered floating trim").passed, Is.False);
        }

        [Test]
        public void AuthoredWallLanternRearPlateTouchesColumnShaft()
        {
            var column=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Art/Models/Environment/12-column-tall.glb"),_root.transform);
            var cb=ArtFixtureGeometry.Bounds(column.transform);
            column.transform.localScale=new Vector3(.52f/cb.size.x,8.5f/cb.size.y,.52f/cb.size.z);
            column.transform.Rotate(0,180,0);
            var lamp=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Art/Models/Environment/30-lamp-wall.glb"),_root.transform);
            lamp.transform.localScale*=1.35f/ArtFixtureGeometry.Bounds(lamp.transform).size.y;
            lamp.transform.position=Vector3.up*4.25f+Vector3.back*.3f;
            var saddle=ArtFixtureGeometry.MountLamp(lamp.transform,column.transform,Vector3.back);
            var meshes=(List<Mesh>)typeof(LevelWorldView).GetField("_ownedMeshes",PrivateInstance).GetValue(_world);meshes.Add(saddle.GetComponent<MeshFilter>().sharedMesh);
            Assert.That(ArtFixtureGeometry.WallContact(lamp.transform,saddle,out float gap),Is.True,"lamp plate gap="+gap);
            Assert.That(ArtFixtureGeometry.WallContact(saddle,column.transform,out gap),Is.True,"saddle rear gap="+gap);
        }

        [TestCase(.6f)]
        [TestCase(1.7f)]
        [TestCase(3.9f)]
        public void AuthoredReceiverStaysCentredLevelAndGroundedAfterRelocation(float height)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Art/Models/Environment/23-seed-receiver.glb");
            var receiver = Object.Instantiate(model,_root.transform);receiver.transform.rotation=Quaternion.Euler(12,35,8);
            var pedestal = Cube("receiver stand",new Vector3(0,.5f,0),new Vector3(1.8f,1,1.8f));
            ArtFixtureGeometry.SeatReceiver(receiver.transform,pedestal);
            var body = ArtFixtureGeometry.Named(receiver.transform,"_Static_Body");
            var seated = ArtFixtureGeometry.Bounds(pedestal);
            Assert.That(body.bounds.min.y,Is.EqualTo(seated.max.y).Within(.0001f));
            Assert.That(Vector3.Dot(receiver.transform.up,Vector3.up),Is.EqualTo(1).Within(.0001f));
            var support = _root.AddComponent<ReceiverPedestalSupport>();support.ReceiverModel=receiver.transform;support.Pedestal=pedestal;
            receiver.transform.position+=new Vector3(7,height-body.bounds.min.y,2);support.Refresh();
            var stand = ArtFixtureGeometry.Bounds(pedestal);var bowl=body.bounds;
            Assert.That(stand.min.y,Is.EqualTo(0).Within(.0001f));
            Assert.That(stand.max.y,Is.EqualTo(bowl.min.y).Within(.0001f));
            Assert.That(stand.center.x,Is.EqualTo(bowl.center.x).Within(.0001f));
            Assert.That(stand.center.z,Is.EqualTo(bowl.center.z).Within(.0001f));
        }

        [Test]
        public void GeneratedPetalHasFiniteVerticesNormalsAndBoundsAtBothEndpoints()
        {
            var mesh = (Mesh)Invoke("ArtPetalMesh", "test curved petal", 1.12f, .39f);

            Assert.That(mesh.vertexCount, Is.GreaterThan(100));
            foreach (var vertex in mesh.vertices) AssertFinite(vertex);
            foreach (var normal in mesh.normals) AssertFinite(normal);
            AssertFinite(mesh.bounds.min);
            AssertFinite(mesh.bounds.max);
            Assert.That(mesh.bounds.size.y, Is.EqualTo(1.12f).Within(.0001f));
            Assert.That(mesh.triangles.Length % 3, Is.Zero);
        }

        Transform Cube(string name, Vector3 position, Vector3 size, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent ? parent : _root.transform, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            return go.transform;
        }

        void Register(Transform subject, bool suspended = false) => Invoke("RegisterArtSupport", subject, suspended, subject.name);
        void Root(Transform subject) => Invoke("RegisterArtSupportRoot", subject);
        object Invoke(string method, params object[] args)
            => typeof(LevelWorldView).GetMethod(method, PrivateInstance).Invoke(_world, args);
        static LevelWorldView.ArtSupportResult Find(LevelWorldView.ArtSupportAudit report, string name)
            => report.objects.Find(item => item.subject == name);
        static void AssertFinite(Vector3 value)
        {
            Assert.That(float.IsNaN(value.x) || float.IsInfinity(value.x), Is.False);
            Assert.That(float.IsNaN(value.y) || float.IsInfinity(value.y), Is.False);
            Assert.That(float.IsNaN(value.z) || float.IsInfinity(value.z), Is.False);
        }
    }
}
