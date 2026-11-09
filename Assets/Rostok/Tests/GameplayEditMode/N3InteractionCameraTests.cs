using System.Reflection;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Gameplay;
using Rostok.Gameplay.Levels;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class N3InteractionCameraTests
    {
        [TestCase(2400,1080)]
        [TestCase(1440,1080)]
        public void FlightCameraShowsRealRobotAndThreeSecondsAhead(int width,int height)
        {
            var root=new GameObject("camera fixture");var cameraRoot=new GameObject("camera");
            var robot=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab")).GetComponent<RobotRig>();
            try
            {
                typeof(RobotRig).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(robot,null);
                robot.transform.localScale=Vector3.one*.7f;robot.BobAmplitude=0;
                var spec=LevelCatalog.Create("seed-hall",DifficultyLevel.Normal,.5f);
                var point=new Vector3(0,spec.Route.CenterAt(0),0);robot.Apply(point,0,ControlState.Rest,0,.1f);
                var camera=cameraRoot.AddComponent<Camera>();camera.fieldOfView=35;camera.pixelRect=new Rect(0,0,width,height);camera.aspect=width/(float)height;camera.targetTexture=new RenderTexture(width,height,0);
                var follow=cameraRoot.AddComponent<FollowCamera>();follow.ManualUpdate=true;
                var world=root.AddComponent<LevelWorldView>();world.Robot=robot;world.SceneCamera=camera;world.FollowCamera=follow;
                typeof(LevelWorldView).GetField("_spec",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(world,spec);
                typeof(LevelWorldView).GetMethod("ConfigureLevelCamera",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(world,null);
                follow.Snap(point);var bounds=world.RobotCameraBounds;
                var bottom=camera.WorldToScreenPoint(bounds.center-Vector3.up*bounds.extents.y);
                var top=camera.WorldToScreenPoint(bounds.center+Vector3.up*bounds.extents.y);
                Assert.That(top.y-bottom.y,Is.GreaterThanOrEqualTo(110f));
                var right=camera.ScreenToWorldPoint(new Vector3(width,height*.5f,camera.WorldToScreenPoint(point).z));
                Assert.That((right.x-point.x)/spec.Profile.ForwardSpeed,Is.GreaterThanOrEqualTo(3f));
                Assert.That(camera.WorldToViewportPoint(bounds.min).x,Is.GreaterThan(0));
            }
            finally {Object.DestroyImmediate(root);var texture=cameraRoot.GetComponent<Camera>().targetTexture;cameraRoot.GetComponent<Camera>().targetTexture=null;if(texture)Object.DestroyImmediate(texture);Object.DestroyImmediate(cameraRoot);Object.DestroyImmediate(robot.gameObject);}
        }

        [Test]
        public void StationCameraArrivesInSevenTenthsAndReturnsInNineTenths()
        {
            var root=new GameObject("camera transition");var camera=root.AddComponent<FollowCamera>();
            try
            {
                camera.ManualUpdate=true;camera.Snap(Vector3.zero);var flight=root.transform.position;
                camera.SetInteraction(true,new Vector3(1,1,0),3f);camera.Advance(.01f);
                Assert.That(Vector3.Distance(flight,root.transform.position),Is.LessThan(.05f),"No jump on mode entry");
                camera.Advance(.34f);Assert.That(camera.InteractionBlend,Is.InRange(.49f,.51f));
                camera.Advance(.35f);Assert.That(Vector3.Distance(root.transform.position,new Vector3(1,1,-3f)),Is.LessThan(.0001f));
                camera.SetInteraction(false,Vector3.zero,1);camera.Advance(.9f);
                Assert.That(Vector3.Distance(root.transform.position,flight),Is.LessThan(.0001f));
            }
            finally {Object.DestroyImmediate(root);}
        }
    }
}
