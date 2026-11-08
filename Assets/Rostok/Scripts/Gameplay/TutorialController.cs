using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Core.Meta;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Обучающий уровень «Тренировочная оранжерея».
    /// Шаги 1–6 проходят на месте (Росток парит у стартового причала), шаг 7 — полёт по коридору
    /// с доставкой семени в приёмник. Затем — итоги и выбор сложности 3D-табличками с рекомендацией по метрикам.
    /// Визуальные объекты (робот, кольцо цели, семена, приёмник, коридор, таблички) назначает сцена.
    /// </summary>
    [RequireComponent(typeof(UiRoot))]
    public sealed class TutorialController : MonoBehaviour
    {
        [Header("Сцена")]
        public RobotRig Robot;
        public Transform TargetMarker;
        public GameObject SeedPrefab;
        [Tooltip("Маленькое семя, которое Росток несёт в клешне после первого подбора.")]
        public GameObject CarriedSeedPrefab;
        public Transform Receiver;
        public CorridorView Corridor;
        public FollowCamera Camera;
        [Tooltip("Таблички выбора сложности в конце коридора (3 шт.).")]
        public SignMenu DifficultySigns;

        [Header("Геометрия (м)")]
        public float StationY = 2.4f;
        public float StationMinY = 0.9f;
        public float StationMaxY = 4.3f;

        enum Phase { Intro, Lesson, LessonDone, Results, Difficulty, Paused }
        Phase _phase = Phase.Intro;
        Phase _beforePause;

        UiRoot _ui;
        LessonCaptionView _caption;
        VisualElement _scrimTop;
        TutorialRunner _tutorial;
        FlightModel _flight;
        TrainingMetrics _metrics;
        DifficultyProfile _profile;
        readonly List<GameObject> _seedObjects = new List<GameObject>();
        GameObject _carried;
        float _doneTimer;
        VisualElement _overlay;
        TagList _pauseList;
        DifficultyLevel _recommended;
        float _lessonClock;
        readonly SignalPauseDetector _signalPause = new SignalPauseDetector();

        static FlightRoute DeliveryRoute(float y0) => new FlightRoute(new[]
        {
            (0f, y0), (3.5f, y0), (7.5f, 3.6f), (11.5f, 3.6f), (15.5f, 1.6f), (19.5f, 1.6f), (23.5f, 2.6f), (26f, 2.6f)
        });

        void Start()
        {
            _ui = GetComponent<UiRoot>();
            var app = RostokApp.Instance;
            app.Audio.PlayMusic("music_tutorial_forgetmenot");
            _profile = DifficultyProfile.For(DifficultyLevel.Gentle); // обучение всегда на мягком уровне
            _metrics = new TrainingMetrics();
            _tutorial = new TutorialRunner();

            _flight = new FlightModel(DeliveryRoute(StationY), _profile) { ForwardEnabled = false, MinY = StationMinY, MaxY = StationMaxY };
            _flight.Teleport(0f, StationY);

            _scrimTop = _ui.Scrim(true);
            _ui.Content.Add(_scrimTop);
            _caption = new LessonCaptionView();
            _ui.Content.Add(_caption);
            _caption.ShowMessage("Тренировочная оранжерея",
                "Росток слушается двух мышц: первая поднимает, вторая опускает. Удержи любую мышцу, чтобы начать.");
            if (TargetMarker) TargetMarker.gameObject.SetActive(false);
            if (Corridor) Corridor.Hide();
            if (DifficultySigns) DifficultySigns.SetVisible(false);
            var pauseHint = new Label("Удержи обе 2 с — пауза") { pickingMode = PickingMode.Ignore };
            pauseHint.style.position = Position.Absolute;
            pauseHint.style.left = 30;
            pauseHint.style.bottom = 66;
            pauseHint.style.fontSize = 16;
            pauseHint.style.color = new Color(.88f, .9f, .82f);
            _ui.Content.Add(pauseHint);
            app.Signals.NavigationSuspended = false;
            SyncVisuals(0f);
        }

        void Update()
        {
            var app = RostokApp.Instance;
            var hub = app.Signals;
            float dt = Time.deltaTime;

            if (_phase != Phase.Paused && _phase != Phase.Results && _phase != Phase.Difficulty &&
                _signalPause.Step(hub.Current.State, Time.unscaledDeltaTime))
            {
                app.EventSink.Emit(GameEvent.Of(GameEventType.PauseOpened, app.SessionTime, levelId: "tutorial", difficulty: DifficultyLevel.Gentle));
                TogglePause();
            }

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) TogglePause(); // Android «назад» приходит как Escape

            switch (_phase)
            {
                case Phase.Intro:
                    if (hub.NavThisFrame == NavEvent.Confirm) BeginLessons();
                    else if (hub.NavThisFrame == NavEvent.CoActivation) _ui.Toast("Для начала хватит одной мышцы.", true);
                    _caption.SetProgress(hub.Navigator.HoldProgress);
                    break;

                case Phase.Lesson:
                    StepLesson(hub.Current, dt);
                    break;

                case Phase.LessonDone:
                    _flight.Step(hub.Current, dt);
                    _doneTimer -= dt;
                    if (_doneTimer <= 0f) NextLesson();
                    break;

                case Phase.Results:
                    if (hub.NavThisFrame == NavEvent.Confirm) { app.Audio.Play("ui_confirm"); ShowDifficulty(); }
                    break;

                case Phase.Difficulty:
                    DifficultySigns.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
                    break;

                case Phase.Paused:
                    _pauseList?.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
                    break;
            }
            SyncVisuals(dt);
        }

        void BeginLessons()
        {
            RostokApp.Instance.Audio.Play("level_open");
            RostokApp.Instance.Signals.NavigationSuspended = true;
            _tutorial.Begin(_flight.Y);
            ShowLesson();
            _phase = Phase.Lesson;
        }

        void ShowLesson()
        {
            var l = _tutorial.Current;
            _lessonClock = 0f;
            _caption.Show(_tutorial.Index, _tutorial.Lessons.Count, l.Title, l.Instruction);
            _ui.Gauges.SetBand(l.Kind == LessonKind.HoldBand ? l.Channel : ControlState.Rest, _profile.BandMin, _profile.BandMax);
            if (TargetMarker)
            {
                bool show = l.Kind == LessonKind.ReachHeight;
                TargetMarker.gameObject.SetActive(show);
                if (show) TargetMarker.position = WorldPoint(_flight.X + 0.15f, _tutorial.TargetY);
            }
            if (l.Kind == LessonKind.Deliver) StartDelivery();
        }

        void StartDelivery()
        {
            _flight = new FlightModel(DeliveryRoute(_flight.Y), _profile) { FinishTolerance = 0.6f };
            _flight.Teleport(0f, _flight.Route.CenterAt(0f));
            foreach (var (x, y) in new[] { (6.5f, 3.1f), (11.5f, 3.6f), (17.5f, 1.6f) }) _flight.Seeds.Add(new FlightSeed(x, y));
            foreach (var go in _seedObjects) Destroy(go);
            _seedObjects.Clear();
            if (SeedPrefab)
                foreach (var s in _flight.Seeds) _seedObjects.Add(Instantiate(SeedPrefab, WorldPoint(s.X, s.Y), Quaternion.identity));
            if (Receiver) Receiver.position = WorldPoint(_flight.Route.Length + 0.9f, _flight.Route.CenterAt(_flight.Route.Length) - 0.9f);
            if (Corridor) Corridor.Show(_flight.Route, _profile.CorridorHalfHeight, transform.position);
        }

        void StepLesson(ProcessedSignal s, float dt)
        {
            var app = RostokApp.Instance;
            var l = _tutorial.Current;
            _lessonClock += dt;
            _metrics.Step(s, dt, _profile.BandMin, _profile.BandMax);
            _flight.Step(s, dt);

            foreach (var e in _flight.Events)
            {
                switch (e)
                {
                    case FlightEvent.WallBump: app.Audio.Play("wall_bump", 0.6f); _metrics.WallBumps++; Vibrate(); break;
                    case FlightEvent.SeedCollected:
                        app.Audio.Play("seed_chime");
                        if (_carried == null && CarriedSeedPrefab && Robot) { _carried = Instantiate(CarriedSeedPrefab); Robot.Carry(_carried); }
                        break;
                    case FlightEvent.CoActivationStarted:
                        if (l.Kind != LessonKind.CoActivationDemo) _ui.Toast("Обе мышцы сразу: Росток замер. Расслабь одну.", true);
                        app.Audio.Play("coactivation_soft", 0.8f);
                        break;
                }
            }
            for (int i = 0; i < _seedObjects.Count && i < _flight.Seeds.Count; i++)
                if (_flight.Seeds[i].Collected && _seedObjects[i].activeSelf) _seedObjects[i].SetActive(false);

            TutorialEvent te;
            if (l.Kind == LessonKind.Deliver)
            {
                te = TutorialEvent.LessonProgress;
                _caption.SetProgress(_flight.X / _flight.Route.Length * 0.9f + _flight.FinishRest / _profile.DeliverRestSeconds * 0.1f);
                foreach (var e in _flight.Events) if (e == FlightEvent.Delivered) te = _tutorial.CompleteDelivery();
                if (_lessonClock > TutorialRunner.HintDelay * 2f) _caption.ShowHint(l.Hint);
            }
            else
            {
                te = _tutorial.Step(s, _flight.Y, dt, _profile);
                _caption.SetProgress(_tutorial.Progress);
                if (te == TutorialEvent.HintShown) _caption.ShowHint(l.Hint);
            }

            if (te == TutorialEvent.LessonCompleted)
            {
                if (_tutorial.LastReaction.HasValue) _metrics.AddReaction(_tutorial.LastReaction.Value);
                app.Audio.Play(l.Kind == LessonKind.Deliver ? "bloom_success" : "lesson_complete");
                Robot?.Celebrate();
                if (l.Kind == LessonKind.Deliver)
                {
                    var seed = Robot ? Robot.Release() : null;
                    if (seed) Destroy(seed, 0.6f);
                    if (Receiver) Receiver.SendMessage("Bloom", SendMessageOptions.DontRequireReceiver);
                }
                _caption.ShowDone(l.Praise);
                if (TargetMarker) TargetMarker.gameObject.SetActive(false);
                _doneTimer = l.Kind == LessonKind.Deliver ? 2.8f : l.Kind == LessonKind.CoActivationDemo ? 3.4f : 1.8f;
                _phase = Phase.LessonDone;
            }
        }

        void NextLesson()
        {
            var e = _tutorial.Advance(_flight.Y);
            if (e == TutorialEvent.Finished) { ShowResults(); return; }
            ShowLesson();
            _phase = Phase.Lesson;
        }

        void ShowResults()
        {
            _phase = Phase.Results;
            RostokApp.Instance.Signals.NavigationSuspended = false;
            _ui.Gauges.SetBand(ControlState.Rest, 0, 0);
            _recommended = _metrics.Recommend();
            _caption.style.display = DisplayStyle.None;
            _scrimTop.style.display = DisplayStyle.None;

            _overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _overlay.AddToClassList("scrim--full");
            var box = new VisualElement(); box.AddToClassList("results");
            var t = new Label("Первое семя посажено"); t.AddToClassList("results__title");
            var lede = new Label("Так прошла первая тренировка. Эти показатели игра будет сравнивать от занятия к занятию.");
            lede.AddToClassList("results__lede");
            var figures = new VisualElement(); figures.AddToClassList("figures");
            figures.Add(Figure(_metrics.IsolationPercent.HasValue ? $"{_metrics.IsolationPercent}%" : "—", "мышцы работали раздельно, без совместного сокращения"));
            figures.Add(Figure(_metrics.ForceControlPercent.HasValue ? $"{_metrics.ForceControlPercent}%" : "—", "времени сила сигнала была в целевой зоне"));
            figures.Add(Figure(_metrics.AverageReaction.HasValue ? $"{_metrics.AverageReaction:0.0} с" : "—", "средняя реакция на новое задание"));
            figures.Add(Figure($"{_flight.Seeds.FindAll(x => x.Collected).Count}/{_flight.Seeds.Count}", "семян собрано по пути"));
            var next = new Label("Удержи любую мышцу — выберем темп следующих тренировок."); next.AddToClassList("results__next");
            box.Add(t); box.Add(lede); box.Add(figures); box.Add(next);
            _overlay.Add(box);
            _ui.Content.Add(_overlay);

            var p = RostokApp.Instance.Progress;
            p.TutorialCompleted = true;
            p.SessionsPlayed++;
            p.TotalSeeds += _flight.Seeds.FindAll(x => x.Collected).Count;
            if (_metrics.IsolationPercent.HasValue) p.BestIsolation = Mathf.Max(p.BestIsolation, _metrics.IsolationPercent.Value);
            RostokApp.Instance.SaveProgress();
        }

        static VisualElement Figure(string value, string label)
        {
            var s = new VisualElement(); s.AddToClassList("figure");
            var v = new Label(value); v.AddToClassList("figure__value");
            var l = new Label(label); l.AddToClassList("figure__label");
            s.Add(v); s.Add(l);
            return s;
        }

        void ShowDifficulty()
        {
            _phase = Phase.Difficulty;
            _ui.Root.AddToClassList("difficulty-screen");
            _overlay?.RemoveFromHierarchy();
            _overlay = null;
            _scrimTop.style.display = DisplayStyle.Flex;
            _caption.style.display = DisplayStyle.Flex;
            var rec = DifficultyProfile.For(_recommended);
            _caption.ShowMessage("Какой темп выбрать?",
                $"По итогам обучения подходит «{rec.Title}». Сложность меняет ширину коридора, скорость и строгость к силе сигнала. Её можно сменить в настройках в любой день — например, когда мышцы устали.");

            var entries = new List<MenuEntry>();
            for (int i = 0; i < 3; i++)
            {
                var lvl = (DifficultyLevel)i;
                var prof = DifficultyProfile.For(lvl);
                entries.Add(new MenuEntry { Label = prof.Title, Note = lvl == _recommended ? "рекомендуем" : null, OnConfirm = () => PickDifficulty(lvl) });
            }
            DifficultySigns.SetVisible(true);
            DifficultySigns.SelectionChanged += e => _ui.Toast(DescriptionOf(e.Label));
            DifficultySigns.Message += (text, co) => _ui.Toast(text, co);
            DifficultySigns.Build(entries);
            DifficultySigns.Select((int)_recommended);
        }

        static string DescriptionOf(string title)
        {
            for (int i = 0; i < 3; i++) { var p = DifficultyProfile.For((DifficultyLevel)i); if (p.Title == title) return p.Description; }
            return "";
        }

        void PickDifficulty(DifficultyLevel level)
        {
            var app = RostokApp.Instance;
            app.Settings.Difficulty = level;
            app.SaveSettings();
            SceneManager.LoadScene("MainMenu");
        }

        void TogglePause()
        {
            var hub = RostokApp.Instance.Signals;
            _signalPause.Reset();
            if (_phase == Phase.Paused)
            {
                _overlay?.RemoveFromHierarchy();
                _overlay = null;
                _phase = _beforePause;
                hub.NavigationSuspended = _phase == Phase.Lesson || _phase == Phase.LessonDone;
                Time.timeScale = 1f;
                return;
            }
            if (_phase == Phase.Results || _phase == Phase.Difficulty) return;
            _beforePause = _phase;
            _phase = Phase.Paused;
            Time.timeScale = 0f;
            hub.ResetAll();
            hub.NavigationSuspended = false;
            _overlay = new VisualElement();
            _overlay.AddToClassList("screen");
            _overlay.Add(_ui.Scrim(false));
            var page = new VisualElement(); page.AddToClassList("notebook"); page.style.bottom = StyleKeyword.Auto;
            var margin = new VisualElement(); margin.AddToClassList("notebook__margin");
            var t = new Label("Пауза"); t.AddToClassList("notebook__title");
            var l = new Label("Отдохни столько, сколько нужно. Усталость мышц — нормальная часть тренировки."); l.AddToClassList("notebook__lede");
            _pauseList = new TagList(_ui);
            _pauseList.Add("Продолжить", null, TogglePause);
            _pauseList.Add("Начать обучение заново", null, () => { Time.timeScale = 1f; SceneManager.LoadScene(SceneManager.GetActiveScene().name); });
            _pauseList.Add("В главное меню", null, () => { Time.timeScale = 1f; SceneManager.LoadScene("MainMenu"); });
            page.Add(margin); page.Add(t); page.Add(l); page.Add(_pauseList.Container);
            _overlay.Add(page);
            _ui.Content.Add(_overlay);
            _pauseList.Select(0);
            DisablePausePicking(_overlay);
        }

        static void DisablePausePicking(VisualElement element)
        {
            element.pickingMode = PickingMode.Ignore;
            foreach (var child in element.Children()) DisablePausePicking(child);
        }

        void OnDisable() { Time.timeScale = 1f; }

        Vector3 WorldPoint(float x, float y) => transform.position + new Vector3(x, y, 0f);

        void SyncVisuals(float dt)
        {
            var s = RostokApp.Instance.Signals.Current;
            bool menuDrivesRobot = _phase == Phase.Difficulty;
            bool quiet = _phase == Phase.Results || _phase == Phase.Paused;
            if (Robot && !menuDrivesRobot)
                Robot.Apply(WorldPoint(_flight.X, _flight.Y), _flight.VerticalVelocity, quiet ? ControlState.Rest : s.State, s.ActiveIntensity, Mathf.Max(dt, Time.unscaledDeltaTime));
            if (Camera) Camera.Follow(Robot ? Robot.transform.position : WorldPoint(_flight.X, _flight.Y));
            RostokApp.Instance.Audio.SetLoop("thruster_loop", quiet ? 0f : 0.12f + 0.25f * s.ActiveIntensity, 0.9f + 0.3f * s.ActiveIntensity);
        }

        void Vibrate()
        {
#if UNITY_ANDROID || UNITY_IOS
            if (RostokApp.Instance.Settings.Accessibility.Vibration) Handheld.Vibrate();
#endif
        }
    }
}
