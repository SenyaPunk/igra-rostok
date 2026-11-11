using System.Collections.Generic;
using Rostok.Core;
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
    public sealed partial class TutorialController : MonoBehaviour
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
        float _doneTimer;
        VisualElement _overlay, _overlayScrim;
        TagList _pauseList, _resultsList;
        readonly NotebookBackInput _pauseInput = new NotebookBackInput();
        bool _resultsSaved;
        DifficultyLevel _recommended;
        float _lessonClock;
        Button _pauseButton;
        readonly CoContractionResolver _coContraction = new CoContractionResolver();
        NotebookBackRing _pauseRing;
        float _bigCelebrateIn = -1f;
        Transform _receiverSocket;
        Vector3 _resultsHover;
        bool _bandGestureShown, _startRelease, _heightReached;
        Label _success;

        static FlightRoute DeliveryRoute(float y0, float startX=0f) => new FlightRoute(new[]
        {
            (startX, y0), (startX+3.5f, y0), (startX+7.5f, 3.6f), (startX+11.5f, 3.6f), (startX+15.5f, 1.6f), (startX+19.5f, 1.6f), (startX+23.5f, 2.6f), (startX+26f, 2.6f)
        });

        void Start()
        {
            _ui = GetComponent<UiRoot>();
            var app = RostokApp.Instance;
            app.Audio.PlayMusic("music_tutorial_forgetmenot");
            _profile = DifficultyProfile.For(DifficultyLevel.Gentle); // обучение всегда на мягком уровне
            _metrics = app.Host.Active ? app.Host.Metrics : new TrainingMetrics();
            _tutorial = new TutorialRunner { MinTargetY = StationMinY + 0.35f, MaxTargetY = StationMaxY - 0.35f, GripBandMin = .35f, GripBandMax = .7f };

            _flight = new FlightModel(DeliveryRoute(StationY), _profile) { ForwardEnabled = false, MinY = StationMinY, MaxY = StationMaxY };
            _flight.Teleport(0f, StationY);

            _scrimTop = _ui.AddScrim(true);
            if (TargetMarker && !TargetMarker.GetComponent<TargetPulse>()) TargetMarker.gameObject.AddComponent<TargetPulse>();
            _caption = new LessonCaptionView();
            _ui.Content.Add(_caption);
            _caption.ShowMessage("Тренировочная оранжерея",
                ControlTerms.Current.IntroText);
            if (TargetMarker) TargetMarker.gameObject.SetActive(false);
            if (Corridor) Corridor.Hide();
            if (DifficultySigns) DifficultySigns.SetVisible(false);
            // На iPhone нет системной кнопки «назад», поэтому на сенсорных устройствах есть своя кнопка паузы.
            // Это системная функция, а не управление игрой: полёт по-прежнему только сигналами.
            if (_ui.TouchInput)
            {
                _pauseButton = new Button() { text = "Пауза" };
                _pauseButton.AddToClassList("pause-button");
                _ui.Safe.Add(_pauseButton);
                _pauseButton.RegisterCallback<PointerDownEvent>(e=>{e.StopImmediatePropagation();TogglePause();});
            }
            _pauseRing = new NotebookBackRing();
            _pauseRing.style.position = Position.Absolute;
            _pauseRing.style.width = _pauseRing.style.height = 36;
            _pauseRing.style.top = 66; _pauseRing.style.right = 20;
            _pauseRing.style.display = DisplayStyle.None;
            _ui.Safe.Add(_pauseRing);
            app.Signals.NavigationSuspended = false;
            SyncVisuals(0f);
        }

        void Update()
        {
            var app = RostokApp.Instance;
            var hub = app.Signals;
            _pauseButton?.BringToFront();
            float dt = Time.deltaTime;
            if (hub.Connection.Paused) { SyncVisuals(0f); return; }

            if (_phase != Phase.Paused && _phase != Phase.Results && _phase != Phase.Difficulty)
            {
                bool pauseDemonstrationReady=true;
                if (_pauseInput.Step(app.Settings.HasAction3 && pauseDemonstrationReady ? hub.Current.State : ControlState.Rest, Time.unscaledDeltaTime, UiRoot.BackPressedThisFrame))
                { _tutorial?.MarkPauseOpened(); TogglePause(); SyncVisuals(0f); return; }
            }
            if (_pauseRing != null)
            {
                // The first second belongs to the short mode command; show pause only after that.
                float pauseProgress = Mathf.Clamp01((_pauseInput.Progress - .5f) * 2f);
                _pauseRing.Progress = pauseProgress;
                if(_phase!=Phase.Paused&&_pauseInput.Progress>0) _ui.Notify(ControlTerms.Current.PauseStarting,"hold",.15f,_pauseInput.Progress);
                _pauseRing.style.display = _phase != Phase.Paused && pauseProgress > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            }

            switch (_phase)
            {
                case Phase.Intro:
                    if (hub.Current.State==ControlState.Up||hub.Current.State==ControlState.Down) BeginLessons();
                    else if (hub.CoachThisFrame != CoachCue.None) _ui.Toast(ControlTerms.Current.IntroBothToast, true);
                    _caption.SetProgress(hub.Navigator.HoldProgress);
                    break;

                case Phase.Lesson:
                    StepLesson(hub.Current, dt);
                    break;

                case Phase.LessonDone:
                    // Feedback owns the pose: a held phone input must not fight the station reset.
                    _flight.Step(new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0), dt);
                    bool settling = SettleBeforeNext(dt);
                    if (_bigCelebrateIn >= 0f)
                    {
                        _bigCelebrateIn -= dt;
                        if (_bigCelebrateIn < 0f) { Robot?.Celebrate(true); app.Audio.Play("bloom_success"); }
                    }
                    _doneTimer -= dt;
                    if (_doneTimer <= 0f && !settling && !(Robot && Robot.IsCelebrating)) NextLesson();
                    break;

                case Phase.Results:
                    _resultsList?.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
                    break;

                case Phase.Difficulty:
                    TickDifficulty();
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
            _tutorial.Begin(_flight.Y, RostokApp.Instance.Host.Command?.lesson);
            _startRelease=true;
            ShowLesson();
            _phase = Phase.Lesson;
        }

        void ShowLesson()
        {
            var l = _tutorial.Current;
            ClearTrainingGrip();
            ClearStrengthRings();
            if (l.Kind == LessonKind.Grip)
            {
                _flight.Teleport(0f, StationY);
                ShowTrainingGrip();
            }
            _heightReached=false;
            _success?.RemoveFromHierarchy(); _success=null;
            _coContraction.Reset();
            _lessonClock = 0f;
            _caption.Show(_tutorial.Index, _tutorial.Lessons.Count, l.Title + (!string.IsNullOrEmpty(l.SecondInstruction) ? " · 1/2" : ""), l.Instruction, l.Id);
            _tutorial.MinimumPresentationSeconds=0f;
            _ui.Gauges.SetPrecisionMode(l.Kind == LessonKind.Grip || l.Kind == LessonKind.HoldBand || l.Kind == LessonKind.StrengthFlight);
            _ui.Gauges.SetBand(l.Kind == LessonKind.Grip ? ControlState.Down : l.Kind == LessonKind.HoldBand ? l.Channel : ControlState.Rest,
                l.Kind == LessonKind.Grip ? _tutorial.GripBandMin : _profile.BandMin,
                l.Kind == LessonKind.Grip ? _tutorial.GripBandMax : _profile.BandMax);
            RostokApp.Instance.Signals.Coach.Enabled = l.Kind != LessonKind.Grip;
            if (TargetMarker)
            {
                bool show = l.Kind == LessonKind.ReachHeight;
                TargetMarker.gameObject.SetActive(show);
                if (show) TargetMarker.position = WorldPoint(_flight.X + 0.15f, _tutorial.TargetY);
            }
            if (l.Kind == LessonKind.HoldBand && _ui.TouchInput && !_bandGestureShown)
            {
                _bandGestureShown = true;
                _caption.ShowHint(HintFor(l));
                _ui.Gauges.ShowTouchSlide(l.Channel);
            }
            if (l.Kind == LessonKind.StrengthFlight) StartStrengthFlight();
            if (l.Kind == LessonKind.Deliver) StartDelivery();
        }

        void StartDelivery()
        {
            // The transverse closing wall must not block the view beyond the receiver.
            var scenery=GameObject.Find("Conservatory corridor");
            if(scenery) foreach(Transform part in scenery.transform)
            {
                bool closingModule=part.name=="16-wall-base"||part.name=="15-window-wall"||part.name=="14-greenhouse-arch";
                if(closingModule && Mathf.Abs(part.localPosition.x-37f)<.3f && Mathf.Abs(Mathf.DeltaAngle(part.localEulerAngles.y,90f))<1f)
                    part.gameObject.SetActive(false);
            }
            float startX=_flight.X;
            _flight = new FlightModel(DeliveryRoute(_flight.Y,startX), _profile) { FinishTolerance = 0.6f };
            _flight.Teleport(startX, _flight.Route.CenterAt(startX));
            foreach (var (x, y) in new[] { (6.5f, 3.1f), (11.5f, 3.6f), (17.5f, 1.6f) }) _flight.Seeds.Add(new FlightSeed(startX+x, y));
            foreach (var go in _seedObjects) Destroy(go);
            _seedObjects.Clear();
            if (SeedPrefab)
                foreach (var s in _flight.Seeds) _seedObjects.Add(Instantiate(SeedPrefab, WorldPoint(s.X, s.Y), Quaternion.identity));
            if (Receiver)
            {
                Receiver.position = WorldPoint(_flight.Route.Length + 0.9f, _flight.Route.CenterAt(_flight.Route.Length) - 0.9f);
                foreach (var t in Receiver.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("SOCKET_SeedTarget")) _receiverSocket = t;
                if (_receiverSocket == null) _receiverSocket = Receiver;
            }
            if (Corridor) Corridor.Show(_flight.Route, _profile.CorridorHalfHeight, transform.position, DifficultyLevel.Gentle, firstDelivery: true);
        }

        void StepLesson(ProcessedSignal s, float dt)
        {
            var app = RostokApp.Instance;
            var l = _tutorial.Current;
            _lessonClock += dt;
            if(_startRelease) {
                _caption.ShowHint("Отпусти руку — начнём");
                if(s.State!=ControlState.Rest)return;
                _startRelease=false;_caption.ShowHint("Теперь ты");
            }
            if (l.Kind == LessonKind.Grip)
            {
                // Mode commands are intentional; score grip force in the same units as the second gauge.
                var measured = s.State == ControlState.Both ? new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0)
                    : new ProcessedSignal(s.Intensity1, s.Intensity2, s.Active1, s.Active2, s.State, s.Intensity1, s.Intensity2);
                _metrics.Step(measured, dt, _tutorial.GripBandMin, _tutorial.GripBandMax);
                _flight.Step(new ProcessedSignal(0, 0, false, false, ControlState.Rest, 0, 0), dt);
            }
            else
            {
                _metrics.Step(s, dt, _profile.BandMin, _profile.BandMax);
                bool canFly=l.Kind==LessonKind.Deliver||l.Kind==LessonKind.ReachHeight;
                var movement=canFly && !_heightReached?s:new ProcessedSignal(0,0,false,false,ControlState.Both,0,0);
                _flight.Step(canFly?_coContraction.Resolve(movement, app.Settings.IsPattern ? CoContractionMode.Stand : app.Settings.CoContraction):movement, dt);
            }

            if(l.Kind==LessonKind.ReachHeight) {
                if(!_heightReached && (System.Math.Abs(_flight.Y-_tutorial.TargetY)<.2f || (l.Channel==ControlState.Up?_flight.Y>_tutorial.TargetY:_flight.Y<_tutorial.TargetY))) _heightReached=true;
                if(_heightReached)_caption.ShowHint("Отпусти — Росток зависнет");
            }
            foreach (var e in _flight.Events)
            {
                switch (e)
                {
                    case FlightEvent.WallBump: app.Audio.Play("wall_bump", 0.6f); _metrics.WallBumps++; Corridor?.NotifyTouch(_flight.X, _flight.Y); Vibrate(); break;
                    case FlightEvent.SeedCollected:
                        app.Audio.Play("seed_chime");
                        _storedTrainingSeeds++;
                        break;
                }
            }
            for (int i = 0; i < _seedObjects.Count && i < _flight.Seeds.Count; i++)
                if (_flight.Seeds[i].Collected && _seedObjects[i].activeSelf) _seedObjects[i].SetActive(false);
            if (l.Kind == LessonKind.Deliver)
            {
                AimClaw();
                if(_flight.X>=_flight.Route.Length-3f) {
                    _caption.ShowHint("Опусти Ростка в приёмник");
                    if(TargetMarker){TargetMarker.gameObject.SetActive(true);TargetMarker.position=WorldPoint(_flight.Route.Length,_flight.Route.CenterAt(_flight.Route.Length));}
                }
                Corridor?.UpdateFlight(_flight.X, _flight.Y, dt);
                _metrics.StepCorridor(_flight.Y, _flight.Route.CenterAt(_flight.X),
                    _profile.CorridorHalfHeight - FlightModel.RobotRadius, dt);
            }
            app.Signals.Coach.Enabled = l.Kind != LessonKind.Grip;
            var cue = app.Signals.CoachThisFrame;
            if (l.Kind != LessonKind.Grip && cue != CoachCue.None) { _ui.Toast(CoActivationCoach.TextFor(cue), true); app.Audio.Play("coactivation_soft", 0.8f); }

            TutorialEvent te;
            if (l.Kind == LessonKind.Deliver)
            {
                te = TutorialEvent.LessonProgress;
                _caption.SetProgress(_flight.X / _flight.Route.Length * 0.9f + _flight.FinishRest / _profile.DeliverRestSeconds * 0.1f);
                foreach (var e in _flight.Events) if (e == FlightEvent.Delivered) te = _tutorial.CompleteDelivery();
                if (_lessonClock > TutorialRunner.HintDelay * 2f) _caption.ShowHint(HintFor(l));
            }
            else
            {
                bool secondHalf = _tutorial.BandSecondHalf;
                int ringsBefore=_tutorial.StrengthFlight?.RingsPassed??-1;
                te = _tutorial.Step(s, _flight.Y, dt, _profile);
                if(l.Kind==LessonKind.StrengthFlight) { MoveStrengthFlight(dt); if(ringsBefore!=_tutorial.StrengthFlight.RingsPassed && !_tutorial.StrengthFlight.Finished) { app.Audio.Play("seed_chime",.35f); Robot?.CelebrateSparks?.Emit(5); ShowStrengthRing(); } }
                if (l.Kind==LessonKind.HoldBand && !secondHalf && _tutorial.BandSecondHalf)
                {
                    _caption.Show(_tutorial.Index, _tutorial.Lessons.Count, l.Title + " · 2/2", l.Instruction, l.Id);
                    _ui.Gauges.SetBand(l.Channel, _profile.BandMin, _profile.BandMax);
                    if (_ui.TouchInput) _ui.Gauges.ShowTouchSlide(l.Channel);
                }
                if (l.Kind == LessonKind.Grip) TickTrainingGrip(te);
                _caption.SetProgress(_tutorial.Progress);
                if (te == TutorialEvent.HintShown) _caption.ShowHint(l.Kind == LessonKind.Grip && _tutorial.GripActive ? ControlTerms.Current.GripForceHint : HintFor(l));
            }

            if (te == TutorialEvent.LessonCompleted)
            {
                app.Host.CompleteLesson(l.Id);
                if (l.Kind == LessonKind.Deliver) app.Host.CompleteLevel("tutorial");
                if (_tutorial.LastReaction.HasValue) _metrics.AddReaction(_tutorial.LastReaction.Value);
                app.Audio.Play(l.Kind == LessonKind.Deliver ? "seed_chime" : "lesson_complete", .45f);
                if (l.Kind == LessonKind.Deliver)
                {
                    // Собранные семена сдаются в приёмник; в полёте клешня свободна.
                    if (Robot) { Robot.SetReachTarget(null, 0f); Robot.Grip(false); }
                    StartCoroutine(DeliverTrainingSeeds());
                    if (Receiver) Receiver.SendMessage("Bloom", SendMessageOptions.DontRequireReceiver);
                    _bigCelebrateIn = 0.55f;
                }
                else
                {
                    if (l.Kind == LessonKind.Grip) TakeTrainingSeed();
                    Robot?.Celebrate(false);
                }
                _caption.ShowQuietDone();
                Robot?.CelebrateSparks?.Emit(12);
                if (TargetMarker) TargetMarker.gameObject.SetActive(false);
                _doneTimer = .8f;
                _phase = Phase.LessonDone;
            }
        }

        /// <summary>
        /// В полёте клешня оживает: на подлёте к семени тянется к нему (раскрыв пальцы), у финиша — к приёмнику.
        /// </summary>
        void AimClaw()
        {
            if (!Robot) return;
            Vector3? target = null; float weight = 0f;
            foreach (var seed in _flight.Seeds)
            {
                if (seed.Collected) continue;
                float dx = seed.X - _flight.X;
                if (dx < -0.2f || dx > 1.8f) continue;
                float dist = Mathf.Sqrt(dx * dx + (seed.Y - _flight.Y) * (seed.Y - _flight.Y));
                float w = Mathf.Clamp01(1f - dist / 1.8f);
                if (w > weight) { weight = w; target = WorldPoint(seed.X, seed.Y); }
            }
            if (target == null && _receiverSocket && _flight.Route.Length - _flight.X < 2.5f)
            {
                weight = Mathf.Clamp01(1f - (_flight.Route.Length - _flight.X) / 2.5f) * 0.8f;
                target = _receiverSocket.position;
            }
            Robot.SetReachTarget(target, weight);
        }

        /// <summary>
        /// Перед уроками «Вверх»/«Вниз» нужен запас высоты: если Росток завис слишком высоко (или низко),
        /// он плавно возвращается к стартовой высоте, пока на экране похвала за прошлый урок. true — ещё в пути.
        /// </summary>
        bool SettleBeforeNext(float dt)
        {
            int ni = _tutorial.Index + 1;
            if (ni >= _tutorial.Lessons.Count) return false;
            var next = _tutorial.Lessons[ni];
            if(next.Kind==LessonKind.StrengthFlight) { float y=Mathf.MoveTowards(_flight.Y,StationY+TutorialBandFlight.StartHeight,2.2f*dt);_flight.Teleport(_flight.X,y);return Mathf.Abs(y-StationY-TutorialBandFlight.StartHeight)>.002f; }
            if (next.Kind != LessonKind.ReachHeight) return false;
            const float margin = 0.35f;
            float home = TutorialRunner.ReachStartY(_flight.Y, next.TargetOffset, StationMinY + margin, StationMaxY - margin);
            if (Mathf.Abs(_flight.Y - home) <= .002f) return false;
            _flight.Teleport(_flight.X, Mathf.MoveTowards(_flight.Y, home, 2.2f * dt));
            return true;
        }

        string HintFor(Lesson l) => _ui != null && _ui.TouchInput && !string.IsNullOrEmpty(l.TouchHint) ? l.TouchHint : l.Hint;

        void NextLesson()
        {
            var e = _tutorial.Advance(_flight.Y);
            if (e == TutorialEvent.Finished) { ShowResults(); return; }
            ShowLesson();
            _phase = Phase.Lesson;
        }

        void ShowResults()
        {
            _success?.RemoveFromHierarchy();_success=null;
            _overlay?.RemoveFromHierarchy();
            _overlayScrim?.RemoveFromHierarchy();
            _ui.Root.RemoveFromClassList("difficulty-screen");
            if (DifficultySigns) DifficultySigns.SetVisible(false);
            RostokApp.Instance.Signals.Navigator.WaitForRelease();
            _phase = Phase.Results;
            RostokApp.Instance.Signals.NavigationSuspended = false;
            _ui.Gauges.SetPrecisionMode(false);
            _ui.Gauges.SetBand(ControlState.Rest, 0, 0);
            _recommended = _metrics.Recommend();
            _caption.style.display = DisplayStyle.None;
            _scrimTop.style.display = DisplayStyle.None;

            _overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _overlay.AddToClassList("screen");
            _overlayScrim = _ui.AddScrim(UiRoot.ScrimSide.Full);
            _overlayScrim.AddToClassList("scrim--results");
            if (Corridor) Corridor.Hide();
            var box = new VisualElement(); box.AddToClassList("results");
            var t=new Label("Обучение пройдено");t.AddToClassList("results__title");
            var lede=new Label("Все упражнения получились");lede.AddToClassList("results__lede");
            _resultsList=new TagList(_ui);
            _resultsList.Add("Дальше",null,ShowDifficulty);_resultsList.SelectFirstContent();
            box.Add(t);box.Add(lede);box.Add(_resultsList.Container);
            _overlay.Add(box);
            _ui.Content.Add(_overlay);

            if (_resultsSaved) return;
            _resultsSaved = true;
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

        void TogglePause()
        {
            _tutorial?.ResetModeCommand();
            var hub = RostokApp.Instance.Signals;
            if (_phase == Phase.Paused)
            {
                _ui.ClearRobotChoice();
                _overlay?.RemoveFromHierarchy();
                _overlayScrim?.RemoveFromHierarchy();
                _overlayScrim = null;
                _overlay = null;
                _phase = _beforePause;
                _caption.style.display = DisplayStyle.Flex;
                _scrimTop.style.display = DisplayStyle.Flex;
                _pauseInput.Reset();
                hub.Navigator.WaitForRelease();
                hub.NavigationSuspended = _phase == Phase.Lesson || _phase == Phase.LessonDone;
                Time.timeScale = 1f;
                return;
            }
            if (_phase == Phase.Results || _phase == Phase.Difficulty) return;
            _tutorial?.MarkPauseOpened();
            _beforePause = _phase;
            _phase = Phase.Paused;
            _caption.style.display = DisplayStyle.None;
            _scrimTop.style.display = DisplayStyle.None;
            Time.timeScale = 0f;
            hub.ResetAll();
            hub.NavigationSuspended = false;
            _overlay = new VisualElement();
            _overlay.AddToClassList("screen");
            _overlayScrim = _ui.AddScrim(false);
            var page = new VisualElement(); page.AddToClassList("notebook");
            page.style.left=Length.Percent(26);page.style.right=Length.Percent(26);page.style.top=Length.Percent(18);page.style.bottom=Length.Percent(18);page.style.rotate=new Rotate(0);
            var margin = new VisualElement(); margin.AddToClassList("notebook__margin");
            var t = new Label("Пауза"); t.AddToClassList("notebook__title");
            var l = new Label(ControlTerms.Current.PauseText); l.AddToClassList("notebook__lede");
            _pauseList = new TagList(_ui, true);
            _pauseList.SetBackAction(TogglePause); _pauseList.AddPlay("Продолжить", TogglePause);
            _pauseList.Add("Начать обучение заново", null, () => { Time.timeScale = 1f; SceneManager.LoadScene(SceneManager.GetActiveScene().name); });
            _pauseList.Add("В главное меню", null, () => { Time.timeScale = 1f; SceneManager.LoadScene("MainMenu"); });
            var hint = new Label(ControlTerms.Current.MenuHint + "\n" + ControlTerms.Current.BackHint);
            hint.AddToClassList("notebook__hint");
            page.Add(margin); page.Add(t); page.Add(l); page.Add(_pauseList.Container); page.Add(hint);
            _overlay.Add(page);
            _ui.Content.Add(_overlay);
            _pauseList.SelectFirstContent();
        }

        void OnDisable() { Time.timeScale = 1f; }

        Vector3 WorldPoint(float x, float y) => transform.position + new Vector3(x, y, 0f);

        void SyncVisuals(float dt)
        {
            if (_phase == Phase.Difficulty) { SyncDifficultyPreview(); return; }
            var s = RostokApp.Instance.Signals.Current;
            bool inGrip = _phase == Phase.Lesson && _tutorial.Current?.Kind == LessonKind.Grip && _tutorial.GripActive;
            bool inBand=_phase==Phase.Lesson&&(_tutorial.Current?.Kind==LessonKind.HoldBand || _tutorial.Current?.Kind==LessonKind.StrengthFlight);
            int forceChannel=inGrip?2:inBand?(_tutorial.Current.Channel==ControlState.Up?1:2):0;
            _ui.Gauges.SetForceContext(forceChannel,forceChannel>0?ControlTerms.HoldBand(forceChannel):null);
            _ui.Gauges.SetStrengthDirections(_phase==Phase.Lesson && _tutorial.Current?.Kind==LessonKind.StrengthFlight);
            bool menuDrivesRobot = false;
            bool quiet = _phase != Phase.Lesson || (_tutorial.Current?.Kind != LessonKind.ReachHeight && _tutorial.Current?.Kind != LessonKind.Deliver && _tutorial.Current?.Kind != LessonKind.StrengthFlight);
            // Move clear of the planted flower after the victory before displaying results.
            Vector3 hoverTarget = Vector3.zero;
            _resultsHover = Vector3.Lerp(_resultsHover, hoverTarget, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
            if (Robot && !menuDrivesRobot)
            {
                var shownState = _phase==Phase.Lesson||_phase==Phase.Intro?s.State:ControlState.Rest;
                // Match the room palette, with the active grip taking precedence over flight signals.
                var eyeState=(_phase==Phase.Lesson||_phase==Phase.Intro)?s.State:ControlState.Rest;
                var glow = eyeState == ControlState.Down ? new Color(1f, .66f, .18f)
                    : eyeState == ControlState.Up ? new Color(111f/255f, 211f/255f, 176f/255f)
                    : eyeState == ControlState.Both ? new Color(.65f, .55f, .82f)
                    : new Color(.44f, .83f, .69f);
                Robot.SetModeGlow(glow);
                Robot.InputFrozen=quiet;
                float shownVelocity = _phase==Phase.Lesson && _tutorial.Current?.Kind==LessonKind.StrengthFlight
                    ? _tutorial.StrengthFlight.VerticalVelocity : _flight.VerticalVelocity;
                Robot.Apply(WorldPoint(_flight.X, _flight.Y) + _resultsHover, shownVelocity, shownState, quiet?0f:s.ActiveIntensity, Mathf.Max(dt, Time.unscaledDeltaTime));
            }
            if (Camera)
            {
                Vector3 robotPosition = Robot ? Robot.transform.position : WorldPoint(_flight.X, _flight.Y);
                Camera.Follow(robotPosition);
                bool victory = _phase == Phase.LessonDone && _tutorial.Current?.Kind == LessonKind.Deliver && Robot && Robot.IsCelebrating && _bigCelebrateIn < 0f;
                Camera.SetCelebration(victory && !RostokApp.Instance.Settings.Accessibility.ReduceMotion,
                    WorldPoint(_flight.X, _flight.Y), _receiverSocket ? _receiverSocket.position : Receiver ? Receiver.position : robotPosition);
            }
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
