using System;
using System.Collections.Generic;
using Rostok.Core.Meta;

namespace Rostok.Core.Levels
{
    // Compatibility with the N2/N3 branches. Wind and hooks are no longer game mechanics.
    public enum GustPhase { None, Warning, Active }

    /// <summary>Deterministic rooms: flight, seed grip and watering use the same processed signals as their gauges.</summary>
    public sealed class LevelSimulation
    {
        public const float FinaleHoverOffset = .8f;
        public const float GripHoverOffset = .8f;
        public const float HoverEntrySeconds = .8f;
        public const float CapsuleRegrowSeconds = 1.5f;
        public const float GateApproachDistance = 1.6f;
        public const float GateDockOffset = 1.15f;
        public const float GateDockSeconds = .3f;
        public LevelSpec Spec { get; }
        public FlightModel Flight { get; }
        public DifficultyProfile Profile => Spec.Profile;
        public bool Action3Available => Spec.Action3Available;
        public bool UsesAction3Commands => Spec.UsesAction3Commands;
        public bool UsesHoverGrip => Spec.UsesHoverGrip;
        public RostokMode CurrentMode { get; private set; }
        public LevelMode Mode => CurrentMode == RostokMode.Grip ? LevelMode.Grip : CurrentMode == RostokMode.Water ? LevelMode.Watering : CurrentMode == RostokMode.Gate ? LevelMode.Gate : LevelMode.Flight;
        public int NearGripIndex => FindGrip();
        public int UpcomingGripIndex => FindUpcomingGrip();
        public float GripNoticeDistance => Profile.ForwardSpeed * 2f;
        public float ForwardSpeedScale => Flight.ForwardSpeedScale;
        public float CapsuleSlowSpeedScale => Spec.Difficulty == DifficultyLevel.Gentle ? .25f : .35f;
        public bool GateDocked => CurrentMode == RostokMode.Gate && _gateDockClock + .00001f >= _gateDockDuration;
        public int ActiveForceChannel => CurrentMode == RostokMode.Grip ? 2 : CurrentMode == RostokMode.Water ? 1 :
            CurrentMode == RostokMode.Gate && ActiveGateIndex >= 0 ? (Spec.Sluices[ActiveGateIndex].Channel == ControlState.Up ? 1 : 2) : 0;
        public float ForceBandMin => CurrentMode == RostokMode.Grip ? GripBandMin : CurrentMode == RostokMode.Water && NearbyFlowerIndex >= 0 ? Spec.Flowers[NearbyFlowerIndex].Min : CurrentMode == RostokMode.Gate ? GateBandMin : 0f;
        public float ForceBandMax => CurrentMode == RostokMode.Grip ? GripBandMax : CurrentMode == RostokMode.Water && NearbyFlowerIndex >= 0 ? Spec.Flowers[NearbyFlowerIndex].Max : CurrentMode == RostokMode.Gate ? GateBandMax : 0f;
        public float ForceProgress => CurrentMode == RostokMode.Grip ? GripProgress : CurrentMode == RostokMode.Gate ? GateHoldProgress :
            CurrentMode == RostokMode.Water && NearbyFlowerIndex >= 0 ? MathUtil.Clamp01(FlowerProgress[NearbyFlowerIndex] / Math.Max(.001f, NearbyFlowerIndex == Spec.FinalFlowerIndex ? Spec.FinaleHoldSeconds : Spec.Flowers[NearbyFlowerIndex].HoldSeconds)) : 0f;
        public int ActiveGripIndex { get; private set; } = -1;
        public float GripProgress => _grip.Progress;
        public float GripForce { get; private set; }
        public float GripBandMin => Spec.GripBandMin;
        public float GripBandMax => Spec.GripBandMax;
        public float GripEntryProgress => MathUtil.Clamp01(_hoverSeconds / HoverEntrySeconds);
        public float ModeEntryProgress => GripEntryProgress;
        public bool[] GripTaken { get; }
        public bool[] GripMissed { get; }
        public bool IsCapsuleAvailable(int index) => index >= 0 && index < GripTaken.Length && !GripTaken[index] && !GripMissed[index] && _regrowAt[index] < 0f;
        public event Action<int> SeedGripped, CapsuleCracked, CapsuleRegrown;
        public float Time { get; private set; }
        public bool IsPaused { get; private set; }
        public bool Finished { get; private set; }
        public LevelResult Result { get; } = new LevelResult();
        public float[] SluiceProgress { get; }
        public bool[] SluiceOpen { get; }
        public float[] FlowerProgress { get; }
        public bool[] FlowerWatered { get; }
        public int NearbySluiceIndex { get; private set; } = -1;
        public int NearbyFlowerIndex { get; private set; } = -1;
        public int ActiveGateIndex => NearbySluiceIndex;
        public float GateHoldProgress => ActiveGateIndex < 0 ? 0f : MathUtil.Clamp01(SluiceProgress[ActiveGateIndex] / Math.Max(.001f, Spec.Sluices[ActiveGateIndex].HoldSeconds));
        public float GateBandMin => ActiveGateIndex < 0 ? 0f : Spec.Sluices[ActiveGateIndex].Min;
        public float GateBandMax => ActiveGateIndex < 0 ? 0f : Spec.Sluices[ActiveGateIndex].Max;
        public bool GateFirstTry(int i) => i >= 0 && i < _gateFailed.Length && !_gateFailed[i];
        public float PauseProgress => _gesture.VisiblePauseProgress;
        public bool FinaleStarted { get; private set; }
        public float FinaleProgress => _finaleCompleted ? 1f : Spec.FinalFlowerIndex < 0 ? 0f : MathUtil.Clamp01(FlowerProgress[Spec.FinalFlowerIndex] / Math.Max(.001f, Spec.FinaleHoldSeconds));
        public event Action FinaleCompleted;
        public int CurrentCommandIndex { get; private set; }
        public float CommandProgress { get; private set; }
        public ControlState CurrentCommandChannel => CurrentCommandIndex >= Spec.FinalCommands.Count ? ControlState.Rest : !UsesAction3Commands && Spec.FinalCommands[CurrentCommandIndex].Channel == ControlState.Both ? ControlState.Rest : Spec.FinalCommands[CurrentCommandIndex].Channel;
        public float CurrentCommandHoldSeconds => CurrentCommandIndex >= Spec.FinalCommands.Count ? 0f : !UsesAction3Commands && Spec.FinalCommands[CurrentCommandIndex].Channel == ControlState.Both ? HoverEntrySeconds : Spec.FinalCommands[CurrentCommandIndex].HoldSeconds;
        public IReadOnlyList<GameEvent> Events => _events;

