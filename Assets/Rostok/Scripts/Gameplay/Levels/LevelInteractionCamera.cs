using Rostok.Core.Levels;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        Bounds _cameraSubject;
        Renderer[] _cameraRobotRenderers;
        bool _cameraFinaleHeld;
        int _cameraGrip = -1, _cameraGate = -1;
        float _flightCameraHeight;
        public Bounds RobotCameraBounds => _cameraRobotRenderers != null ? CameraMeshBounds(_cameraRobotRenderers) : CameraMeshBounds(Robot ? Robot.transform : null);
        public Bounds InteractionSubjectBounds => _cameraSubject;
        public bool FinalePresentationReady => !_finaleCrown || (_finaleOpening >= .99f && _robotFinaleCelebrated && Robot && !Robot.IsCelebrating);
        public bool InteractionCameraActive => FollowCamera && FollowCamera.InteractionActive;

        static Bounds CameraMeshBounds(Transform root)
        {
            return root ? CameraMeshBounds(root.GetComponentsInChildren<Renderer>()) : new Bounds();
        }

        static Bounds CameraMeshBounds(Renderer[] renderers)
        {
            var result = new Bounds(); bool found = false;
            foreach (var renderer in renderers)
            {
                if (!renderer || !renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                if (!found) { result = renderer.bounds; found = true; }
                else result.Encapsulate(renderer.bounds);
            }
            return result;
        }

        void ConfigureLevelCamera()
        {
            _cameraFinaleHeld = false; _cameraGrip = _cameraGate = -1;
            _cameraSubject = new Bounds();
            if (!FollowCamera || !SceneCamera || !Robot) return;
            _cameraRobotRenderers = Robot.GetComponentsInChildren<Renderer>();
            FollowCamera.ResetInteraction();
            // Leave a margin above the requested 110px at 1080p. Geometry, rather than a
            // fixed distance, keeps both aspect ratios and the authored robot scale honest.
            _flightCameraHeight = Mathf.Max(.25f, RobotCameraBounds.size.y) / .118f;
            FollowCamera.VerticalFollow = .82f;
            FollowCamera.Offset.y = .02f;
            UpdateFlightCamera();
        }

        void UpdateFlightCamera(LevelSimulation sim = null)
        {
            float tan = Mathf.Tan(SceneCamera.fieldOfView * .5f * Mathf.Deg2Rad);
            float halfWidth = _flightCameraHeight * SceneCamera.aspect * .5f;
            float speed = _spec.Profile.ForwardSpeed;
            float margin = Mathf.Max(.35f, RobotCameraBounds.size.x * .6f);
            float ahead = Mathf.Max(.65f, speed * 3.12f - halfWidth + .12f);
            // Keep the robot on screen while prioritising at least three seconds of route.
            // The measured capture checks both conditions after the actual projection.
            ahead = Mathf.Min(ahead, halfWidth - margin);
            FollowCamera.Offset.x = ahead;
            if(sim!=null) {
                float next=Mathf.Min(_spec.FinishX,sim.Flight.X+speed*2f);
                FollowCamera.BendY=Mathf.Clamp((_spec.Route.CenterAt(next)-_spec.Route.CenterAt(sim.Flight.X))*.12f,-.24f,.24f);
            }
            FollowCamera.Offset.z = -_flightCameraHeight / (2f * tan);
        }

        public void SyncInteractionCamera(LevelSimulation sim, float dt)
        {
            if (!FollowCamera || !SceneCamera || !Robot || sim == null) return;
            UpdateFlightCamera(sim);
            Bounds robot = RobotCameraBounds;
            bool active = false;
            int grip = sim.ActiveGripIndex;
            int gate = sim.ActiveGateIndex;
            bool finale = sim.FinaleStarted;
            if (finale) _cameraFinaleHeld = true;
            if (_cameraFinaleHeld && _finaleCrown)
            {
                _cameraSubject = FinaleInteractionBounds; active = true;
            }
            else if (RobotAction == LevelRobotAction.Grip && grip >= 0)
            {
                _cameraGrip = grip;
                _cameraSubject = CameraMeshBounds(_capsuleStations[grip].Capsule); active = true;
            }
            else if ((RobotAction == LevelRobotAction.CapsuleSuccess || RobotAction == LevelRobotAction.CapsuleCrack) && _cameraGrip >= 0)
                active = true; // Preserve the unshrunk capsule's frame during its short reaction.
            else if (RobotAction == LevelRobotAction.GateHold && gate >= 0)
            {
                _cameraGate = gate;
                var handle = GateHandleTarget(gate);
                _cameraSubject = new Bounds(handle ? handle.position+Vector3.down*.4f : GateDockPoint(gate), new Vector3(1.4f,1.65f,.7f)); active = true;
            }
            else if (RobotAction == LevelRobotAction.GateRelease && _cameraGate >= 0)
                active = true;
            else if (RobotAction == LevelRobotAction.Water)
            {
                int flower = sim.NearbyFlowerIndex;
                if (flower >= 0) { _cameraSubject = FlowerInteractionBounds(flower); active = true; }
            }
            else if (_deliveryTarget && (RobotAction == LevelRobotAction.Delivery || (!_finaleCrown && sim.Result.SeedsCollected > 0 && sim.Flight.X >= sim.Spec.FinishX - 2.2f)))
            {
                _cameraSubject = new Bounds(_deliveryTarget.position, new Vector3(.8f,.7f,.5f)); active = true;
            }
            if (active)
            {
                var group = robot; group.Encapsulate(_cameraSubject);
                float tan = Mathf.Tan(SceneCamera.fieldOfView * .5f * Mathf.Deg2Rad);
                // Frame the actor and the action surface together. The portal's far jambs,
                // pot and stems can extend outside this shot; the hand and bloom stay legible.
                float distance = Mathf.Max(group.size.y / (2f * .68f * tan), group.size.x / (2f * .68f * tan * SceneCamera.aspect));
                distance += group.extents.z;
                float flightDistance=Mathf.Abs(FollowCamera.Offset.z);
                distance=Mathf.Max(flightDistance*.82f,distance);
                Vector3 center=group.center;
                if(sim.FirstStation && sim.ActiveForceChannel>0) {
                    bool left=(sim.ActiveForceChannel==1)^Rostok.Core.ControlTerms.GaugeMirrored;
                    float halfWidth=distance*tan*SceneCamera.aspect;
                    center.x += (left?1f:-1f)*halfWidth*.22f;
                }
                FollowCamera.SetInteraction(true, center, Mathf.Max(1.2f,distance));
            }
            else FollowCamera.SetInteraction(false, Vector3.zero, 1f);
        }
    }
}
