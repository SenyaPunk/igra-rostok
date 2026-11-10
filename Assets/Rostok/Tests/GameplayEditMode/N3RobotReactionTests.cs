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
        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void FinalWateringTurnsActualBodyAndClawTowardFlower(int stage)
        {
            var holder=new GameObject("final facing test");var world=holder.AddComponent<LevelWorldView>();
            var robot=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab")).GetComponent<RobotRig>();
            try {
                typeof(RobotRig).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(robot,null);
                robot.BobAmplitude=0;robot.transform.localScale=Vector3.one*.95f;world.Robot=robot;
                var side=LevelSimulation.FinaleSide(stage);var flower=new Vector3(0,3,0);
                var position=flower+new Vector3(side.x,side.y,-.35f);
                robot.InputFrozen=true;robot.Apply(position,0,ControlState.Rest,0,.02f);
                var pose=new LevelRobotVisualState{Action=LevelRobotAction.Water,Position=position,Target=flower,HasTarget=true,WaterActive=true};
                var wanted=(flower-position).normalized;
                var before=robot.StationFacingDirection;
                world.PreviewRobotReaction(pose,.02f);
                Assert.That(Vector3.Angle(before,robot.StationFacingDirection),Is.LessThan(10),"Turn must start smoothly");
                for(int i=0;i<17;i++)world.PreviewRobotReaction(pose,.02f);
                var actual=robot.StationFacingDirection.normalized;
                Assert.That(Vector3.Dot(actual,wanted),Is.GreaterThan(.999f),"Actual body must face flower after 0.36 s");
                if(stage==1)Assert.That(Vector3.Dot(robot.Body.rotation*Quaternion.Inverse((Quaternion)typeof(RobotRig).GetField("_body0",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(robot))*Vector3.up,Vector3.up),Is.GreaterThan(.95f),"Turning left must keep the robot upright");
                for(int i=0;i<50;i++)world.PreviewRobotReaction(pose,.02f);
                Assert.That(Vector3.Dot(world.WaterJetOrigin-position,wanted),Is.GreaterThan(.05f),"Claw must be on flower side of body");
                Assert.That(world.WaterJetTarget,Is.EqualTo(flower));
            }finally{Object.DestroyImmediate(holder);Object.DestroyImmediate(robot.gameObject);}
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void ForceDiagramRequiresFullDockAndDisappearsOnSuccess(int kind)
        {
            var spec=new LevelSpec{Id="cue-test",Route=new FlightRoute(new[]{(0f,3f),(30f,3f)}),Profile=DifficultyProfile.For(DifficultyLevel.Normal)};
            if(kind==0)spec.GripSpots.Add(new GripSpot(0,2.2f));
            else if(kind==1)spec.Sluices.Add(new Sluice(.55f,.4f,.65f,1.2f,ControlState.Up));
            else spec.Flowers.Add(new Flower(0,3,.4f,.65f,1.2f));
            var sim=new LevelSimulation(spec);sim.Flight.Teleport(-2,3);
            Assert.That(LevelController.StationForceHintReady(sim),Is.False,"No diagram on approach");
            sim.Flight.Teleport(0,3);
            var rest=new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0);
            sim.Step(rest,.02f);Assert.That(sim.CurrentMode,Is.Not.EqualTo(RostokMode.Flight));
            for(int i=0;i<80&&sim.StationDockProgress<.999f;i++){
                Assert.That(LevelController.StationForceHintReady(sim),Is.False,"No diagram during attachment");sim.Step(rest,.02f);
            }
            for(int i=0;i<45;i++)sim.Step(rest,.02f);
            Assert.That(LevelController.StationForceHintReady(sim),Is.True,"Diagram appears once attached");
            for(int i=0;i<200&&sim.CurrentMode!=RostokMode.Flight;i++){
                int channel=sim.ActiveForceChannel;float f=(sim.ForceBandMin+sim.ForceBandMax)*.5f;
                sim.Step(new ProcessedSignal(channel==1?f:0,channel==2?f:0,channel==1,channel==2,channel==1?ControlState.Up:ControlState.Down,f,f),.02f);
            }
            Assert.That(LevelController.StationForceHintReady(sim),Is.False,"Success removes diagram");
        }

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
        public void FlightSignalsChangeActualEyeTintAndRestReturnsToCalm()
        {
            var holder = new GameObject("flight channel eye test");
            var world = holder.AddComponent<LevelWorldView>();
            var robot = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rostok/Prefabs/Robot.prefab")).GetComponent<RobotRig>();
            try
            {
                typeof(RobotRig).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(robot, null);
                world.Robot = robot;
                var processor = new SignalProcessor(new ChannelSettings());
                var simulation = new LevelSimulation(new LevelSpec{Id="eye-probe",Route=new FlightRoute(new[]{(0f,3f),(30f,3f)}),Profile=DifficultyProfile.For(DifficultyLevel.Gentle)});
                Func<SignalFrame, Color> settle = raw => {
                    for (int frame = 0; frame < 35; frame++)
                    {
                        var signal = processor.Step(raw, .02f);
                        simulation.Step(signal, .02f);
                        world.SyncRobotReactions(simulation, signal, .02f);
                    }
                    Assert.That(world.RobotAction, Is.EqualTo(LevelRobotAction.Flight));
                    foreach (var renderer in robot.GetComponentsInChildren<Renderer>())
                    {
                        if (renderer.name.IndexOf("eye", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var properties = new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(properties);
                        return properties.GetColor(Shader.PropertyToID("baseColorFactor"));
                    }
                    Assert.Fail("The authored robot must contain a rendered eye.");
                    return Color.clear;
                };
                Color up = settle(new SignalFrame(.35f, 0f));
                Color down = settle(new SignalFrame(0f, .35f));
                Color both = settle(new SignalFrame(.35f, .35f));
                Color rest = settle(SignalFrame.Rest);

                Assert.That(up.g - up.r, Is.GreaterThan(.3f), "First-channel eyes must match the mint gauge.");
                Assert.That(up.g - up.b, Is.GreaterThan(.05f), "The mint channel must not use the blue water-effect tint.");
                Assert.That(down.r - down.b, Is.GreaterThan(.3f), "Second-channel flight needs visibly amber eyes.");
                Assert.That(both.b - both.g, Is.GreaterThan(.15f), "The short shared command needs a distinct lilac eye tint.");
                Assert.That(rest.g - rest.r, Is.GreaterThan(.2f), "Releasing channels must restore the calm green eyes.");
                Assert.That(simulation.IsPaused, Is.False, "The short shared command must not become a pause.");
            }
            finally { Object.DestroyImmediate(holder); Object.DestroyImmediate(robot.gameObject); }
        }

        [Test]
        public void WaterJetRequiresSelectedChannelAndForceInsideFlowerBand()
        {
            var holder = new GameObject("water validity test");
            var world = holder.AddComponent<LevelWorldView>();
            try
            {
                var spec = LevelCatalog.Create("greenhouse-heart");
                Assert.That(spec.Flowers.Count, Is.GreaterThan(0));
                var flower = spec.Flowers[0];
                var sim = new LevelSimulation(spec);
                // The flower bed now follows both gates; this fixture starts after their completion.
                for(int i=0;i<spec.Sluices.Count;i++)if(spec.Sluices[i].X<flower.X)sim.SluiceOpen[i]=true;
                sim.Flight.Teleport(flower.X, flower.Y);
                sim.Step(new ProcessedSignal(0,0,false,false,ControlState.Rest,0,0),.02f);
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