        // Empty compatibility contract until the parallel UI/art branches are merged.
        public bool IsAnchored => false;
        public int ActiveAnchorIndex => -1;
        public int NearHookIndex => -1;
        public int NearbyAnchorIndex => -1;
        public float AnchorRestProgress => 0f;
        public bool UsesHoverHooks => false;
        public GustPhase CurrentGustPhase => GustPhase.None;
        public float GustWarningProgress => 0f;
        public float GustDirection => 0f;
        public int ActiveGustZoneIndex => -1;

        readonly IGameEventSink _sink;
        readonly float _sessionTimeOffset;
        readonly SeedGripMechanic _grip;
        readonly Action3Gesture _gesture = new Action3Gesture();
        readonly CoContractionResolver _movementPolicy = new CoContractionResolver();
        readonly List<GameEvent> _events = new List<GameEvent>();
        readonly float[] _regrowAt, _gateOutside, _gateRest, _flowerAccuracy, _sprinklerCooldown;
        readonly bool[] _gateAttempted, _gateFailed, _gateRestSent, _flowerMissed;
        float _hoverSeconds, _commandClock, _gateDockClock, _gateDockDuration, _gateDockStartX, _gateDockStartY, _gateDockX, _gateDockY;
        int _dockedGate = -1;
        int _hoverTarget = -1, _gripMustLeave = -1, _waterMustLeave = -1;
        bool _finaleCompleted, _finaleWaiting, _commandReacted;

