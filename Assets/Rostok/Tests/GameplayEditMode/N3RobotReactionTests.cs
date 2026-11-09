using System;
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
    public sealed class N3RobotReactionTests
    {
        [Test]
        public void StationAimDoesNotTeleportBodyAndGripForceMovesActualFingerJoints()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab");
            Assert.That(prefab, Is.Not.Null);
            var robot = Object.Instantiate(prefab).GetComponent<RobotRig>();
            try
            {
                typeof(RobotRig).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(robot, null);
                robot.BobAmplitude = 0f;
                robot.Apply(Vector3.zero, 0f, ControlState.Rest, 0f, 1f / 60f);
                robot.SetArmTarget(new Vector3(5f, -1f, 0f));
                robot.Apply(Vector3.zero, 0f, ControlState.Rest, 0f, 1f / 60f);
                Assert.That(robot.transform.position.magnitude, Is.LessThan(.01f), "A distant station target must aim the arm without snapping the body.");
                var finger = (Transform)typeof(RobotRig).GetField("_fingerIn", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(robot);
                Assert.That(finger, Is.Not.Null);
                robot.SetGripForce(0f);
                for (int i = 0; i < 60; i++) robot.Apply(Vector3.zero, 0f, ControlState.Rest, 0f, 1f / 60f);
                var open = finger.localRotation;
                robot.SetGripForce(1f);
                for (int i = 0; i < 60; i++) robot.Apply(Vector3.zero, 0f, ControlState.Rest, 0f, 1f / 60f);
                Assert.That(Quaternion.Angle(open, finger.localRotation), Is.GreaterThan(20f), "Channel force must visibly close the actual authored finger pivot.");
            }
            finally { Object.DestroyImmediate(robot.gameObject); }
        }

        [Test]
        public void StationContactIkReachesActualCapsuleWithoutMovingBody()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab");
            var robot = Object.Instantiate(prefab).GetComponent<RobotRig>();
            try
            {
                typeof(RobotRig).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(robot, null);
                robot.transform.localScale = Vector3.one * .7f; robot.BobAmplitude = 0f;
                var position = new Vector3(-.62f, .7f, 0f);
                var capsule = new Vector3(0f, .08f, -.46f);
                robot.SetArmTarget(capsule); robot.SetGripForce(.65f);
                for (int i = 0; i < 120; i++) robot.Apply(position, 0f, ControlState.Rest, 0f, 1f / 60f);
                Assert.That(Vector3.Distance(robot.GripPoint.position, capsule), Is.LessThan(.15f), "The physical finger tips must contact a capsule after settling.");
                Assert.That(Vector3.Distance(robot.transform.position, position), Is.LessThan(.01f), "Contact IK must never teleport the body.");
            }
            finally { Object.DestroyImmediate(robot.gameObject); }
        }

        [Test]
        public void WateringPoseKeepsClawAboveFlowerForVisibleJet()
        {
            var holder = new GameObject("water pose test");
            var world = holder.AddComponent<LevelWorldView>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab");
            var robot = Object.Instantiate(prefab).GetComponent<RobotRig>();
            try
            {
                typeof(RobotRig).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(robot, null);
                robot.transform.localScale = Vector3.one * .7f; robot.BobAmplitude = 0f; world.Robot = robot;
                Vector3 flower = new Vector3(0f, 2.5f, -.2f);
                var pose = new LevelRobotVisualState { Action = LevelRobotAction.Water, Position = flower + Vector3.up * .8f,
                    Target = flower, HasTarget = true, WaterActive = true, Force = .6f, Signal = ControlState.Rest };
                for (int i = 0; i < 120; i++) world.PreviewRobotReaction(pose, 1f / 60f);
                Assert.That(world.WaterJetActive, Is.True);
                Assert.That(Vector3.Distance(world.WaterJetOrigin, world.WaterJetTarget), Is.GreaterThan(.3f));
                Assert.That(world.WaterJetOrigin.y, Is.GreaterThan(flower.y + .25f));
            }
            finally { Object.DestroyImmediate(holder); Object.DestroyImmediate(robot.gameObject); }
        }

        [Test]
        public void WaterJetRequiresWaterModeFirstChannelAndForceInsideFlowerBand()
        {
            var holder = new GameObject("water validity test");
            var world = holder.AddComponent<LevelWorldView>();
            try
            {
                var spec = LevelCatalog.Create("greenhouse-heart");
                Assert.That(spec.Flowers.Count, Is.GreaterThan(0));
                var flower = spec.Flowers[0]; flower.OpenFrom = 0f; flower.OpenUntil = 1000f;
                var sim = new LevelSimulation(spec);
                sim.Flight.Teleport(flower.X, flower.Y);
                typeof(LevelSimulation).GetProperty("NearbyFlowerIndex").SetValue(sim, 0);
                var mode = typeof(LevelSimulation).GetProperty("CurrentMode") ?? typeof(LevelSimulation).GetProperty("Mode");
                mode.SetValue(sim, Enum.Parse(mode.PropertyType, mode.Name == "CurrentMode" ? "Water" : "Watering"));
                float valid = (flower.Min + flower.Max) * .5f;
                Func<ControlState, float, ProcessedSignal> signal = (state, force) => new ProcessedSignal(force, force, state == ControlState.Up, state == ControlState.Down, state, force, force);
                Assert.That(world.IsWaterJetValid(sim, signal(ControlState.Up, valid)), Is.True);
                Assert.That(world.IsWaterJetValid(sim, signal(ControlState.Up, Mathf.Max(0f, flower.Min - .1f))), Is.False);
                Assert.That(world.IsWaterJetValid(sim, signal(ControlState.Up, Mathf.Min(1f, flower.Max + .1f))), Is.False);
                Assert.That(world.IsWaterJetValid(sim, signal(ControlState.Down, valid)), Is.False);
                Assert.That(world.IsWaterJetValid(sim, signal(ControlState.Both, valid)), Is.False);
                sim.FlowerWatered[0] = true;
                Assert.That(world.IsWaterJetValid(sim, signal(ControlState.Up, valid)), Is.False);
            }
            finally { Object.DestroyImmediate(holder); }
        }
    }
}
