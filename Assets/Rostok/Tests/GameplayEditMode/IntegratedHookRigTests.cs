using System.Reflection;
using NUnit.Framework;
using Rostok.Core;
using Rostok.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rostok.Tests
{
    public sealed class IntegratedHookRigTests
    {
        [Test]
        public void NewClawAnimation_KeepsClawOnMovingLevelHook_AndReleases()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab");
            Assert.That(prefab, Is.Not.Null);
            var robot = Object.Instantiate(prefab).GetComponent<RobotRig>();
            var hook = new GameObject("test hook").transform;
            try
            {
                // EditMode does not call Awake for this ordinary MonoBehaviour.
                typeof(RobotRig).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(robot, null);
                Assert.That(robot.GripPoint, Is.Not.Null);
                robot.SetReachTarget(hook);
                robot.Grip(true);
                for (int i = 0; i < 90; i++)
                {
                    hook.position = new Vector3(.7f + Mathf.Sin(i * .1f) * .08f, 2.5f, 0);
                    robot.Apply(new Vector3(0, 2, 0), 0, ControlState.Rest, 0, 1f / 60f);
                    Assert.That(Vector3.Distance(robot.GripPoint.position, hook.position), Is.LessThan(.01f));
                }
                robot.SetReachTarget((Transform)null);
                robot.SetReach(0);
                robot.Apply(Vector3.zero, 0, ControlState.Rest, 0, 1f / 60f);
                Assert.That(Vector3.Distance(robot.GripPoint.position, hook.position), Is.GreaterThan(.1f));
            }
            finally { Object.DestroyImmediate(robot.gameObject); Object.DestroyImmediate(hook.gameObject); }
        }
    }
}