        public LevelSimulation(LevelSpec spec, IGameEventSink sink = null, float sessionTimeOffset = 0f)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            if (spec.Route == null) throw new ArgumentException("У уровня нет маршрута", nameof(spec));
            _sink = sink ?? NullGameEventSink.Instance;
            _sessionTimeOffset = sessionTimeOffset >= 0f && !float.IsInfinity(sessionTimeOffset) ? sessionTimeOffset : 0f;
            Flight = new FlightModel(spec.Route, spec.Profile);
            foreach (var seed in spec.Seeds) Flight.Seeds.Add(new FlightSeed(seed.X, seed.Y));
            _grip = new SeedGripMechanic(spec.GripBandMin, spec.GripBandMax);
            GripTaken = new bool[spec.GripSpots.Count]; GripMissed = new bool[spec.GripSpots.Count]; _regrowAt = new float[spec.GripSpots.Count];
            for (int i = 0; i < _regrowAt.Length; i++) _regrowAt[i] = -1f;
            SluiceProgress = new float[spec.Sluices.Count]; SluiceOpen = new bool[spec.Sluices.Count];
            _gateOutside = new float[spec.Sluices.Count]; _gateRest = new float[spec.Sluices.Count];
            _gateAttempted = new bool[spec.Sluices.Count]; _gateFailed = new bool[spec.Sluices.Count]; _gateRestSent = new bool[spec.Sluices.Count];
            FlowerProgress = new float[spec.Flowers.Count]; FlowerWatered = new bool[spec.Flowers.Count];
            _flowerAccuracy = new float[spec.Flowers.Count]; _flowerMissed = new bool[spec.Flowers.Count];
            _sprinklerCooldown = new float[spec.Sprinklers.Count];
            Result.SeedsTotal = spec.Seeds.Count + spec.GripSpots.Count; Result.FlowersTotal = spec.Flowers.Count;
            Emit(GameEventType.LevelStarted);
        }

        public void Resume() { IsPaused = false; _gesture.Reset(); _hoverSeconds = 0f; _hoverTarget = -1; }
        public void Step(ProcessedSignal signal, float dt)
        {
            _events.Clear();
            if (!(dt > 0f) || float.IsInfinity(dt) || IsPaused || Finished) return;
            float remaining = Math.Min(dt, 1f);
            while (remaining > .000001f && !IsPaused && !Finished)
            { float slice = Math.Min(.05f, remaining); Tick(signal, slice); remaining -= slice; }
        }

        void Tick(ProcessedSignal signal, float dt)
        {
            Time += dt; Result.Time = Time; GripForce = MathUtil.Clamp01(signal.Intensity2);
            switch (signal.State)
            {
                case ControlState.Up: Result.Channel1Seconds += dt; break;
                case ControlState.Down: Result.Channel2Seconds += dt; break;
                case ControlState.Both: Result.BothSeconds += dt; break;
                default: Result.RestSeconds += dt; break;
            }
            UpdateRegrowth();
            UpdateMissedCapsules();
            if (_gripMustLeave >= 0 && !WithinGrip(_gripMustLeave)) _gripMustLeave = -1;
            if (_waterMustLeave >= 0 && !WithinFlower(_waterMustLeave)) _waterMustLeave = -1;
            var command = Action3Available ? _gesture.Step(signal.State, dt) : Action3Event.None;
            if (command == Action3Event.Long) { IsPaused = true; Emit(GameEventType.PauseOpened); return; }
            if (command == Action3Event.Short && (UsesAction3Commands || CurrentMode != RostokMode.Flight)) ToggleMode();
            UpdateGateDock(dt);
            NearbyFlowerIndex = FindFlower();
            bool hoverPending = UsesHoverGrip && UpdateHoverEntry(signal.State, dt);
            UpdateFinale();
            bool inGrip = CurrentMode == RostokMode.Grip;
            if (inGrip)
            {
                if (Action3Available && signal.State == ControlState.Both) _grip.InterruptContinuousHolds();
                else UpdateGrip(signal, dt);
            }
            bool atGate = CurrentMode == RostokMode.Gate;
            for (int i = 0; i < Spec.Sluices.Count; i++)
            {
                if (SluiceOpen[i] || _gateRestSent[i] || Math.Abs(Flight.X - Spec.Sluices[i].X) > 5f) continue;
                _gateRest[i] = signal.State == ControlState.Rest ? _gateRest[i] + dt : 0f;
                if (_gateRest[i] + .00001f < 3f) continue;
                _gateRestSent[i] = true; Emit(GameEventType.RestHoldCompleted, _gateRest[i]);
            }
            if (atGate && GateDocked) UpdateSluice(NearbySluiceIndex, signal, dt);
            UpdateFlowers(signal, dt);
            if (_finaleCompleted) { CompleteLevel(); return; }
            bool finalStation = AtFinalStation();
            if (finalStation) UpdateFinal(signal, dt);
            var movement = _movementPolicy.Resolve(signal, Spec.CoContraction);
            bool bothStops = UsesAction3Commands && signal.State == ControlState.Both;
            bool freeze = CurrentMode != RostokMode.Flight || hoverPending || bothStops || _finaleWaiting;
            Flight.ExternalVerticalVelocity = freeze ? 0f : ExternalForce();
            Flight.ForwardEnabled = !atGate && !finalStation && !freeze;
            bool inCapsuleZone = CurrentMode == RostokMode.Flight && InCapsuleSlowZone();
            float targetSpeed = inCapsuleZone ? CapsuleSlowSpeedScale : 1f;
            float blend = 1f - (float)Math.Exp(-dt / .22f);
            Flight.ForwardSpeedScale += (targetSpeed - Flight.ForwardSpeedScale) * blend;
            float allowed = Spec.Profile.CorridorHalfHeight - FlightModel.RobotRadius;
            Flight.MinY = Spec.Route.CenterAt(Flight.X) - allowed; Flight.MaxY = Spec.Route.CenterAt(Flight.X) + allowed;
            Flight.Step(freeze ? BothSignal : atGate || finalStation ? RestSignal : movement, dt);
            for (int i = 0; i < Spec.Sluices.Count; i++)
                if (!SluiceOpen[i] && Flight.X > Spec.Sluices[i].X - .55f)
                { Flight.Teleport(Spec.Sluices[i].X - .55f, Flight.Y); break; }
            foreach (var e in Flight.Events)
            {
                if (e == FlightEvent.WallBump) { Result.WallBumps++; Emit(GameEventType.WallBump); }
                else if (e == FlightEvent.SeedCollected) { Result.SeedsCollected++; Emit(GameEventType.SeedCollected, Result.SeedsCollected); }
            }
            if (!freeze) UpdateSprinklers(dt);
            if (Flight.Finished && (Spec.FinalFlowerIndex < 0 || _finaleCompleted)) CompleteLevel();
        }

