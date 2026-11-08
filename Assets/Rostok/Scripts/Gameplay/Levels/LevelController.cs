using System;
using System.Reflection;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Core.Meta;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Единая сцена трёх комнат: симуляция, подпись, колбы, таблички и блокнот.</summary>
    [RequireComponent(typeof(UiRoot))]
    public sealed class LevelController : MonoBehaviour, IGameEventSink
    {
        public LevelWorldView World;
        public LevelSimulation Simulation => _simulation;
        public LevelSpec Spec => _spec;
        public bool IsPlaying => _phase == Phase.Playing;
        public string PhaseName => _phase.ToString();

        enum Phase { Selection, Playing, Paused, Results }
        const float FixedStep = 0.02f;
        const string PauseHint = "Удержи обе 2 с — пауза";
        static readonly Color Paper = new Color(0.94f, 0.95f, 0.89f);
        static readonly Color Ink = new Color(0.10f, 0.23f, 0.18f);
        static readonly Color Brass = new Color(0.91f, 0.75f, 0.46f);

        UiRoot _ui;
        LessonCaptionView _caption;
        Label _status, _pauseHint;
        VisualElement _topScrim, _legend, _overlay, _notebookPage;
        TagList _choices;
        LevelSpec _spec;
        LevelSimulation _simulation;
        Phase _phase;
        float _accumulator, _hudClock;
        bool _anchorHintShown, _wasAnchored;
        string _lastTask;
        MethodInfo _reachTransform, _reachPosition;

        void Start()
        {
            _ui = GetComponent<UiRoot>();
            if (!World) World = FindFirstObjectByType<LevelWorldView>();
            if (!World)
            {
                Debug.LogError("[Rostok] В сцене Level отсутствует LevelWorldView.");
                return;
            }
            _topScrim = _ui.Scrim(true);
            _ui.Content.Add(_topScrim);
            _caption = new LessonCaptionView();
            _caption.style.maxWidth = 840;
            _ui.Content.Add(_caption);
            _status = new Label { pickingMode = PickingMode.Ignore };
            _status.style.position = Position.Absolute;
            _status.style.right = 200;
            _status.style.top = 32;
            _status.style.maxWidth = 680;
            _status.style.unityTextAlign = TextAnchor.UpperRight;
            _status.style.fontSize = 25;
            _status.style.color = Paper;
            _ui.Content.Add(_status);
            _pauseHint = new Label(PauseHint) { pickingMode = PickingMode.Ignore };
            _pauseHint.style.position = Position.Absolute;
            _pauseHint.style.left = 200;
            _pauseHint.style.bottom = 54;
            _pauseHint.style.fontSize = 22;
            _pauseHint.style.color = Brass;
            _ui.Content.Add(_pauseHint);
            _legend = MainMenuScreen.Legend("выше", "ниже", "удержи — выбрать");
            _ui.Content.Add(_legend);

            Time.timeScale = 1f;
            if (LevelSession.ShowSelection) ShowSelection();
            else BeginLevel(LevelSession.SelectedId);
        }

        void ShowSelection()
        {
            _phase = Phase.Selection;
            SetToastVisible(true);
            _spec = LevelCatalog.Create("seed-hall", RostokApp.Instance.Settings.Difficulty, LevelSession.Adaptation);
            World.Build(_spec, _spec.Profile);
            CacheReachMethods();
            RostokApp.Instance.Audio.PlayMusic("music_garden_bluebonnet");
            RostokApp.Instance.Signals.NavigationSuspended = false;
            RostokApp.Instance.Signals.ResetAll();
            _legend.style.display = DisplayStyle.Flex;
            _status.style.display = DisplayStyle.None;
            _pauseHint.style.display = DisplayStyle.None;
            _caption.ShowMessage("Оранжерея", "Три комнаты. Каждая тренирует своё движение.");
            _caption.ShowHint("Короткий сигнал меняет табличку. Удержание выбирает.");
            var signs = World.LevelSigns;
            if (!signs)
            {
                _ui.Toast("Таблички комнат не назначены в сцене");
                return;
            }
            var pointer = signs.GetComponent<MenuSignPointerInput>();
            if (pointer) pointer.enabled = false;
            signs.SelectionChanged += ShowSelectionCaption;
            signs.Message += (message, co) => _ui.Toast(message, co);
            signs.SetVisible(true);
            signs.Build(LevelSelection.Entries());
            LevelStars.AttachToSigns(signs);
            int selected = LevelProgress.IndexOf(LevelSession.SelectedId);
            signs.Select(Mathf.Max(0, selected));
            World.FollowCamera?.Follow(World.Point(0f, 2.4f));
        }

        void ShowSelectionCaption(MenuEntry entry)
        {
            int index = World.LevelSigns.Index;
            if (index >= LevelCatalog.Ids.Count)
            {
                _caption.ShowMessage("Оранжерея", "Прогресс сохранён. Можно вернуться в меню.");
                return;
            }
            var spec = LevelCatalog.Create(LevelCatalog.Ids[index], RostokApp.Instance.Settings.Difficulty, LevelSession.Adaptation);
            _caption.ShowMessage(spec.Title, entry.Enabled ? spec.Objective : entry.DisabledReason);
            _caption.ShowHint(entry.Enabled ? $"{LevelProgress.StarText(spec.Id)}  ·  около трёх минут" : "Заверши комнаты по порядку");
        }

        /// <summary>Используется сценой и сценариями DebugCapture без изменения сохранённого прогресса.</summary>
        public void DebugBeginLevel(string id)
        {
            LevelSession.SelectedId = id;
            LevelSession.ShowSelection = false;
            BeginLevel(id);
        }

        void BeginLevel(string id)
        {
            _overlay?.RemoveFromHierarchy();
            _overlay = null;
            _choices = null;
            _phase = Phase.Playing;
            SetToastVisible(true);
            _spec = LevelCatalog.Create(id, RostokApp.Instance.Settings.Difficulty, LevelSession.Adaptation);
            _accumulator = 0f;
            _hudClock = 0f;
            _anchorHintShown = false;
            _wasAnchored = false;
            _lastTask = null;
            World.Build(_spec, _spec.Profile);
            World.LevelSigns?.SetVisible(false);
            CacheReachMethods();
            _simulation = new LevelSimulation(_spec, this, RostokApp.Instance.SessionTime);
            var app = RostokApp.Instance;
            app.Signals.NavigationSuspended = true;
            app.Signals.ResetAll();
            app.Audio.PlayMusic("music_garden_bluebonnet");
            app.Audio.Play("level_open");
            _caption.style.display = DisplayStyle.Flex;
            _topScrim.style.display = DisplayStyle.Flex;
            _legend.style.display = DisplayStyle.None;
            _status.style.display = DisplayStyle.Flex;
            _pauseHint.style.display = DisplayStyle.Flex;
            _caption.ShowMessage(_spec.Title, _spec.Objective);
            _caption.ShowHint(PauseHint);
            UpdateHud();
            SyncVisuals(0f);
        }

        void Update()
        {
            if (!World || _caption == null) return;
            var hub = RostokApp.Instance.Signals;
            if (_phase == Phase.Selection)
            {
                World.LevelSigns?.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
                return;
            }
            if (_phase == Phase.Paused || _phase == Phase.Results)
            {
                _choices?.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
                SyncVisuals(Time.unscaledDeltaTime);
                return;
            }
            if (_simulation == null) return;
            _accumulator += Mathf.Min(Time.deltaTime, 0.2f);
            while (_accumulator >= FixedStep && !_simulation.Finished && !_simulation.IsPaused)
            {
                _simulation.Step(hub.Current, FixedStep);
                _accumulator -= FixedStep;
            }
            if (_simulation.Finished) ShowResults();
            else if (_simulation.IsPaused) ShowPause();
            _hudClock -= Time.deltaTime;
            if (_hudClock <= 0f) { UpdateHud(); _hudClock = 0.1f; }
            SyncVisuals(Time.deltaTime);
        }

        void UpdateHud()
        {
            if (_simulation == null || _phase != Phase.Playing) return;
            var sim = _simulation;
            var f = sim.Flight;
            var result = sim.Result;
            _status.text = $"{Clock(sim.Time)}   ·   Семена {result.SeedsCollected}/{result.SeedsTotal}   ·   Касания {result.WallBumps}";
            _caption.SetProgress(f.X / Mathf.Max(1f, _spec.Route.Length));
            _ui.Gauges.SetBand(ControlState.Rest, 0f, 0f);
            string task = null;
            string hint = PauseHint;
            float taskProgress = -1f;

            if (sim.IsAnchored)
            {
                task = "Росток держится за крюк";
                hint = "Держи обе мышцы, пока порыв не стихнет. Затем расслабься.";
            }
            else
            {
                for (int i = 0; i < _spec.Sluices.Count; i++)
                {
                    var gate = _spec.Sluices[i];
                    if (!sim.SluiceOpen[i] && gate.X - f.X < 5f && gate.X >= f.X - 1f)
                    {
                        task = $"Шлюз {i + 1}: удержи канал {(gate.Channel == ControlState.Up ? 1 : 2)}";
                        hint = $"Сила {BandPercent(gate.Channel, gate.Min)}–{BandPercent(gate.Channel, gate.Max)}% · {gate.HoldSeconds:0.0} с без выхода из полосы";
                        ShowForceBand(gate.Channel, gate.Min, gate.Max);
                        taskProgress = sim.SluiceProgress[i] / gate.HoldSeconds;
                        break;
                    }
                }
                if (task == null)
                    for (int i = 0; i < _spec.Flowers.Count; i++)
                    {
                        var flower = _spec.Flowers[i];
                        if (!sim.FlowerWatered[i] && Mathf.Abs(flower.X - f.X) < 5f && sim.Time <= flower.OpenUntil)
                        {
                            bool open = sim.Time >= flower.OpenFrom;
                            task = sim.Mode == LevelMode.Watering ? "Режим: полив" : "Цветок рядом: переключи режим";
                            hint = sim.Mode == LevelMode.Flight
                                ? "Обе мышцы на 0,15–0,6 с, затем расслабься. Снова так же, чтобы лететь."
                                : open ? $"Канал 1: сила {BandPercent(ControlState.Up, flower.Min)}–{BandPercent(ControlState.Up, flower.Max)}% · окно ещё {Mathf.Max(0f, flower.OpenUntil - sim.Time):0.0} с"
                                    : $"Раскроется через {flower.OpenFrom - sim.Time:0.0} с. Держи высоту.";
                            if (sim.Mode == LevelMode.Watering) ShowForceBand(ControlState.Up, flower.Min, flower.Max);
                            taskProgress = sim.FlowerProgress[i] / flower.HoldSeconds;
                            break;
                        }
                    }
                if (task == null && _spec.FinalCommands.Count > 0 && f.X >= _spec.FinishX - 1.6f && sim.CurrentCommandIndex < _spec.FinalCommands.Count)
                {
                    var command = _spec.FinalCommands[sim.CurrentCommandIndex];
                    string channel = command.Channel == ControlState.Up ? "Канал 1" : command.Channel == ControlState.Down ? "Канал 2" : command.Channel == ControlState.Both ? "Обе мышцы" : "Покой";
                    task = $"Большое растение: {sim.CurrentCommandIndex + 1}/{_spec.FinalCommands.Count}";
                    hint = $"{channel} · {command.HoldSeconds:0.0} с";
                    if (command.Channel == ControlState.Up || command.Channel == ControlState.Down)
                    {
                        hint += $" · сила {BandPercent(command.Channel, command.Min)}–{BandPercent(command.Channel, command.Max)}%";
                        ShowForceBand(command.Channel, command.Min, command.Max);
                    }
                    taskProgress = sim.CommandProgress / command.HoldSeconds;
                }
            }
            if (task == null && f.X >= _spec.FinishX - 4f)
            {
                task = "Приёмник впереди";
                hint = "Выровняй Ростка по точкам маршрута и расслабь обе мышцы.";
            }
            if (!_anchorHintShown && _spec.Anchors.Count > 0 && _spec.Anchors[0].X - f.X < 6f)
            {
                _anchorHintShown = true;
                _ui.Toast("Напряги обе мышцы у крюка — Росток зацепится", false, 5f);
            }
            if (task == null)
            {
                task = sim.Mode == LevelMode.Watering ? "Режим: полив" : _spec.Title;
                hint = sim.Mode == LevelMode.Watering ? "Обе мышцы на 0,15–0,6 с, затем расслабься, чтобы лететь." : _spec.Objective;
            }
            if (task != _lastTask)
            {
                _caption.ShowMessage(task, hint);
                _lastTask = task;
            }
            else
            {
                var instruction = _caption.Q<Label>(className: "caption__text");
                if (instruction != null) instruction.text = hint;
            }
            if (taskProgress >= 0f) _caption.SetProgress(taskProgress);
        }

        void SyncVisuals(float dt)
        {
            if (_simulation == null || _phase == Phase.Selection) return;
            var sim = _simulation;
            World.Sync(sim, dt);
            bool quiet = _phase == Phase.Results || _phase == Phase.Paused;
            var signal = RostokApp.Instance.Signals.Current;
            if (World.Robot)
            {
                var state = quiet || sim.IsAnchored ? ControlState.Rest : signal.State;
                World.Robot.Apply(World.Point(sim.Flight.X, sim.Flight.Y), quiet ? 0f : sim.Flight.VerticalVelocity,
                    state, quiet ? 0f : signal.ActiveIntensity, Mathf.Max(dt, 0.0001f));
                if (sim.IsAnchored)
                {
                    var target = World.AnchorTarget(sim.ActiveAnchorIndex);
                    if (target)
                    {
                        if (_reachTransform != null) _reachTransform.Invoke(World.Robot, new object[] { target });
                        else if (_reachPosition != null) _reachPosition.Invoke(World.Robot, new object[] { target.position });
                        else World.Robot.SetReach(1f); // После merge RobotRig.SetReachTarget получает точку этого крюка.
                    }
                    World.Robot.Grip(true);
                }
                else if (_wasAnchored)
                {
                    if (_reachTransform != null) _reachTransform.Invoke(World.Robot, new object[] { null });
                    World.Robot.SetReach(0f);
                    World.Robot.Grip(false);
                }
            }
            _wasAnchored = sim.IsAnchored;
            World.FollowCamera?.Follow(World.Point(sim.Flight.X, sim.Flight.Y));
            RostokApp.Instance.Audio.SetLoop("thruster_loop", quiet || sim.IsAnchored ? 0f : 0.10f + signal.ActiveIntensity * 0.22f,
                0.9f + signal.ActiveIntensity * 0.3f);
        }

        void CacheReachMethods()
        {
            _reachTransform = typeof(RobotRig).GetMethod("SetReachTarget", new[] { typeof(Transform) });
            _reachPosition = typeof(RobotRig).GetMethod("SetReachTarget", new[] { typeof(Vector3) });
        }

        public void Emit(GameEvent gameEvent)
        {
            // Настенные часы сессии включают отдых в паузе; локальные окна симуляции его не учитывают.
            gameEvent.Time = RostokApp.Instance.SessionTime;
            RostokApp.Instance.EventSink.Emit(gameEvent);
            switch (gameEvent.Type)
            {
                case GameEventType.WallBump: RostokApp.Instance.Audio.Play("wall_bump", 0.6f); Vibrate(); break;
                case GameEventType.AnchorGrab: RostokApp.Instance.Audio.Play("ui_confirm", 0.8f); Vibrate(); _ui?.Toast("Крюк держит Ростка"); break;
                case GameEventType.AnchorRelease: RostokApp.Instance.Audio.Play("ui_back", 0.5f); break;
                case GameEventType.AnchorSlip: _ui?.Toast("У крюка держи обе мышцы, чтобы переждать порыв", true); break;
                case GameEventType.SeedCollected: RostokApp.Instance.Audio.Play("seed_chime"); break;
                case GameEventType.GateOpened: RostokApp.Instance.Audio.Play("lesson_step"); _ui?.Toast("Шлюз открыт"); break;
                case GameEventType.ModeSwitched: RostokApp.Instance.Audio.Play("ui_toggle"); _ui?.Toast(gameEvent.Value > 0f ? "Режим: полив. Канал 1 задаёт силу." : "Режим: полёт"); break;
                case GameEventType.FlowerWatered: RostokApp.Instance.Audio.Play("bloom_success", 0.7f); _ui?.Toast("Цветок полит"); break;
                case GameEventType.FlowerMissed: _ui?.Toast("Окно цветка закрыто. Продолжай к следующему."); break;
            }
        }

        void ShowPause()
        {
            if (_phase != Phase.Playing) return;
            _phase = Phase.Paused;
            _accumulator = 0f;
            Time.timeScale = 0f;
            BeginNotebook("Пауза", "Расслабь мышцы. Продолжай, когда будешь готов.", out var page);
            _choices = new TagList(_ui);
            _choices.Add("Продолжить", "Вернуться в комнату", Resume);
            _choices.Add("Ещё раз", "Начать эту комнату заново", () => LevelSession.Open(_spec.Id));
            _choices.Add("В меню", "Вернуться к выбору комнат", LevelSession.OpenSelection);
            page.Add(_choices.Container);
            CompleteNotebook();
        }

        void Resume()
        {
            _overlay?.RemoveFromHierarchy();
            _overlay = null;
            _choices = null;
            Time.timeScale = 1f;
            _simulation.Resume();
            _accumulator = 0f;
            _phase = Phase.Playing;
            SetToastVisible(true);
            RostokApp.Instance.Signals.ResetAll();
            RostokApp.Instance.Signals.NavigationSuspended = true;
            _caption.style.display = DisplayStyle.Flex;
            _topScrim.style.display = DisplayStyle.Flex;
            _pauseHint.style.display = DisplayStyle.Flex;
            _status.style.display = DisplayStyle.Flex;
        }

        void ShowResults()
        {
            if (_phase == Phase.Results) return;
            _phase = Phase.Results;
            var result = _simulation.Result;
            LevelProgress.Complete(_spec.Id, result.Stars);
            RostokApp.Instance.Audio.Play("deliver_success");
            World.Robot?.Celebrate();
            BeginNotebook("Комната завершена", _spec.Title + "   ·   " + LevelProgress.StarText(result.Stars) + "   ·   " + Clock(result.Time), out var page);
            page.Add(LevelStars.Badge(result.Stars));
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.style.flexDirection = FlexDirection.Row;
            var figures = new VisualElement { pickingMode = PickingMode.Ignore };
            figures.style.flexGrow = 1f;
            figures.style.flexBasis = 0f;
            figures.style.marginRight = 36;
            AddMetric(figures, $"{result.SeedsCollected}/{result.SeedsTotal}", "семян собрано");
            AddMetric(figures, result.WallBumps.ToString(), "касаний стены");
            if (_spec.Sluices.Count > 0) AddMetric(figures, $"{result.GatesFirstTry}/{_spec.Sluices.Count}", "шлюзов с первой попытки");
            if (_spec.Flowers.Count > 0) AddMetric(figures, $"{result.FlowersWatered}/{result.FlowersTotal} · {Percent(result.WateringAccuracy)}%", "цветов полито · точность силы");
            AddMetric(figures, $"{result.IntentionalCoActivations} / {result.AccidentalCoActivations}", "намеренных / случайных сокращений обеих мышц");
            if (result.WetHits > 0) AddMetric(figures, result.WetHits.ToString(), "попаданий под струю");
            body.Add(figures);
            _choices = new TagList(_ui);
            _choices.Container.style.flexGrow = 1f;
            _choices.Container.style.flexBasis = 0f;
            int index = LevelProgress.IndexOf(_spec.Id);
            bool hasNext = index + 1 < LevelCatalog.Ids.Count;
            _choices.Add("Дальше", hasNext ? "Следующая комната" : "Вернуться к комнатам", hasNext ? (Action)(() => LevelSession.Open(LevelCatalog.Ids[index + 1])) : LevelSession.OpenSelection);
            _choices.Add("Ещё раз", "Повторить эту комнату", () => LevelSession.Open(_spec.Id));
            _choices.Add("В меню", "Главное меню", () => SceneManager.LoadScene("MainMenu"));
            body.Add(_choices.Container);
            page.Add(body);
            CompleteNotebook();
        }

        void SetToastVisible(bool visible)
        {
            var toast = _ui.Root.Q<Label>("toast");
            if (toast != null) toast.style.visibility = visible ? Visibility.Visible : Visibility.Hidden;
        }

        void BeginNotebook(string title, string lede, out VisualElement page)
        {
            SetToastVisible(false);
            var hub = RostokApp.Instance.Signals;
            hub.NavigationSuspended = false;
            hub.ResetAll();
            _caption.style.display = DisplayStyle.None;
            _topScrim.style.display = DisplayStyle.None;
            _pauseHint.style.display = DisplayStyle.None;
            _status.style.display = DisplayStyle.None;
            _overlay?.RemoveFromHierarchy();
            _overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _overlay.AddToClassList("scrim--full");
            page = new VisualElement { pickingMode = PickingMode.Ignore };
            page.AddToClassList("notebook");
            _notebookPage = page;
            page.style.left = Length.Percent(11f);
            page.style.right = Length.Percent(11f);
            page.style.width = StyleKeyword.Auto;
            page.style.top = Length.Percent(8f);
            page.style.bottom = Length.Percent(8f);
            page.style.paddingLeft = 60;
            page.style.paddingRight = 55;
            page.style.paddingTop = 36;
            var heading = new Label(title) { pickingMode = PickingMode.Ignore };
            heading.AddToClassList("notebook__title");
            heading.style.fontSize = 48;
            heading.style.color = Ink;
            var description = new Label(lede) { pickingMode = PickingMode.Ignore };
            description.AddToClassList("notebook__lede");
            description.style.marginBottom = 24;
            page.Add(heading);
            page.Add(description);
            _overlay.Add(page);
            _ui.Content.Add(_overlay);
        }

        void CompleteNotebook()
        {
            var hint = new Label("Канал 1 коротко: выше · канал 2 коротко: ниже · удержание: выбрать") { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("notebook__hint");
            _notebookPage.Add(hint);
            // Меню этой сцены принимает только сигналы; площадки колб остаются эмулятором.
            DisablePicking(_overlay);
            _choices.Select(0);
        }

        static void DisablePicking(VisualElement element)
        {
            element.pickingMode = PickingMode.Ignore;
            foreach (var child in element.Children()) DisablePicking(child);
        }

        static void AddMetric(VisualElement parent, string value, string caption)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.marginBottom = 16;
            var number = new Label(value) { pickingMode = PickingMode.Ignore };
            number.style.color = Ink;
            number.style.fontSize = 35;
            var label = new Label(caption) { pickingMode = PickingMode.Ignore };
            label.style.color = Ink;
            label.style.fontSize = 21;
            label.style.whiteSpace = WhiteSpace.Normal;
            row.Add(number);
            row.Add(label);
            parent.Add(row);
        }

        void ShowForceBand(ControlState channel, float min, float max)
        {
            _ui.Gauges.SetBand(channel, Amplitude(channel, min), Amplitude(channel, max));
        }

        int BandPercent(ControlState channel, float intensity) => Percent(Amplitude(channel, intensity));

        static float Amplitude(ControlState channel, float intensity)
        {
            var channels = RostokApp.Instance.Settings.Channels;
            float threshold = channel == ControlState.Down ? channels.Threshold2 : channels.Threshold1;
            float off = threshold - channels.Hysteresis;
            return Mathf.Clamp01(off + intensity * (1f - off));
        }

        static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
        static int Percent(float value) => Mathf.RoundToInt(Mathf.Clamp01(value) * 100f);

        static void Vibrate()
        {
#if UNITY_ANDROID || UNITY_IOS
            if (RostokApp.Instance.Settings.Accessibility.Vibration) Handheld.Vibrate();
#endif
        }

        void OnDisable()
        {
            Time.timeScale = 1f;
            if (RostokApp.Instance) RostokApp.Instance.Audio.SetLoop("thruster_loop", 0f);
        }
    }
}
