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
        public const float GateDockSeconds = .75f;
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
        public const int GoldenSeedBonus = 200;
        public int LastStationBonus { get; private set; }
        public bool LastStationCompletedBed { get; private set; }
        public float CapsuleSlowSpeedScale => Spec.Difficulty == DifficultyLevel.Gentle ? .25f : .35f;
        public float StationDockProgress => CurrentMode == RostokMode.Flight ? 0f : CurrentMode == RostokMode.Gate ? (_gateDockDuration <= 0f ? 1f : MathUtil.Clamp01(_gateDockClock / _gateDockDuration)) : MathUtil.Clamp01(_stationDockClock / GateDockSeconds);
        public bool GateDocked => CurrentMode == RostokMode.Gate && _gateDockClock + .00001f >= _gateDockDuration;
        public int ActiveForceChannel => CurrentMode == RostokMode.Flight ? 0 : _stationChannel;
        public float ForceBandMin => CurrentMode == RostokMode.Flight ? 0f : Math.Max(0f, _stationMin + BandDrift - StationHelp);
        public float ForceBandMax => CurrentMode == RostokMode.Flight ? 0f : Math.Min(1f, _stationMax + BandDrift + StationHelp);
        float StationHelp => Math.Max(0f, StationAge - 8f) * .055f;
        public bool StationLeaveOffered => ActiveForceChannel>0 && StationAge>=20f && !FinaleStarted;
        public bool AwaitingRelease => _releaseActive;
        public float ReleaseAge => _releaseAge;
        public int LastCompletedChannel { get; private set; }
        bool _releaseActive, _releaseClean;
        public bool CleanRelease => _releaseActive&&_releaseClean;
        float _releaseAge, _releaseY, _releaseRamp;
        void BeginRelease(bool clean=false) { _releaseClean=clean;_releaseActive=true; _releaseAge=0; _releaseY=Flight.Y; _releaseRamp=.3f; }
        float BandDrift => Spec.Difficulty == DifficultyLevel.Precise && !FirstStation ? .035f * (float)Math.Sin(StationAge * .65f) : 0f;
        public float ForceProgress => MathUtil.Clamp01(_stationProgress / Math.Max(.001f, _stationHold));
        public float StationAge { get; private set; }
        public float StationIdleSeconds { get; private set; }
        public bool FirstStation { get; private set; }
        public bool StationReminderVisible => StationIdleSeconds >= 6f;
        public int AutoContinueSeconds => 0;
        public float StationCycleSeconds { get; set; }
        public bool StationCycleComplete => true;
        public bool LastStationClean { get; private set; }
        public int CleanHolds => Result.CleanHolds;
        public bool IsFlowerMissed(int i) => i >= 0 && i < _flowerMissed.Length && _flowerMissed[i];
        public float UpcomingStationX { get { float x = float.PositiveInfinity;
            for (int i=0;i<GripTaken.Length;i++) if(IsCapsuleAvailable(i)&&Spec.GripSpots[i].X>=Flight.X) x=Math.Min(x,Spec.GripSpots[i].X);
            for (int i=0;i<FlowerWatered.Length;i++) if(!FlowerWatered[i]&&!_flowerMissed[i]&&Spec.Flowers[i].X>=Flight.X) x=Math.Min(x,Spec.Flowers[i].X);
            for (int i=0;i<SluiceOpen.Length;i++) if(!SluiceOpen[i]&&Spec.Sluices[i].X>=Flight.X) x=Math.Min(x,Spec.Sluices[i].X);
            return x; } }
        int _stationChannel, _stationIndex;
        float _stationDockClock, _stationDockStartX, _stationDockStartY, _stationDockX, _stationDockY;
        bool StationDocked => _stationDockClock >= GateDockSeconds;
        void StartStationDock(float fromX,float fromY,float toX,float toY) {
            _stationDockClock=0f;_stationDockStartX=fromX;_stationDockStartY=fromY;_stationDockX=toX;_stationDockY=toY;
            Flight.Teleport(fromX,fromY);
        }
        void UpdateStationDock(float dt) {
            _stationDockClock+=dt;float t=MathUtil.Clamp01(_stationDockClock/GateDockSeconds);t=t*t*(3f-2f*t);
            Flight.Teleport(_stationDockStartX+(_stationDockX-_stationDockStartX)*t,_stationDockStartY+(_stationDockY-_stationDockStartY)*t);
        }
        float _stationProgress, _stationMin, _stationMax, _stationHold;
        bool _stationClean, _stationAttempted, _leaveArmed, _leaveReleased;
        public int ActiveGripIndex { get; private set; } = -1;
        public float GripProgress => CurrentMode == RostokMode.Grip ? ForceProgress : 0f;
        public float GripForce { get; private set; }
        public float GripBandMin => CurrentMode == RostokMode.Grip ? ForceBandMin : Spec.GripBandMin;
        public float GripBandMax => CurrentMode == RostokMode.Grip ? ForceBandMax : Spec.GripBandMax;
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
        public float GateHoldProgress => CurrentMode == RostokMode.Gate ? ForceProgress : 0f;
        public float GateBandMin => CurrentMode == RostokMode.Gate ? ForceBandMin : 0f;
        public float GateBandMax => CurrentMode == RostokMode.Gate ? ForceBandMax : 0f;
        public bool GateFirstTry(int i) => i >= 0 && i < _gateFailed.Length && !_gateFailed[i];
        public float PauseProgress => _gesture.VisiblePauseProgress;
        public float PauseHoldProgress => MathUtil.Clamp01(_gesture.HeldSeconds / Action3Gesture.PauseSeconds);
        public bool FinaleStarted { get; private set; }
        public const int FinaleStageCount = 3;
        public int FinaleStagesCompleted { get; private set; }
        public int FinaleStageIndex => Math.Min(FinaleStageCount - 1, FinaleStagesCompleted);
        public const float FinaleTravelSeconds=.9f;
        float _finaleTravelAge;
        public float FinaleTravelProgress => MathUtil.Clamp01(_finaleTravelAge/FinaleTravelSeconds);
        public const float FinaleTurnSeconds=.35f;
        public bool FinaleReadyToWater => !FinaleStarted || _finaleTravelAge>=FinaleTravelSeconds+FinaleTurnSeconds;
        public static (float x,float y) FinaleSide(int stage) => stage==0?(-1.9f,1f):stage==1?(1.9f,.35f):(0f,2.2f);
        public float FinaleStageProgress => FinaleStarted && !_finaleCompleted ? ForceProgress : _finaleCompleted ? 1f : 0f;
        public float FinaleProgress => FinaleStagesCompleted / (float)FinaleStageCount;
        public event Action<int> FinaleStageCompleted;
        bool _finaleAssisted;
        void ConfigureFinaleStage() {
            _stationChannel = FinaleStageIndex == 1 ? (Spec.FinaleFirstChannel == ControlState.Up ? 2 : 1) : (Spec.FinaleFirstChannel == ControlState.Up ? 1 : 2);
            float middle = FinaleStageIndex == 0 ? .40f : FinaleStageIndex == 1 ? .65f : .50f;
            float width = Spec.Difficulty == DifficultyLevel.Gentle ? .34f : Spec.Difficulty == DifficultyLevel.Precise ? .18f : .26f;
            _stationMin = middle - width * .5f; _stationMax = middle + width * .5f;
            _stationProgress = 0f; _stationAttempted=false;_finaleTravelAge=0f;
        }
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
            Flight = new FlightModel(spec.Route, spec.Profile){CorridorHalfHeightAt=spec.CorridorHalfHeightAt};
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

        public void Resume() { if(CurrentMode==RostokMode.Flight)BeginRelease(); IsPaused = false; _gesture.Reset(); _hoverSeconds = 0f; _hoverTarget = -1; }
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
            Time += dt; Result.Time = Time;
            GripForce = ActiveForceChannel == 1 ? signal.Intensity1 : signal.Intensity2;
            switch(signal.State) { case ControlState.Up: Result.Channel1Seconds+=dt; break; case ControlState.Down: Result.Channel2Seconds+=dt; break; case ControlState.Both: Result.BothSeconds+=dt; break; default: Result.RestSeconds+=dt; break; }
            var command = Action3Available ? _gesture.Step(signal.State, dt) : Action3Event.None;
            if(command == Action3Event.Long) { IsPaused=true; Emit(GameEventType.PauseOpened); return; }
            UpdateMissedCapsules();
            for(int i=0;i<FlowerWatered.Length;i++) if(i!=Spec.FinalFlowerIndex && !FlowerWatered[i]&&!_flowerMissed[i]&&Flight.X>Spec.Flowers[i].X+1.4f)
            { _flowerMissed[i]=true; Result.FlowersMissed++; Emit(GameEventType.FlowerMissed,i); }
            if(CurrentMode==RostokMode.Flight && _releaseActive) {
                _releaseAge+=dt; float t=MathUtil.Clamp01(_releaseAge/.9f);t=t*t*(3f-2f*t);
                float center=Spec.Route.CenterAt(Flight.X);
                Flight.Teleport(Flight.X,_releaseY+(center-_releaseY)*t);
                if(_releaseAge>=.9f && (signal.State==ControlState.Rest||_releaseAge>=1.5f)) _releaseActive=false;
            }
            if(CurrentMode==RostokMode.Flight && !_releaseActive) TryAutomaticDock();
            bool stationed=CurrentMode!=RostokMode.Flight;
            if(stationed) {
                _finaleTravelAge+=dt;
                StationAge+=dt; StationIdleSeconds = signal.State == ControlState.Rest ? StationIdleSeconds + dt : 0f;
                if(CurrentMode==RostokMode.Gate) UpdateGateDock(dt);else UpdateStationDock(dt);
                if(StationCycleComplete && (CurrentMode==RostokMode.Gate ? GateDocked : StationDocked)) UpdateStation(signal,dt);
                if(_finaleCompleted) { CompleteLevel(); return; }
            }
            bool freeze=stationed || _releaseActive || signal.State==ControlState.Both;
            Flight.ExternalVerticalVelocity=freeze?0f:ExternalForce();
            Flight.ForwardEnabled=!freeze;
            float distance=UpcomingStationX-Flight.X;
            float target=distance<Profile.ForwardSpeed*2f ? CapsuleSlowSpeedScale+(1f-CapsuleSlowSpeedScale)*MathUtil.Clamp01(distance/(Profile.ForwardSpeed*2f)) : 1f;
            target *= Spec.SpeedScaleAt(Flight.X);
            Flight.ForwardSpeedScale+=(target-Flight.ForwardSpeedScale)*(1f-(float)Math.Exp(-dt/.35f));
            float allowed=Spec.CorridorHalfHeightAt(Flight.X)-FlightModel.RobotRadius;
            Flight.MinY=Spec.Route.CenterAt(Flight.X)-allowed; Flight.MaxY=Spec.Route.CenterAt(Flight.X)+allowed;
            var movement=_movementPolicy.Resolve(signal,Spec.CoContraction);
            if(!freeze && _releaseRamp>0f) {
                _releaseRamp=Math.Max(0f,_releaseRamp-dt);float gain=1f-_releaseRamp/.3f;
                movement=new ProcessedSignal(movement.Intensity1*gain,movement.Intensity2*gain,movement.Active1,movement.Active2,movement.State,movement.Intensity1*gain,movement.Intensity2*gain);
            }
            Flight.Step(freeze?BothSignal:movement,dt);
            foreach(var e in Flight.Events) {
                if(e==FlightEvent.WallBump) {Result.WallBumps++;Emit(GameEventType.WallBump);}
                else if(e==FlightEvent.SeedCollected) {Result.SeedsCollected++;Emit(GameEventType.SeedCollected,Result.SeedsCollected);}
            }
            if(!freeze) UpdateSprinklers(dt);
            if(Flight.Finished && (Spec.FinalFlowerIndex<0||_finaleCompleted)) CompleteLevel();
        }

        void TryAutomaticDock()
        {
            int grip=FindGrip();
            if(grip<0 && IsCapsuleAvailable(0) && Math.Abs(Flight.X-Spec.GripSpots[0].X)<.9f) grip=0;
            if(grip>=0) { float fromX=Flight.X,fromY=Flight.Y; EnterGrip(grip); BeginStation(grip,Spec.GripSpots[grip].X,grip==0,Spec.GripBandMin,Spec.GripBandMax,Spec.GripHoldSeconds); StartStationDock(fromX,fromY,Flight.X,Flight.Y); return; }
            int gate=FindSluice();
            if(gate>=0) { UpdateGateDock(0f); var g=Spec.Sluices[gate]; BeginStation(gate,g.X,gate==0,g.Min,g.Max,g.HoldSeconds); return; }
            for(int i=0;i<FlowerWatered.Length;i++) {
                bool finale=i==Spec.FinalFlowerIndex;
                if(FlowerWatered[i]||_flowerMissed[i]||!(WithinFlower(i)||(i==0||finale)&&Math.Abs(Flight.X-Spec.Flowers[i].X)<.9f)) continue;
                var f=Spec.Flowers[i]; NearbyFlowerIndex=i;
                StartStationDock(Flight.X,Flight.Y,f.X,f.Y+(finale?FinaleHoverOffset:0f));
                if(finale) {FinaleStarted=true;_finaleWaiting=false;}
                SetMode(RostokMode.Water);
                BeginStation(i,f.X,i==0||finale,f.Min,f.Max,finale?Spec.FinaleHoldSeconds:f.HoldSeconds); return;
            }
        }
        void BeginStation(int index,float x,bool first,float min,float max,float hold)
        {
            _stationIndex=index; FirstStation=first; StationAge=StationIdleSeconds=_stationProgress=0f;
            if(CurrentMode==RostokMode.Grip) {
                var spot=Spec.GripSpots[index];
                if(!float.IsNaN(spot.Min)){min=spot.Min;max=spot.Max;}
                _stationChannel=spot.Channel==ControlState.Up?1:2;
            } else if(CurrentMode==RostokMode.Gate) _stationChannel=Spec.Sluices[index].Channel==ControlState.Up?1:2;
            else _stationChannel=Spec.Flowers[index].Channel==ControlState.Up?1:2;
            _leaveArmed=_leaveReleased=false;LastStationBonus=0;LastStationCompletedBed=false;
            ForceBand.Widen(ref min,ref max);
            _stationMin=min;_stationMax=max;_stationHold=hold;_stationClean=true;_stationAttempted=false;
            if(FinaleStarted) ConfigureFinaleStage();
        }

        void UpdateStation(ProcessedSignal signal,float dt)
        {
            if(FinaleStarted&&!FinaleReadyToWater)return;
            float force=ActiveForceChannel==1?signal.Intensity1:signal.Intensity2;
            bool valid=signal.State==(_stationChannel==1?ControlState.Up:ControlState.Down) && force>=ForceBandMin && force<=ForceBandMax;
            if(valid) {StationIdleSeconds=0f;_stationAttempted=true;_stationProgress+=dt;}
            else if(_stationAttempted) {_stationClean=false; if(CurrentMode==RostokMode.Gate)_gateFailed[_stationIndex]=true;}
            if(CurrentMode==RostokMode.Gate) SluiceProgress[_stationIndex]=_stationProgress;
            if(CurrentMode==RostokMode.Water) FlowerProgress[_stationIndex]=FinaleStarted ? (FinaleStagesCompleted + ForceProgress) * _stationHold : _stationProgress;
            bool finaleHelp=FinaleStarted&&StationAge>=20f;
            if(finaleHelp) { _finaleAssisted=true; if(!valid) _stationProgress+=dt; }
            if(StationAge>=20f) {
                if(signal.State!=ControlState.Rest)_leaveArmed=true;
                else if(_leaveArmed)_leaveReleased=true;
            }
            bool timeout=!FinaleStarted&&StationAge>=20.8f&&_leaveReleased;
            if(!timeout && _stationProgress+.00001f<_stationHold)return;
            if(FinaleStarted) {
                FinaleStagesCompleted++;
                Emit(GameEventType.FinaleStageCompleted, FinaleStagesCompleted);
                FinaleStageCompleted?.Invoke(FinaleStagesCompleted);
                if(FinaleStagesCompleted < FinaleStageCount) { ConfigureFinaleStage(); return; }
            }
            LastStationClean=!timeout&&!_finaleAssisted&&StationAge<(FinaleStarted?20f:8f)&&_stationClean;
            if(LastStationClean) {Result.CleanHolds++;Result.Score+=100;}
            int i=_stationIndex;
            if(CurrentMode==RostokMode.Grip) {
                if(timeout) {GripMissed[i]=true;Result.CapsulesMissed++;Emit(GameEventType.CapsuleMissed,i);}
                else {GripTaken[i]=true;Result.SeedsCollected++;Result.SeedsGripped++;
                    if(Spec.GripSpots[i].Golden){LastStationBonus=GoldenSeedBonus;Result.BonusScore+=GoldenSeedBonus;Result.Score+=GoldenSeedBonus;}
                    Emit(GameEventType.SeedCollected,Result.SeedsCollected);Emit(GameEventType.SeedGripped,i);SeedGripped?.Invoke(i);}
                ActiveGripIndex=-1;
            } else if(CurrentMode==RostokMode.Gate) {
                SluiceOpen[i]=true;Result.GatesOpened++; if(LastStationClean)Result.GatesFirstTry++;
                if(timeout) {Result.AssistedStations++;_gateFailed[i]=true;}
                Emit(GameEventType.BandHoldCompleted,_stationHold);Emit(GameEventType.GateOpened);NearbySluiceIndex=-1;_dockedGate=-1;
            } else {
                bool finale=i==Spec.FinalFlowerIndex;
                if(timeout) {_flowerMissed[i]=true;Result.FlowersMissed++;Emit(GameEventType.FlowerMissed,i);}
                else {FlowerWatered[i]=true;FlowerProgress[i]=_stationHold;Result.FlowersWatered++;
                    Result.WateringAccuracy=(Result.WateringAccuracy*(Result.FlowersWatered-1)+(LastStationClean?1f:timeout?0f:.6f))/Result.FlowersWatered;
                    if(_finaleAssisted) Result.AssistedStations++;
                    if(Spec.FlowerBedCount>0 && i==Spec.FlowerBedCount-1) {
                        LastStationCompletedBed=true;
                        for(int bed=0;bed<Spec.FlowerBedCount;bed++)LastStationCompletedBed &= FlowerWatered[bed];
                    }
                    Emit(GameEventType.FlowerWatered,LastStationClean?1f:0f);
                    if(finale) {_finaleCompleted=true;FinaleCompleted?.Invoke();}
                }
                NearbyFlowerIndex=-1;
            }
            LastCompletedChannel=_stationChannel;SetMode(RostokMode.Flight);_stationChannel=0; if(!_finaleCompleted)BeginRelease(LastStationClean);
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
        bool WithinFlower(int i) {float dx=Flight.X-Spec.Flowers[i].X,dy=Flight.Y-Spec.Flowers[i].Y;return dx*dx+dy*dy<=1.05f*1.05f;}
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