        void ToggleMode()
        {
            if (Spec.FinalCommands.Count > 0 && Flight.X >= Spec.FinishX - 1.5f) return;
            if (CurrentMode == RostokMode.Gate) return;
            if (CurrentMode == RostokMode.Grip) { Result.IntentionalCoActivations++; ExitGrip(); return; }
            if (CurrentMode == RostokMode.Water)
            {
                if (!FinaleStarted) { Result.IntentionalCoActivations++; _waterMustLeave = FindFlower(); SetMode(RostokMode.Flight); }
                return;
            }
            int grip = FindGrip();
            if (grip >= 0) { Result.IntentionalCoActivations++; EnterGrip(grip); return; }
            if (FindFlower() >= 0) { Result.IntentionalCoActivations++; EnterWater(); }
        }

        bool UpdateHoverEntry(ControlState state, float dt)
        {
            int grip = FindGrip(), flower = FindFlower();
            int target = grip >= 0 && grip != _gripMustLeave ? grip : flower >= 0 && flower != _waterMustLeave ? Spec.GripSpots.Count + flower : -1;
            if (CurrentMode != RostokMode.Flight || state != ControlState.Rest || target < 0)
            { _hoverTarget = -1; _hoverSeconds = 0f; return false; }
            if (_hoverTarget != target) { _hoverTarget = target; _hoverSeconds = 0f; }
            _hoverSeconds += dt;
            if (_hoverSeconds + .00001f >= HoverEntrySeconds)
            {
                if (target < Spec.GripSpots.Count) EnterGrip(target); else EnterWater();
            }
            return true;
        }

