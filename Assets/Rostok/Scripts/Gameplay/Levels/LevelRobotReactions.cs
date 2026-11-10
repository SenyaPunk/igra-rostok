using System;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    public enum LevelRobotAction { Flight, NearGrip, Grip, CapsuleSuccess, CapsuleCrack, GateHold, GateRelease, Water, Delivery, Finale, WallFlinch }

    /// <summary>Explicit pose fixture uses the same joint animation and water validity as live level signals.</summary>
    [Serializable]
    public struct LevelRobotVisualState
    {
        public LevelRobotAction Action;
        public Vector3 Position, Target;
        public bool HasTarget, WaterActive;
        public float Force, Progress, VerticalVelocity;
        public ControlState Signal, Channel;
        public float Intensity;
    }

    public sealed partial class LevelWorldView
    {
        static readonly Color RobotFlightGlow = new Color(.44f, .83f, .69f);
        static readonly Color RobotGripGlow = new Color(1f, .66f, .18f);
        static readonly Color RobotWaterGlow = new Color(111f/255f, 211f/255f, 176f/255f);
        static readonly Color RobotBothGlow = new Color(.65f, .55f, .82f);
        LevelSimulation _robotReactionSimulation;
        LevelRobotAction _robotAction;
        Vector3 _robotVisualPoint;
        Transform _deliveryTarget, _receiverSprout;
        float _receiverDeliveryAge=-1f;
        readonly List<Transform> _receiverPetals = new List<Transform>();
        readonly List<Quaternion> _receiverOpenRotations = new List<Quaternion>();
        readonly List<Quaternion> _receiverClosedRotations = new List<Quaternion>();
        bool _receiverRigBound;
        float _receiverBloom, _receiverBloomTarget;
        float _robotReactionRemaining, _robotReactionClock, _lastFinaleProgress;
        bool _robotFinaleClose;
        int _robotFinaleStage=-1;Vector3 _robotFinaleFrom;
        public static Vector3 FinaleOrbitPoint(Vector3 from,Vector3 to,float progress) { float t=Mathf.SmoothStep(0,1,progress);return Vector3.Lerp(from,to,t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.9f); }
        int _robotLastGate = -1, _robotWallBumps;
        bool[] _robotGateOpened;
        bool _robotDelivered, _robotFinaleCelebrated;
        bool _robotFixture;
        float _robotDockBlend;
        Vector3 _robotDockPosition, _robotDockStart;
        bool _robotWasDocking;

        public bool OwnsRobotPose => true;
        public float ReceiverDeliveryAge => _receiverDeliveryAge;
        public bool ReceiverPresentationReady => !Robot || (_robotDelivered && _receiverDeliveryAge >= RobotCargoPresentation.DeliverySeconds);
        public Vector3 RobotVisualPoint => _robotVisualPoint;
        public bool WaterJetActive { get; private set; }
        public Vector3 WaterJetOrigin => Robot && Robot.GripPoint ? Robot.GripPoint.position : _robotVisualPoint + Vector3.down * .24f;
        public Vector3 WaterJetTarget { get; private set; }
        public LevelRobotAction RobotAction => _robotAction;

        public void SyncRobotReactions(LevelSimulation sim, ProcessedSignal signal, float dt, bool quiet = false)
        {
            if (!Robot || sim == null) return;
            if (_robotReactionSimulation != sim)
            {
                ClearRobotReactions(); _robotReactionSimulation = sim;
                _robotGateOpened = new bool[sim.SluiceOpen.Length];
                Array.Copy(sim.SluiceOpen, _robotGateOpened, sim.SluiceOpen.Length);
                _robotWallBumps = sim.Result.WallBumps;
            }
            EnsureReceiverRig();
            _robotFixture = false;
            dt = Mathf.Max(.0001f, dt);
            _robotReactionClock += dt;
            if (sim.Result.WallBumps > _robotWallBumps)
            { _robotWallBumps = sim.Result.WallBumps; NotifyRobotWallHit(); }
            for (int i = 0; i < sim.SluiceOpen.Length; i++)
            {
                if (sim.SluiceOpen[i] && !_robotGateOpened[i])
                {
                    _robotLastGate = i; _robotAction = LevelRobotAction.GateRelease;
                    _robotReactionRemaining = .65f; Robot.Celebrate(false); Cargo?.ShakeDry(); Atmosphere?.Burst(Robot.transform.position+Vector3.down*.25f,"gate");
                }
                _robotGateOpened[i] = sim.SluiceOpen[i];
            }
            float finaleProgress = sim.FinaleProgress;
            bool finaleStarted = sim.FinaleStarted;
            if (!_robotFinaleCelebrated && finaleStarted && finaleProgress >= .999f && _finaleOpening >= .98f)
            {
                _robotFinaleCelebrated = true; _robotAction = LevelRobotAction.Finale;
                _robotReactionRemaining = 2.7f; Robot.Celebrate(true);
            }
            _lastFinaleProgress = finaleProgress;
            if (sim.Finished && !finaleStarted && !_robotDelivered)
            {
                _robotDelivered = true; StartRobotDelivery();
                _robotAction = LevelRobotAction.Delivery; _robotReactionRemaining = RobotCargoPresentation.DeliverySeconds;
            }
            var visual = new LevelRobotVisualState
            {
                Action = LevelRobotAction.Flight, Position = Point(sim.Flight.X, sim.Flight.Y),
                Signal = quiet ? ControlState.Rest : signal.State, Intensity = quiet ? 0f : signal.ActiveIntensity,
                VerticalVelocity = quiet ? 0f : sim.Flight.VerticalVelocity
            };
            // Keep the robot beside the main bloom throughout watering and the celebration.
            // The simulation retains the centred hover position used by its mechanics.
            if(finaleStarted&&_robotFinaleStage>=0)visual.Position=_robotVisualPoint;
            if(_robotDelivered&&sim.Finished&&_deliveryTarget)visual.Position=_deliveryTarget.position+Vector3.up*1.05f+Vector3.left*.12f;
            RostokMode mode = sim.CurrentMode;
            int grip = sim.ActiveGripIndex;
            int near = sim.NearGripIndex, gate = sim.ActiveGateIndex;
            if (!quiet && mode == RostokMode.Grip && grip >= 0)
            {
                var capsule = GripCapsuleTarget(grip);
                visual.Action = LevelRobotAction.Grip; visual.HasTarget = capsule;
                if (capsule) _robotDockPosition = new Vector3(capsule.position.x - .40f, capsule.position.y + .46f, 0f);
                if (capsule) visual.Target = capsule.position;
                visual.Force = sim.GripForce; visual.Progress = sim.GripProgress;
                visual.Signal = ControlState.Rest; visual.Intensity = 0f;
            }
            else if (!quiet && mode == RostokMode.Water)
            {
                visual.Action = LevelRobotAction.Water; visual.HasTarget = TryWaterTarget(sim, out visual.Target);
                visual.WaterActive = IsWaterJetValid(sim, signal); visual.Force = sim.ActiveForceChannel==1?signal.Intensity1:signal.Intensity2;
                visual.Signal = ControlState.Rest; visual.Intensity = 0f;
            }
            else if (!quiet && gate >= 0 && gate < sim.SluiceOpen.Length && !sim.SluiceOpen[gate])
            {
                visual.Action = LevelRobotAction.GateHold; _robotDockPosition = GateDockPoint(gate);
                var handle = GateHandleTarget(gate); visual.HasTarget = handle;
                if (handle) visual.Target = handle.position + new Vector3(-.09f * sim.GateHoldProgress, -.035f * Mathf.Sin(sim.GateHoldProgress * Mathf.PI), 0f);
                visual.Progress = sim.GateHoldProgress; visual.Channel = sim.Spec.Sluices[gate].Channel;
                visual.Force = sim.Spec.Sluices[gate].Channel == ControlState.Up ? signal.Intensity1 : signal.Intensity2;
                visual.Signal = ControlState.Rest; visual.Intensity = 0f; _robotLastGate = gate;
            }
            else if (!quiet && near >= 0)
            {
                var capsule = GripCapsuleTarget(near);
                visual.Action = LevelRobotAction.NearGrip; visual.HasTarget = capsule;
                if (capsule) visual.Target = capsule.position;
                visual.Progress = sim.GripEntryProgress;
            }
            // Physical shutters can lag one frame after the logical open event. Hold the
            // robot at the console until the actual aperture is clear, then release smoothly.
            if (_robotLastGate >= 0 && _robotLastGate < sim.SluiceOpen.Length && sim.SluiceOpen[_robotLastGate]
                && !GateVisualPassable(_robotLastGate) && sim.Flight.X < sim.Spec.Sluices[_robotLastGate].X + 1f)
            {
                visual.Position = GateDockPoint(_robotLastGate);
                visual.Signal = ControlState.Rest; visual.Intensity = 0f;
            }
            if (_robotReactionRemaining > 0f)
            {
                _robotReactionRemaining = Mathf.Max(0f, _robotReactionRemaining - dt);
                visual.Action = _robotAction;
                visual.HasTarget = visual.Action == LevelRobotAction.CapsuleSuccess;
                if (visual.HasTarget) visual.Target = visual.Position + new Vector3(.4f, .18f, -.05f);
                visual.WaterActive = false;
                visual.Signal = ControlState.Rest; visual.Intensity = 0f;
            }
            bool dock = visual.Action == LevelRobotAction.Grip || visual.Action == LevelRobotAction.GateHold;
            if (visual.Action == LevelRobotAction.Water && visual.HasTarget)
            {
                if(finaleStarted) {
                    if(_robotFinaleStage!=sim.FinaleStageIndex){_robotFinaleStage=sim.FinaleStageIndex;_robotFinaleFrom=_robotVisualPoint;}
                    var side=LevelSimulation.FinaleSide(sim.FinaleStageIndex);
                    _robotDockPosition=visual.Target+new Vector3(side.x,side.y,-.35f);
                } else _robotDockPosition = new Vector3(visual.Target.x-.78f,visual.Target.y+.78f,0f);
                dock = true;
            }
            if ((visual.Action == LevelRobotAction.CapsuleSuccess || visual.Action == LevelRobotAction.CapsuleCrack) && _robotDockBlend > 0f) dock = true;
            if(!quiet) {
            if(dock && !_robotWasDocking) _robotDockStart=_robotVisualPoint;
            if(dock) {
                _robotDockBlend=1f;
                visual.Position=Vector3.Lerp(_robotDockStart,_robotDockPosition,Mathf.SmoothStep(0f,1f,sim.CurrentMode==RostokMode.Flight?1f:sim.StationDockProgress));
            } else {
                _robotDockBlend=Mathf.MoveTowards(_robotDockBlend,0f,dt/.9f);
                visual.Position=Vector3.Lerp(visual.Position,_robotDockPosition,Mathf.SmoothStep(0f,1f,_robotDockBlend));
            }
            if(finaleStarted&&visual.Action==LevelRobotAction.Water)
                visual.Position=FinaleOrbitPoint(_robotFinaleFrom,_robotDockPosition,sim.FinaleTravelProgress);
            _robotWasDocking=dock;
            } else visual.Position=_robotVisualPoint;
            ApplyRobotVisualState(visual, dt, quiet);
            UpdateRobotWaterArt(sim);
            UpdateReceiverBloom(dt);
            SyncInteractionCamera(sim, dt);
        }

        public bool IsWaterJetValid(LevelSimulation sim, ProcessedSignal signal)
        {
            if (sim == null || sim.IsPaused || sim.Finished || sim.CurrentMode != RostokMode.Water || !sim.FinaleReadyToWater || signal.State != (sim.ActiveForceChannel==1?ControlState.Up:ControlState.Down)) return false;
            int flower = sim.NearbyFlowerIndex;
            if (flower < 0 && sim.FinaleStarted) flower = sim.Spec.FinalFlowerIndex;
            if (flower < 0 || flower >= sim.Spec.Flowers.Count || sim.FlowerWatered[flower]) return false;
            var target = sim.Spec.Flowers[flower];
            bool finale = flower == sim.Spec.FinalFlowerIndex;
            bool nearby = Mathf.Abs(sim.Flight.X - target.X) <= 1.45f && Mathf.Abs(sim.Flight.Y - target.Y) <= (finale ? 1.5f : 1f);
            float force=sim.ActiveForceChannel==1?signal.Intensity1:signal.Intensity2;
            return nearby && force>=sim.ForceBandMin && force<=sim.ForceBandMax;
        }

        bool TryWaterTarget(LevelSimulation sim, out Vector3 target)
        {
            int flower = sim.NearbyFlowerIndex;
            if (flower < 0 && sim.FinaleStarted) flower = sim.Spec.FinalFlowerIndex;
            if (flower == sim.Spec.FinalFlowerIndex && _finaleCrown)
            { target = FinaleWaterTarget; return true; }
            if (flower >= 0 && flower < sim.Spec.Flowers.Count)
            { target = FlowerWaterTarget(flower); return true; }
            if (sim.FinaleStarted && _finaleCrown)
            { target = FinaleWaterTarget; return true; }
            target = _robotVisualPoint + Vector3.down; return false;
        }

        public void NotifyRobotSeedGripped(int index)
        {
            if (!Robot) return;
            Robot.SetArmTarget(null, 0f); Robot.Grip(false);
            var capsule=GripCapsuleTarget(index);Cargo?.Collect(capsule?capsule.position:Robot.transform.position,index>=0&&index<_spec.GripSpots.Count&&_spec.GripSpots[index].Golden);Atmosphere?.Burst(Robot.transform.position,"seed");
            _robotAction = LevelRobotAction.CapsuleSuccess; _robotReactionRemaining = RobotCargoPresentation.PickupSeconds;
        }
        public void NotifyRobotCapsuleCracked(int index)
        {
            if (!Robot) return;
            Robot.SetArmTarget(null, 0f); Robot.Flinch(Vector3.up - Vector3.right * .5f);
            _robotAction = LevelRobotAction.CapsuleCrack; _robotReactionRemaining = .65f;
        }
        public void NotifyRobotWallHit()
        {
            if (!Robot) return;
            Robot.Flinch(-Vector3.right + Vector3.up * .25f);
            var outline=Robot.GetComponent<RobotArmSleeves>();if(outline)outline.Flash();
            _robotAction = LevelRobotAction.WallFlinch; _robotReactionRemaining = .5f;
        }

        public void PreviewRobotReaction(LevelRobotVisualState state, float dt)
        {
            if (!Robot) return;
            bool changed = !_robotFixture || _robotAction != state.Action;
            _robotFixture = true;
            if (changed)
            {
                if (state.Action == LevelRobotAction.CapsuleSuccess || state.Action == LevelRobotAction.GateRelease) Robot.Celebrate(false);
                else if (state.Action == LevelRobotAction.CapsuleCrack || state.Action == LevelRobotAction.WallFlinch) Robot.Flinch(Vector3.up - Vector3.right * .5f);
                else if (state.Action == LevelRobotAction.Finale) Robot.Celebrate(true);
                else if (state.Action == LevelRobotAction.Delivery) StartRobotDelivery();
            }
            ApplyRobotVisualState(state, Mathf.Max(.0001f, dt), false);
            if (_robotReactionSimulation != null) UpdateRobotWaterArt(_robotReactionSimulation);
            UpdateReceiverBloom(dt);
        }

        void ApplyRobotVisualState(LevelRobotVisualState visual, float dt, bool quiet)
        {
            if(_robotAction!=LevelRobotAction.Water&&visual.Action==LevelRobotAction.Water){Cargo?.WaterSip();Atmosphere?.Burst(visual.Target,"water");}
            _robotAction = visual.Action; _robotVisualPoint = visual.Position;
            if(_finaleCrown&&(visual.Action==LevelRobotAction.Finale||(visual.Action==LevelRobotAction.Water&&visual.HasTarget&&(visual.Target-FinaleWaterTarget).sqrMagnitude<.5f)))_robotFinaleClose=true;
            // The final head is intentionally larger than ordinary flowers. Keep the
            // actor's hand and face legible beside it; this changes only the art rig.
            Robot.transform.localScale=Vector3.Lerp(Robot.transform.localScale,Vector3.one*(_robotFinaleClose?.95f:.7f),1-Mathf.Exp(-dt*5f));
            WaterJetActive = !quiet && visual.Action == LevelRobotAction.Water && visual.WaterActive;
            WaterJetTarget = visual.Target;
            Color flightGlow = visual.Signal == ControlState.Up ? RobotWaterGlow
                : visual.Signal == ControlState.Down ? RobotGripGlow
                : visual.Signal == ControlState.Both ? RobotBothGlow : RobotFlightGlow;
            Color glow = visual.Action == LevelRobotAction.Grip ? (visual.Channel==ControlState.Up?RobotWaterGlow:RobotGripGlow)
                : visual.Action == LevelRobotAction.Water ? (visual.Channel==ControlState.Up?RobotWaterGlow:RobotGripGlow)
                : visual.Action == LevelRobotAction.GateHold ? (visual.Channel == ControlState.Up ? RobotWaterGlow : RobotGripGlow)
                : visual.Action == LevelRobotAction.Flight || visual.Action == LevelRobotAction.NearGrip ? flightGlow : RobotFlightGlow;
            if(!_robotFixture&&_robotReactionSimulation!=null&&_robotReactionSimulation.ActiveForceChannel>0)glow=_robotReactionSimulation.ActiveForceChannel==1?RobotWaterGlow:RobotGripGlow;
            Robot.SetModeGlow(glow);
            Robot.SetWristPour(visual.Action == LevelRobotAction.Water ? 1f : 0f);
            bool watering=visual.Action==LevelRobotAction.Water;
            bool inFinaleFlight=!_robotFixture&&_robotReactionSimulation!=null&&_robotReactionSimulation.FinaleStarted&&_robotReactionSimulation.FinaleTravelProgress<1f;
            if(!inFinaleFlight)Robot.SetStationFacing(visual.HasTarget ? (Vector3?)visual.Target : null,watering,visual.Position);
            float reachWeight = visual.Action == LevelRobotAction.NearGrip ? Mathf.Lerp(.18f, .48f, visual.Progress) : 1f;
            Vector3 towardFlower=Vector3.ProjectOnPlane(visual.Target-visual.Position,Vector3.up).normalized;
            Vector3 armTarget = watering
                ? visual.Position + Vector3.down * .31f + towardFlower * .38f : visual.Target;
            Robot.SetArmTarget(visual.HasTarget ? (Vector3?)armTarget : null, visual.HasTarget ? reachWeight : 0f);
            if (visual.Action == LevelRobotAction.Grip) Robot.SetGripForce(visual.Force);
            else if (visual.Action == LevelRobotAction.GateHold) Robot.SetGripForce(.72f + .22f * visual.Force);
            else Robot.Grip(false);
            float effort = visual.Action == LevelRobotAction.GateHold ? .35f + visual.Progress * .5f
                : visual.Action == LevelRobotAction.Water ? 1f : visual.Action == LevelRobotAction.Grip ? .65f : visual.Action == LevelRobotAction.NearGrip ? .2f : 0f;
            float pitch = visual.Action == LevelRobotAction.Water ? 9f : visual.Action == LevelRobotAction.GateHold ? -7f : 5f;
            Robot.SetEffortPose(pitch, quiet ? 0f : effort);
            if(visual.Action != LevelRobotAction.Flight && visual.Action != LevelRobotAction.NearGrip) {visual.Signal=ControlState.Rest;visual.Intensity=0f;visual.VerticalVelocity=0f;}
            Robot.InputFrozen=quiet||visual.Action==LevelRobotAction.Grip||visual.Action==LevelRobotAction.Water||visual.Action==LevelRobotAction.GateHold;
            Cargo?.Aim();

            Robot.Apply(visual.Position, visual.VerticalVelocity, visual.Signal, visual.Intensity, dt);
            Cargo?.Advance(dt);
        }

        GameObject MakeSoilReceiver(Transform parent,Vector3 at)
        {
            var root=new GameObject("23-seed-receiver");root.transform.SetParent(parent,false);root.transform.localPosition=at;
            var pot=Model("22-planter-round",true,root.transform,Vector3.zero,1f);
            if(pot)
            {
                foreach(var r in pot.GetComponentsInChildren<MeshRenderer>())
                {
                    if(!r.name.Contains("Container")&&!r.name.Contains("Soil")&&!r.name.Contains("Trim"))r.gameObject.SetActive(false);
                    if(r.name.Contains("Container"))r.name="Приёмник_Static_Body";
                    if(r.name.Contains("Soil"))r.sharedMaterial=_modelPalette[10];
                }
                ArtFitModel(pot,.52f,1.25f);
            }
            var soil=Shape(PrimitiveType.Cylinder,"Видимая земля для семени",new Vector3(0,.495f,0),new Vector3(.53f,.012f,.53f),_modelPalette[10],root.transform).GetComponent<Renderer>();
            var target=new GameObject("SOCKET_SeedTarget").transform;target.SetParent(root.transform,false);target.localPosition=new Vector3(0,.5f,0);
            var sprout=new GameObject("Росток из доставленного семени").transform;sprout.SetParent(root.transform,false);sprout.localPosition=new Vector3(0,.47f,0);
            var plant=Model("01-seedling-two",true,sprout,Vector3.zero,1f);if(plant)ArtFitModel(plant,.65f,.8f);sprout.gameObject.SetActive(false);
            var planting=root.AddComponent<SeedPlantingPresentation>();planting.Configure(target,soil,sprout.gameObject);
            RegisterArtSupport(root.transform,false,"Кадка-приёмник с землёй на латунной стойке");return root;
        }

        void StartRobotDelivery()
        {
            if (!Robot) return;
            EnsureReceiverRig(); _receiverBloomTarget = 1f;_receiverDeliveryAge=0f;
            if (!_deliveryTarget)
            {
                _deliveryTarget = new GameObject("Цель доставки: чаша приёмника").transform;
                _deliveryTarget.SetParent(_mechanics, false);
                _deliveryTarget.position = Point(_spec.FinishX + .8f, _spec.FinishY - .75f);
            }
            Cargo?.Deliver(_deliveryTarget,_robotReactionSimulation!=null?_robotReactionSimulation.Result.SeedsCollected:3);
            Robot.SetArmTarget(null, 0f);
        }

        void EnsureReceiverRig()
        {
            if (_receiverRigBound || !_mechanics) return;
            _receiverRigBound = true;
            foreach (var part in _mechanics.GetComponentsInChildren<Transform>(true))
            {
                if (part.name == "SOCKET_SeedTarget") _deliveryTarget = part;
                if(part.name=="Росток из доставленного семени")_receiverSprout=part;
                if (!part.name.StartsWith("PIVOT_Receiver_Petal_", StringComparison.Ordinal)) continue;
                _receiverPetals.Add(part); _receiverOpenRotations.Add(part.localRotation);
                Vector3 radial = new Vector3(part.localPosition.x, 0f, part.localPosition.z).normalized;
                Vector3 tangent = Vector3.Cross(Vector3.up, radial);
                _receiverClosedRotations.Add(Quaternion.AngleAxis(-24f, tangent) * part.localRotation);
                part.localRotation = _receiverClosedRotations[_receiverClosedRotations.Count - 1];
            }
        }

        void UpdateReceiverBloom(float dt)
        {
            EnsureReceiverRig();
            if(_receiverDeliveryAge>=0)
            {
                float previous=_receiverDeliveryAge;_receiverDeliveryAge+=Mathf.Max(0,dt);
                if(previous<2.62f&&_receiverDeliveryAge>=2.62f)Robot.Celebrate(false);

            }
            _receiverBloom = Mathf.MoveTowards(_receiverBloom, _receiverBloomTarget, Mathf.Max(0f, dt) / .8f);
            float t = _receiverBloom * _receiverBloom * (3f - 2f * _receiverBloom);
            for (int i = 0; i < _receiverPetals.Count; i++)
                if (_receiverPetals[i]) _receiverPetals[i].localRotation = Quaternion.Slerp(_receiverClosedRotations[i], _receiverOpenRotations[i], t);
        }

        void ClearRobotReactions()
        {
            _robotReactionSimulation = null; _robotReactionRemaining = 0f; _robotReactionClock = 0f;
            _lastFinaleProgress = 0f;_robotFinaleClose=false;_robotFinaleStage=-1;_robotFinaleFrom=Vector3.zero; _robotLastGate = -1; _robotWallBumps = 0;
            _robotGateOpened = null; _robotDelivered = _robotFinaleCelebrated = _robotFixture = false;
            for (int i = 0; i < _receiverPetals.Count; i++)
                if (_receiverPetals[i]) _receiverPetals[i].localRotation = _receiverOpenRotations[i];
            _receiverPetals.Clear(); _receiverOpenRotations.Clear(); _receiverClosedRotations.Clear();
            _receiverRigBound = false; _receiverBloom = _receiverBloomTarget = 0f;
            _robotAction = LevelRobotAction.Flight; _deliveryTarget = null;_receiverSprout=null;_receiverDeliveryAge=-1;
            _robotDockBlend = 0f; _robotDockPosition = Vector3.zero; _robotDockStart=Vector3.zero; _robotWasDocking=false;
            WaterJetActive = false; WaterJetTarget = Vector3.zero;
            if (Robot) { Robot.SetArmTarget(null, 0f); Robot.Grip(false); Robot.SetEffortPose(0f, 0f); Robot.SetWristPour(0f); Robot.SetStationFacing(null); Robot.SetModeGlow(RobotFlightGlow); }
        }
    }
}
