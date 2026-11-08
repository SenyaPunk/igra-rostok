using System;
using System.Collections.Generic;
using Rostok.Core.Meta;

namespace Rostok.Core.Levels
{
    /// <summary>Детерминированная симуляция оранжереи. Все длительности в секундах, силы — 0..1.</summary>
    public sealed class LevelSimulation
    {
        public LevelSpec Spec { get; }
        public FlightModel Flight { get; }
        public DifficultyProfile Profile => Spec.Profile;
        public float Time { get; private set; }
        public LevelMode Mode { get; private set; }
        public bool IsAnchored => ActiveAnchorIndex >= 0;
        public int ActiveAnchorIndex { get; private set; } = -1;
        public bool IsPaused { get; private set; }
        public bool Finished { get; private set; }
        public LevelResult Result { get; } = new LevelResult();
        public float[] SluiceProgress { get; }
        public bool[] SluiceOpen { get; }
        public float[] FlowerProgress { get; }
        public bool[] FlowerWatered { get; }
        public int CurrentCommandIndex { get; private set; }
        public float CommandProgress { get; private set; }
        public float PauseProgress => _pause.HeldSeconds / SignalPauseDetector.HoldSeconds;
        public int NearbySluiceIndex { get; private set; } = -1;
        public int NearbyFlowerIndex { get; private set; } = -1;
        public IReadOnlyList<GameEvent> Events => _events;

        readonly IGameEventSink _sink;
        readonly float _sessionTimeOffset;
        readonly SignalPauseDetector _pause = new SignalPauseDetector();
        readonly List<GameEvent> _events = new List<GameEvent>();
        readonly float[] _sprinklerCooldown, _anchorReachTime, _flowerAccuracy;
        readonly bool[] _anchorSlipped, _gateAttempted, _gateFailed, _flowerMissed;
        bool _previousBoth, _bothIntentional, _bothPaused, _bothCommand, _commandReacted;
        float _bothSeconds, _anchorStarted, _commandClock;

        public LevelSimulation(LevelSpec spec, IGameEventSink sink = null, float sessionTimeOffset = 0f)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            if (spec.Route == null) throw new ArgumentException("У уровня нет маршрута", nameof(spec));
            _sink = sink ?? NullGameEventSink.Instance;
            _sessionTimeOffset = sessionTimeOffset >= 0f && !float.IsInfinity(sessionTimeOffset) ? sessionTimeOffset : 0f;
            Flight = new FlightModel(spec.Route, spec.Profile) { ForwardEnabled = true };
            foreach (var seed in spec.Seeds) Flight.Seeds.Add(new FlightSeed(seed.X, seed.Y));
            SluiceProgress = new float[spec.Sluices.Count]; SluiceOpen = new bool[spec.Sluices.Count];
            FlowerProgress = new float[spec.Flowers.Count]; FlowerWatered = new bool[spec.Flowers.Count];
            _flowerAccuracy = new float[spec.Flowers.Count]; _flowerMissed = new bool[spec.Flowers.Count];
            _sprinklerCooldown = new float[spec.Sprinklers.Count];
            _anchorReachTime = new float[spec.Anchors.Count]; _anchorSlipped = new bool[spec.Anchors.Count];
            for (int i = 0; i < _anchorReachTime.Length; i++) _anchorReachTime[i] = -1f;
            _gateAttempted = new bool[spec.Sluices.Count]; _gateFailed = new bool[spec.Sluices.Count];
            Result.SeedsTotal = spec.Seeds.Count; Result.FlowersTotal = spec.Flowers.Count;
            Emit(GameEventType.LevelStarted);
        }

        public void Resume() { IsPaused = false; _pause.Reset(); _previousBoth = false; _bothSeconds = 0f; }

        public void Step(ProcessedSignal signal, float dt)
        {
            _events.Clear();
            if (!(dt > 0f) || float.IsInfinity(dt) || IsPaused || Finished) return;
            // FlightModel ограничивает шаг 50 мс. Деление сохраняет часы и физику согласованными при просадке FPS.
            float remaining = Math.Min(dt, 1f);
            while (remaining > 0.000001f && !IsPaused && !Finished)
            {
                float slice = Math.Min(0.05f, remaining);
                Tick(signal, slice);
                remaining -= slice;
            }
        }