        void EnterGrip(int index)
        {
            ActiveGripIndex = index; _grip.Reset();
            var spot = Spec.GripSpots[index]; Flight.Teleport(spot.X, spot.Y + GripHoverOffset);
            SetMode(RostokMode.Grip);
        }
        void ExitGrip()
        {
            _gripMustLeave = ActiveGripIndex; ActiveGripIndex = -1;
            _hoverSeconds = 0f; _hoverTarget = -1; SetMode(RostokMode.Flight);
        }
        void UpdateGrip(ProcessedSignal signal, float dt)
        {
            _grip.Step(signal, dt);
            int index = ActiveGripIndex;
            if (_grip.IsComplete)
            {
                GripTaken[index] = true; Result.SeedsCollected++; Result.SeedsGripped++;
                Emit(GameEventType.SeedCollected, Result.SeedsCollected); Emit(GameEventType.SeedGripped, index);
                SeedGripped?.Invoke(index); ExitGrip();
            }
            else if (_grip.IsCracked)
            {
                _regrowAt[index] = Time + CapsuleRegrowSeconds; Result.CapsuleCracks++;
                Emit(GameEventType.CapsuleCracked, index); CapsuleCracked?.Invoke(index); ExitGrip();
            }
            else if (_grip.ExitRequested) ExitGrip();
        }
        void UpdateRegrowth()
        {
            for (int i = 0; i < _regrowAt.Length; i++)
                if (_regrowAt[i] >= 0f && Time + .00001f >= _regrowAt[i])
                { _regrowAt[i] = -1f; if (_gripMustLeave == i) _gripMustLeave = -1; Emit(GameEventType.CapsuleRegrown, i); CapsuleRegrown?.Invoke(i); }
        }
        void SetMode(RostokMode next)
        {
            if (CurrentMode == next) return;
            CurrentMode = next;
            Emit(GameEventType.ModeSwitched, next == RostokMode.Flight ? 0f : next == RostokMode.Water ? 1f : next == RostokMode.Grip ? 2f : 3f);
        }
        bool WithinGrip(int index)
        {
            var s = Spec.GripSpots[index]; float dx = Flight.X - s.X, dy = Flight.Y - s.Y - GripHoverOffset;
            return dx * dx + dy * dy <= s.Radius * s.Radius;
        }
        int FindGrip()
        {
            for (int i = 0; i < GripTaken.Length; i++) if (IsCapsuleAvailable(i) && WithinGrip(i)) return i;
            return -1;
        }
        bool InCapsuleSlowZone()
        {
            for (int i = 0; i < GripTaken.Length; i++)
                if (!GripTaken[i] && !GripMissed[i] && WithinGrip(i)) return true;
            return false;
        }
        int FindUpcomingGrip()
        {
            for (int i = 0; i < GripTaken.Length; i++)
            {
                var s = Spec.GripSpots[i];
                if (IsCapsuleAvailable(i) && s.X - Flight.X <= s.Radius + GripNoticeDistance && Flight.X <= s.X + s.Radius) return i;
            }
            return -1;
        }
        void UpdateMissedCapsules()
        {
            for (int i = 0; i < GripTaken.Length; i++)
            {
                float passX = Spec.GripSpots[i].X + Spec.GripSpots[i].Radius;
                if (GripTaken[i] || GripMissed[i] || ActiveGripIndex == i || Flight.X <= passX) continue;
                GripMissed[i] = true; Result.CapsulesMissed++; Emit(GameEventType.CapsuleMissed, i);
            }
        }
        void UpdateGateDock(float dt)
        {
            if (CurrentMode == RostokMode.Flight)
            {
                NearbySluiceIndex = FindSluice();
                if (NearbySluiceIndex >= 0)
                {
                    _dockedGate = NearbySluiceIndex;
                    _gateDockStartX = Flight.X; _gateDockStartY = Flight.Y;
                    _gateDockX = Math.Max(Flight.X, Spec.Sluices[_dockedGate].X - GateDockOffset);
                    _gateDockY = Spec.Route.CenterAt(_gateDockX);
                    _gateDockClock = 0f;
                    _gateDockDuration = Math.Abs(_gateDockX - Flight.X) + Math.Abs(_gateDockY - Flight.Y) < .001f ? 0f : GateDockSeconds;
                    SetMode(RostokMode.Gate);
                }
            }
            if (CurrentMode != RostokMode.Gate) { if (CurrentMode == RostokMode.Flight) NearbySluiceIndex = -1; return; }
            NearbySluiceIndex = _dockedGate;
            _gateDockClock += dt;
            float t = _gateDockDuration <= 0f ? 1f : MathUtil.Clamp01(_gateDockClock / _gateDockDuration);
            float smooth = t * t * (3f - 2f * t);
            Flight.Teleport(_gateDockStartX + (_gateDockX - _gateDockStartX) * smooth,
                _gateDockStartY + (_gateDockY - _gateDockStartY) * smooth);
        }
        bool WithinFlower(int i) => Math.Abs(Flight.X - Spec.Flowers[i].X) <= 1.4f && Math.Abs(Flight.Y - Spec.Flowers[i].Y) <= .85f;
        int FindFlower()
        {
            for (int i = 0; i < Spec.Flowers.Count; i++)
                if (!FlowerWatered[i] && !_flowerMissed[i] && WithinFlower(i)) return i;
            return -1;
        }
        void EnterWater()
        {
            int flower = FindFlower();
            if (flower == Spec.FinalFlowerIndex && flower >= 0)
            {
                FinaleStarted = true; _finaleWaiting = false;
                var f = Spec.Flowers[flower]; Flight.Teleport(f.X, f.Y + FinaleHoverOffset);
            }
            SetMode(RostokMode.Water);
        }
        void UpdateFinale()
        {
            int i = Spec.FinalFlowerIndex;
            if (i < 0 || _finaleCompleted || FinaleStarted || _finaleWaiting) return;
            var f = Spec.Flowers[i];
            if (Flight.X >= f.X - 1f)
            {
                // The final receiver cannot be skipped, but entering Water still requires the shared mode command.
                _finaleWaiting = true; Flight.Teleport(f.X, f.Y + FinaleHoverOffset);
            }
        }
        float ExternalForce()
        {
            float force = 0f;
            foreach (var current in Spec.Currents) if (Flight.X >= current.StartX && Flight.X <= current.EndX) force += current.Drift;
            return force;
        }
        void CompleteLevel()
        {
            if (Finished) return;
            Finished = true; Result.CalculateStars(); Emit(GameEventType.LevelCompleted, stars: Result.Stars);
        }
        int FindSluice()
        {
            for (int i = 0; i < Spec.Sluices.Count; i++)
                if (!SluiceOpen[i] && Flight.X >= Spec.Sluices[i].X - GateApproachDistance) return i;
            return -1;
        }

