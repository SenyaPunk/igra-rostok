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
        static readonly Color RobotWaterGlow = new Color(.25f, .72f, 1f);
        static readonly Color RobotBothGlow = new Color(.65f, .55f, .82f);
        LevelSimulation _robotReactionSimulation;
        LevelRobotAction _robotAction;
        Vector3 _robotVisualPoint;
        Transform _deliveryTarget;
        readonly List<Transform> _receiverPetals = new List<Transform>();
        readonly List<Quaternion> _receiverOpenRotations = new List<Quaternion>();
        readonly List<Quaternion> _receiverClosedRotations = new List<Quaternion>();
        bool _receiverRigBound;
        float _receiverBloom, _receiverBloomTarget;
        float _robotReactionRemaining, _robotReactionClock, _lastFinaleProgress;
        int _robotLastGate = -1, _robotWallBumps;
        bool[] _robotGateOpened;
        bool _robotDelivered, _robotFinaleCelebrated;
        bool _robotFixture;
        float _robotDockBlend;
        Vector3 _robotDockPosition;

        public bool OwnsRobotPose => true;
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
                    _robotReactionRemaining = .65f; Robot.Celebrate(false);
                }
                _robotGateOpened[i] = sim.SluiceOpen[i];
            }
            float finaleProgress = sim.FinaleProgress;
            bool finaleStarted = sim.FinaleStarted;
            if (!_robotFinaleCelebrated && finaleStarted && finaleProgress >= .999f && _finaleBloom >= .98f)
            {
                _robotFinaleCelebrated = true; _robotAction = LevelRobotAction.Finale;
                _robotReactionRemaining = 2.7f; Robot.Celebrate(true);
            }
            _lastFinaleProgress = finaleProgress;
            if (sim.Finished && !finaleStarted && !_robotDelivered)
            {
                _robotDelivered = true; StartRobotDelivery();
                _robotAction = LevelRobotAction.Delivery; _robotReactionRemaining = .9f;
            }
            var visual = new LevelRobotVisualState
            {
                Action = LevelRobotAction.Flight, Position = Point(sim.Flight.X, sim.Flight.Y),
                Signal = quiet ? ControlState.Rest : signal.State, Intensity = quiet ? 0f : signal.ActiveIntensity,
                VerticalVelocity = quiet ? 0f : sim.Flight.VerticalVelocity
            };
            // Keep the robot beside the main bloom throughout watering and the celebration.
            // The simulation retains the centred hover position used by its mechanics.
            if(finaleStarted)visual.Position+=Vector3.left*1.45f;
            RostokMode mode = sim.CurrentMode;
            int grip = sim.ActiveGripIndex;
            int near = sim.NearGripIndex, gate = sim.ActiveGateIndex;
            if (!quiet && mode == RostokMode.Grip && grip >= 0)
            {
                var capsule = GripCapsuleTarget(grip);
                visual.Action = LevelRobotAction.Grip; visual.HasTarget = capsule;
                if (capsule) _robotDockPosition = new Vector3(capsule.position.x - .62f, capsule.position.y + .7f, 0f);
                if (capsule) visual.Target = capsule.position;
                visual.Force = sim.GripForce; visual.Progress = sim.GripProgress;
                visual.Signal = ControlState.Rest; visual.Intensity = 0f;
            }
            else if (!quiet && mode == RostokMode.Water)
            {
                visual.Action = LevelRobotAction.Water; visual.HasTarget = TryWaterTarget(sim, out visual.Target);
                visual.WaterActive = IsWaterJetValid(sim, signal); visual.Force = signal.Intensity1;
                visual.Signal = ControlState.Rest; visual.Intensity = 0f;
            }
            else if (!quiet && gate >= 0 && gate < sim.SluiceOpen.Length && !sim.SluiceOpen[gate])
            {
                visual.Action = LevelRobotAction.GateHold; visual.Position = GateDockPoint(gate);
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
            bool dock = visual.Action == LevelRobotAction.Grip;
            if (visual.Action == LevelRobotAction.Water && visual.HasTarget)
            {
                _robotDockPosition = new Vector3(visual.Target.x - (finaleStarted ? 1.45f : .78f), visual.Target.y + .78f, 0f);
                dock = true;
            }
            if ((visual.Action == LevelRobotAction.CapsuleSuccess || visual.Action == LevelRobotAction.CapsuleCrack) && _robotDockBlend > 0f) dock = true;
            _robotDockBlend = Mathf.MoveTowards(_robotDockBlend, dock ? 1f : 0f, dt / .7f);
            visual.Position = Vector3.Lerp(visual.Position, _robotDockPosition, Mathf.SmoothStep(0f, 1f, _robotDockBlend));
            ApplyRobotVisualState(visual, dt, quiet);
            UpdateRobotWaterArt(sim);
            UpdateReceiverBloom(dt);
            SyncInteractionCamera(sim, dt);
        }

        public bool IsWaterJetValid(LevelSimulation sim, ProcessedSignal signal)
        {
            if (sim == null || sim.IsPaused || sim.Finished || sim.CurrentMode != RostokMode.Water || signal.State != ControlState.Up) return false;
            int flower = sim.NearbyFlowerIndex;
            if (flower < 0 && sim.FinaleStarted) flower = sim.Spec.FinalFlowerIndex;
            if (flower < 0 || flower >= sim.Spec.Flowers.Count || sim.FlowerWatered[flower]) return false;
            var target = sim.Spec.Flowers[flower];
            bool finale = flower == sim.Spec.FinalFlowerIndex;
            bool nearby = Mathf.Abs(sim.Flight.X - target.X) <= 1.45f && Mathf.Abs(sim.Flight.Y - target.Y) <= (finale ? 1.5f : 1f);
            return nearby && (finale || target.IsOpen(sim.Time)) && signal.Intensity1 >= target.Min && signal.Intensity1 <= target.Max;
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
            Robot.SetArmTarget(null, 0f); Robot.Grip(false); Robot.Celebrate(false);
            _robotAction = LevelRobotAction.CapsuleSuccess; _robotReactionRemaining = .8f;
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
            _robotAction = visual.Action; _robotVisualPoint = visual.Position;
            WaterJetActive = !quiet && visual.Action == LevelRobotAction.Water && visual.WaterActive;
            WaterJetTarget = visual.Target;
            Color flightGlow = visual.Signal == ControlState.Up ? RobotWaterGlow
                : visual.Signal == ControlState.Down ? RobotGripGlow
                : visual.Signal == ControlState.Both ? RobotBothGlow : RobotFlightGlow;
            Color glow = visual.Action == LevelRobotAction.Grip ? RobotGripGlow
                : visual.Action == LevelRobotAction.Water ? RobotWaterGlow
                : visual.Action == LevelRobotAction.GateHold ? (visual.Channel == ControlState.Up ? RobotWaterGlow : RobotGripGlow)
                : visual.Action == LevelRobotAction.Flight || visual.Action == LevelRobotAction.NearGrip ? flightGlow : RobotFlightGlow;
            Robot.SetModeGlow(glow);
            Robot.SetWristPour(visual.Action == LevelRobotAction.Water ? 1f : 0f);
            Robot.SetStationFacing(visual.HasTarget ? (Vector3?)visual.Target : null);
            float reachWeight = visual.Action == LevelRobotAction.NearGrip ? Mathf.Lerp(.18f, .48f, visual.Progress) : 1f;
            Vector3 armTarget = visual.Action == LevelRobotAction.Water
                ? visual.Target + Vector3.up * .52f + Vector3.left * .16f : visual.Target;
            Robot.SetArmTarget(visual.HasTarget ? (Vector3?)armTarget : null, visual.HasTarget ? reachWeight : 0f);
            if (visual.Action == LevelRobotAction.Grip) Robot.SetGripForce(visual.Force);
            else if (visual.Action == LevelRobotAction.GateHold) Robot.SetGripForce(.72f + .22f * visual.Force);
            else Robot.Grip(false);
            float effort = visual.Action == LevelRobotAction.GateHold ? .35f + visual.Progress * .5f
                : visual.Action == LevelRobotAction.Water ? 1f : visual.Action == LevelRobotAction.Grip ? .65f : visual.Action == LevelRobotAction.NearGrip ? .2f : 0f;
            float pitch = visual.Action == LevelRobotAction.Water ? 9f : visual.Action == LevelRobotAction.GateHold ? -7f : 5f;
            Robot.SetEffortPose(pitch, quiet ? 0f : effort);
            Robot.Apply(visual.Position, visual.VerticalVelocity, visual.Signal, visual.Intensity, dt);
        }

        void StartRobotDelivery()
        {
            if (!Robot) return;
            EnsureReceiverRig(); _receiverBloomTarget = 1f;
            if (!_deliveryTarget)
            {
                _deliveryTarget = new GameObject("Цель доставки: чаша приёмника").transform;
                _deliveryTarget.SetParent(_mechanics, false);
                _deliveryTarget.position = Point(_spec.FinishX + .8f, _spec.FinishY - .75f);
            }
            if (SeedPrefab)
            {
                var delivered = Instantiate(SeedPrefab);
                delivered.name = "Семя из накопителя: доставка в чашу";
                delivered.transform.localScale *= .7f;
                Robot.Carry(delivered); Robot.DropInto(_deliveryTarget);
            }
            Robot.SetArmTarget(null, 0f); Robot.Celebrate(false);
        }

        void EnsureReceiverRig()
        {
            if (_receiverRigBound || !_mechanics) return;
            _receiverRigBound = true;
            foreach (var part in _mechanics.GetComponentsInChildren<Transform>(true))
            {
                if (part.name == "SOCKET_SeedTarget") _deliveryTarget = part;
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
            _receiverBloom = Mathf.MoveTowards(_receiverBloom, _receiverBloomTarget, Mathf.Max(0f, dt) / .8f);
            float t = _receiverBloom * _receiverBloom * (3f - 2f * _receiverBloom);
            for (int i = 0; i < _receiverPetals.Count; i++)
                if (_receiverPetals[i]) _receiverPetals[i].localRotation = Quaternion.Slerp(_receiverClosedRotations[i], _receiverOpenRotations[i], t);
        }

        void ClearRobotReactions()
        {
            _robotReactionSimulation = null; _robotReactionRemaining = 0f; _robotReactionClock = 0f;
            _lastFinaleProgress = 0f; _robotLastGate = -1; _robotWallBumps = 0;
            _robotGateOpened = null; _robotDelivered = _robotFinaleCelebrated = _robotFixture = false;
            for (int i = 0; i < _receiverPetals.Count; i++)
                if (_receiverPetals[i]) _receiverPetals[i].localRotation = _receiverOpenRotations[i];
            _receiverPetals.Clear(); _receiverOpenRotations.Clear(); _receiverClosedRotations.Clear();
            _receiverRigBound = false; _receiverBloom = _receiverBloomTarget = 0f;
            _robotAction = LevelRobotAction.Flight; _deliveryTarget = null;
            _robotDockBlend = 0f; _robotDockPosition = Vector3.zero;
            WaterJetActive = false; WaterJetTarget = Vector3.zero;
            if (Robot) { Robot.SetArmTarget(null, 0f); Robot.Grip(false); Robot.SetEffortPose(0f, 0f); Robot.SetWristPour(0f); Robot.SetStationFacing(null); Robot.SetModeGlow(RobotFlightGlow); }
        }
    }
}