        void Tick(ProcessedSignal signal, float dt)
        {
            Time += dt; Result.Time = Time;
            int anchor = FindAnchor();
            bool finalStation = AtFinalStation();
            bool both = signal.State == ControlState.Both;
            if (both)
            {
                if (!_previousBoth)
                {
                    _bothSeconds = 0f; _bothIntentional = false; _bothPaused = false; _bothCommand = false;
                }
                _bothSeconds += dt;
                if (!IsAnchored && anchor >= 0)
                {
                    ActiveAnchorIndex = anchor; _anchorStarted = Time; _bothIntentional = true;
                    Result.IntentionalCoActivations++;
                    Emit(GameEventType.AnchorGrab, Math.Max(0f, Time - _anchorReachTime[anchor]));
                }
                if (finalStation && CurrentCommandIndex < Spec.FinalCommands.Count &&
                    Spec.FinalCommands[CurrentCommandIndex].Channel == ControlState.Both) _bothCommand = true;
            }
            else
            {
                if (IsAnchored)
                {
                    Emit(GameEventType.AnchorRelease, Time - _anchorStarted);
                    ActiveAnchorIndex = -1;
                }
                if (_previousBoth && !_bothIntentional && !_bothPaused && !_bothCommand)
                {
                    if (_bothSeconds >= 0.15f - 0.00001f && _bothSeconds <= 0.6f + 0.00001f && !finalStation && InFlowerZone())
                    {
                        Mode = Mode == LevelMode.Flight ? LevelMode.Watering : LevelMode.Flight;
                        Result.IntentionalCoActivations++;
                        Emit(GameEventType.ModeSwitched, Mode == LevelMode.Watering ? 1f : 0f);
                    }
                    else
                    {
                        Result.AccidentalCoActivations++;
                        Emit(GameEventType.CoActivationAccidental, _bothSeconds);
                    }
                }
            }
            _previousBoth = both;
            if (_pause.Step(signal.State, dt, IsAnchored))
            {
                _bothPaused = true; IsPaused = true; Emit(GameEventType.PauseOpened); return;
            }

            float force = ExternalForce();
            if (!IsAnchored && anchor >= 0 && Math.Abs(force) > 0.05f && !_anchorSlipped[anchor])
            {
                _anchorSlipped[anchor] = true; Result.AnchorSlips++; Emit(GameEventType.AnchorSlip);
            }
            NearbySluiceIndex = FindSluice();
            bool atGate = NearbySluiceIndex >= 0;
            if (atGate) UpdateSluice(NearbySluiceIndex, signal, dt);
            UpdateFlowers(signal, dt);
            if (finalStation) UpdateFinal(signal, dt);

            Flight.ExternalVerticalVelocity = IsAnchored || Mode == LevelMode.Watering ? 0f : force;
            Flight.ForwardEnabled = !atGate && !finalStation;
            float allowed = Spec.Profile.CorridorHalfHeight - FlightModel.RobotRadius;
            Flight.MinY = Spec.Route.CenterAt(Flight.X) - allowed;
            Flight.MaxY = Spec.Route.CenterAt(Flight.X) + allowed;
            bool freeze = IsAnchored || Mode == LevelMode.Watering || both;
            ProcessedSignal movement = freeze ? BothSignal : atGate || finalStation ? RestSignal : signal;
            Flight.Step(movement, dt);
            // Ни один шаг не может проскочить сквозь закрытый шлюз.
            for (int i = 0; i < Spec.Sluices.Count; i++)
                if (!SluiceOpen[i] && Flight.X > Spec.Sluices[i].X - 0.55f)
                { Flight.Teleport(Spec.Sluices[i].X - 0.55f, Flight.Y); break; }
            foreach (FlightEvent e in Flight.Events)
            {
                if (e == FlightEvent.WallBump) { Result.WallBumps++; Emit(GameEventType.WallBump); }
                else if (e == FlightEvent.SeedCollected)
                {
                    Result.SeedsCollected++;
                    Emit(GameEventType.SeedCollected, Result.SeedsCollected);
                }
            }
            if (!freeze) UpdateSprinklers(dt);
            if (Flight.Finished)
            {
                Finished = true;
                Result.CalculateStars();
                Emit(GameEventType.LevelCompleted, stars: Result.Stars);
            }
        }