        void UpdateSluice(int index, ProcessedSignal signal, float dt)
        {
            var gate = Spec.Sluices[index];
            float force = gate.Channel == ControlState.Up ? signal.Intensity1 : signal.Intensity2;
            bool valid = signal.State == gate.Channel && force >= gate.Min && force <= gate.Max;
            if (valid)
            {
                _gateOutside[index] = 0f;
                _gateAttempted[index] = true; SluiceProgress[index] += dt;
                if (SluiceProgress[index] + 0.00001f >= gate.HoldSeconds)
                {
                    SluiceOpen[index] = true; Result.GatesOpened++;
                    if (!_gateFailed[index]) Result.GatesFirstTry++;
                    Emit(GameEventType.BandHoldCompleted, gate.HoldSeconds); Emit(GameEventType.GateOpened);
                    SetMode(RostokMode.Flight); NearbySluiceIndex = -1; _dockedGate = -1;
                }
            }
            else
            {
                _gateOutside[index] += dt;
                if (_gateOutside[index] + .000001f < .15f) return;
                if (_gateAttempted[index]) _gateFailed[index] = true;
                SluiceProgress[index] = 0f;
            }
        }

        void UpdateFlowers(ProcessedSignal signal, float dt)
        {
            NearbyFlowerIndex = -1;
            for (int i = 0; i < Spec.Flowers.Count; i++)
            {
                var f = Spec.Flowers[i];
                bool finale = i == Spec.FinalFlowerIndex;
                bool nearby = Math.Abs(Flight.X - f.X) <= 1.4f && Math.Abs(Flight.Y - f.Y) <= 0.85f;
                if (nearby && !FlowerWatered[i]) NearbyFlowerIndex = i;
                if (FlowerWatered[i] || _flowerMissed[i]) continue;
                // A flower is missed only after flying past it, never because time ran out.
                if (!finale && Flight.X > f.X + 1.4f)
                {
                    _flowerMissed[i] = true; Result.FlowersMissed++; Emit(GameEventType.FlowerMissed); continue;
                }
                float force = signal.Intensity1;
                bool valid = CurrentMode == RostokMode.Water && nearby && signal.State == ControlState.Up &&
                    force >= f.Min && force <= f.Max;
                if (!valid) { FlowerProgress[i] = 0f; _flowerAccuracy[i] = 0f; continue; }
                FlowerProgress[i] += dt;
                float halfWidth = Math.Max(0.001f, (f.Max - f.Min) * 0.5f);
                float accuracy = MathUtil.Clamp01(1f - Math.Abs(force - (f.Min + f.Max) * 0.5f) / halfWidth);
                _flowerAccuracy[i] += accuracy * dt;
                if (FlowerProgress[i] + 0.00001f >= (finale ? Spec.FinaleHoldSeconds : f.HoldSeconds))
                {
                    FlowerWatered[i] = true;
                    float average = MathUtil.Clamp01(_flowerAccuracy[i] / FlowerProgress[i]);
                    Result.WateringAccuracy = (Result.WateringAccuracy * Result.FlowersWatered + average) / (Result.FlowersWatered + 1);
                    Result.FlowersWatered++; Emit(GameEventType.FlowerWatered, average);
                    if (!finale) { _waterMustLeave = i; SetMode(RostokMode.Flight); }
                    if (finale && !_finaleCompleted)
                    {
                        _finaleCompleted = true; CurrentMode = RostokMode.Flight;
                        FinaleCompleted?.Invoke();
                    }
                }
            }
        }