        int FindAnchor()
        {
            int nearest = -1; float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < Spec.Anchors.Count; i++)
            {
                var a = Spec.Anchors[i];
                float dx = Flight.X - a.X, dy = Flight.Y - a.Y;
                float d2 = dx * dx + dy * dy;
                if (d2 <= a.Radius * a.Radius)
                {
                    if (_anchorReachTime[i] < 0f) _anchorReachTime[i] = Time;
                    if (d2 < nearestDistance) { nearestDistance = d2; nearest = i; }
                }
            }
            return nearest;
        }

        bool InFlowerZone()
        {
            foreach (var flower in Spec.Flowers) if (Math.Abs(Flight.X - flower.X) <= 1.8f) return true;
            return false;
        }

        float ExternalForce()
        {
            float force = 0f;
            foreach (var gust in Spec.Gusts)
                if (Flight.X >= gust.StartX && Flight.X <= gust.EndX) force += gust.VelocityAt(Time);
            foreach (var current in Spec.Currents)
                if (Flight.X >= current.StartX && Flight.X <= current.EndX) force += current.Drift;
            return force;
        }

        int FindSluice()
        {
            for (int i = 0; i < Spec.Sluices.Count; i++)
                if (!SluiceOpen[i] && Flight.X >= Spec.Sluices[i].X - 0.65f) return i;
            return -1;
        }

        void UpdateSluice(int index, ProcessedSignal signal, float dt)
        {
            var gate = Spec.Sluices[index];
            float force = gate.Channel == ControlState.Up ? signal.Intensity1 : signal.Intensity2;
            bool valid = signal.State == gate.Channel && force >= gate.Min && force <= gate.Max;
            if (valid)
            {
                _gateAttempted[index] = true; SluiceProgress[index] += dt;
                if (SluiceProgress[index] + 0.00001f >= gate.HoldSeconds)
                {
                    SluiceOpen[index] = true; Result.GatesOpened++;
                    if (!_gateFailed[index]) Result.GatesFirstTry++;
                    Emit(GameEventType.BandHoldCompleted, gate.HoldSeconds); Emit(GameEventType.GateOpened);
                }
            }
            else
            {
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
                bool nearby = Math.Abs(Flight.X - f.X) <= 1.4f && Math.Abs(Flight.Y - f.Y) <= 0.85f;
                if (nearby && !FlowerWatered[i]) NearbyFlowerIndex = i;
                if (FlowerWatered[i] || _flowerMissed[i]) continue;
                if (Time > f.OpenUntil)
                {
                    _flowerMissed[i] = true; Result.FlowersMissed++; Emit(GameEventType.FlowerMissed); continue;
                }
                float force = signal.Intensity1;
                bool valid = Mode == LevelMode.Watering && nearby && f.IsOpen(Time) && signal.State == ControlState.Up &&
                    force >= f.Min && force <= f.Max;
                if (!valid) { FlowerProgress[i] = 0f; _flowerAccuracy[i] = 0f; continue; }
                FlowerProgress[i] += dt;
                float halfWidth = Math.Max(0.001f, (f.Max - f.Min) * 0.5f);
                float accuracy = MathUtil.Clamp01(1f - Math.Abs(force - (f.Min + f.Max) * 0.5f) / halfWidth);
                _flowerAccuracy[i] += accuracy * dt;
                if (FlowerProgress[i] + 0.00001f >= f.HoldSeconds)
                {
                    FlowerWatered[i] = true;
                    float average = MathUtil.Clamp01(_flowerAccuracy[i] / FlowerProgress[i]);
                    Result.WateringAccuracy = (Result.WateringAccuracy * Result.FlowersWatered + average) / (Result.FlowersWatered + 1);
                    Result.FlowersWatered++; Emit(GameEventType.FlowerWatered, average);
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
            float strength = command.Channel == ControlState.Up ? signal.Intensity1 : command.Channel == ControlState.Down ? signal.Intensity2 : 0f;
            bool valid = signal.State == command.Channel && (command.Channel == ControlState.Rest || command.Channel == ControlState.Both ||
                strength >= command.Min && strength <= command.Max);
            if (!valid) { CommandProgress = 0f; return; }
            if (!_commandReacted) { Emit(GameEventType.Reaction, _commandClock); _commandReacted = true; }
            CommandProgress += dt;
            if (CommandProgress + 0.00001f < command.HoldSeconds) return;
            Emit(command.Channel == ControlState.Rest ? GameEventType.RestHoldCompleted : GameEventType.BandHoldCompleted, CommandProgress);
            if (command.Channel == ControlState.Both) { Result.IntentionalCoActivations++; _bothIntentional = true; }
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