        bool AtFinalStation() => Spec.FinalCommands.Count > 0 && Flight.X >= Spec.FinishX - 1.5f && CurrentCommandIndex < Spec.FinalCommands.Count;

        void UpdateFinal(ProcessedSignal signal, float dt)
        {
            if (CurrentCommandIndex >= Spec.FinalCommands.Count) return;
            var command = Spec.FinalCommands[CurrentCommandIndex];
            _commandClock += dt;
            if (_commandClock > command.WindowSeconds)
            {
                // Окно пропущено: та же команда предлагается заново, растение не становится недостижимым.
                _commandClock = 0f; CommandProgress = 0f; _commandReacted = false;
            }
            ControlState channel = CurrentCommandChannel;
            float strength = channel == ControlState.Up ? signal.Intensity1 : channel == ControlState.Down ? signal.Intensity2 : 0f;
            bool valid = signal.State == channel && (channel == ControlState.Rest || channel == ControlState.Both ||
                strength >= command.Min && strength <= command.Max);
            if (!valid) { CommandProgress = 0f; return; }
            if (!_commandReacted) { Emit(GameEventType.Reaction, _commandClock); _commandReacted = true; }
            CommandProgress += dt;
            if (CommandProgress + 0.00001f < CurrentCommandHoldSeconds) return;
            Emit(channel == ControlState.Rest ? GameEventType.RestHoldCompleted : GameEventType.BandHoldCompleted, CommandProgress);
            if (channel == ControlState.Both) { Result.IntentionalCoActivations++; }
            CurrentCommandIndex++; Result.CommandsCompleted++; CommandProgress = 0f; _commandClock = 0f; _commandReacted = false;
        }

        void UpdateSprinklers(float dt)
        {
            for (int i = 0; i < Spec.Sprinklers.Count; i++)
            {
                _sprinklerCooldown[i] = Math.Max(0f, _sprinklerCooldown[i] - dt);
                var sprinkler = Spec.Sprinklers[i];
                if (_sprinklerCooldown[i] > 0f || Math.Abs(Flight.X - sprinkler.X) > sprinkler.Width * 0.5f + FlightModel.RobotRadius ||
                    Flight.Y > sprinkler.JetHeight || !sprinkler.IsOn(Time)) continue;
                float floor = Spec.Route.CenterAt(Flight.X) - Spec.Profile.CorridorHalfHeight + FlightModel.RobotRadius;
                Flight.Teleport(Flight.X, Math.Max(floor, Flight.Y - 0.45f));
                _sprinklerCooldown[i] = 1.2f; Result.WetHits++;
                // Контракт мета не содержит WetHit: это локальная метрика, WallBump оставляем только стенам.
            }
        }


        void Emit(GameEventType type, float value = 0f, int stars = 0)
        {
            var e = GameEvent.Of(type, Time + _sessionTimeOffset, value, Spec.Id, stars, Spec.Difficulty);
            _events.Add(e); _sink.Emit(e);
        }
        static readonly ProcessedSignal RestSignal = new ProcessedSignal(0f, 0f, false, false, ControlState.Rest, 0f, 0f);
        static readonly ProcessedSignal BothSignal = new ProcessedSignal(1f, 1f, true, true, ControlState.Both, 1f, 1f);
    }
}
