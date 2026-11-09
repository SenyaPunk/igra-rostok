using System;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Core.Meta;
using Rostok.Runtime;
using Rostok.UI;
using Rostok.UI.Hints;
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

        enum Phase { Selection, Intro, Finale, Playing, Paused, Results, Details, SessionResults }
        const float FixedStep = 0.02f;
        string PauseHint => LevelSession.Action3Available ? ControlTerms.Current.PauseHint : "Пауза: кнопка или системное «назад»";
        static readonly Color Paper = new Color(0.94f, 0.95f, 0.89f);
        static readonly Color Ink = new Color(0.10f, 0.23f, 0.18f);
        static readonly Color Brass = new Color(0.91f, 0.75f, 0.46f);

        UiRoot _ui;
        LessonCaptionView _caption;
        Label _status, _pauseHint, _seedCount;
        VisualElement _seedHud;
        VisualElement _topScrim, _legend, _overlay, _notebookPage;
        readonly List<Texture2D> _readabilityTextures = new List<Texture2D>();
        TagList _choices;
        LevelSpec _spec;
        LevelSimulation _simulation;
        Phase _phase;
        float _accumulator, _hudClock, _idleSeconds;
        bool _wasGripping;
        VisualElement _pauseRing;
        Button _pauseButton;
        readonly NotebookBackInput _selectionBack = new NotebookBackInput();
        SessionResult _metaResult;
        bool _resultRecorded, _finalePending;
        ProgressBar _mechanicProgress;

        void Start()
        {
            _ui = GetComponent<UiRoot>();
            if (!World) World = FindFirstObjectByType<LevelWorldView>();
            if (!World)
            {
                Debug.LogError("[Rostok] В сцене Level отсутствует LevelWorldView.");
                return;
            }
            // Keep the corridor and obstacles visible at the frame edges.
            // Text has its own backing instead of stacked full-height dark curtains.
            foreach (var item in _ui.Root.Query<VisualElement>(className: "scrim--right").ToList()) item.RemoveFromHierarchy();
            foreach (var item in _ui.Root.Query<VisualElement>(className: "scrim--bottom").ToList()) item.RemoveFromHierarchy();
            _topScrim = ReadabilityScrim("levels-scrim-top", false, false, 180, .05f, .12f);
            _ui.Content.Add(_topScrim);
            foreach (var label in _ui.Gauges.Query<Label>().ToList()) BackLabel(label);
            foreach (var tube in _ui.Gauges.Query<VisualElement>(className: "gauge__tube").ToList())
            {
                tube.style.backgroundColor = new Color(.035f,.10f,.08f,.72f);
                tube.style.borderTopColor = Paper; tube.style.borderBottomColor = Paper;
                tube.style.borderLeftColor = Paper; tube.style.borderRightColor = Paper;
            }
            _caption = new LessonCaptionView();
            var captionHint = _caption.Q<Label>(className: "caption__hint");
            captionHint.style.backgroundColor = new Color(.035f,.095f,.075f,.96f);
            captionHint.style.paddingTop = 6; captionHint.style.paddingBottom = 6;
            captionHint.style.paddingRight = 12; captionHint.style.alignSelf = Align.FlexStart;
            _caption.style.maxWidth = 760;
            BackLabel(_caption.Q<Label>(className: "caption__title"));
            BackLabel(_caption.Q<Label>(className: "caption__text"));
            _ui.Content.Add(_caption);
            _status = new Label { pickingMode = PickingMode.Ignore };
            _status.style.position = Position.Absolute;
            _status.style.right = 200;
            _status.style.top = 88;
            _status.style.maxWidth = 680;
            _status.style.unityTextAlign = TextAnchor.UpperRight;
            _status.style.fontSize = 22;
            _status.style.color = Paper;
            BackLabel(_status);
            _ui.Content.Add(_status);
            _seedHud = new VisualElement { pickingMode = PickingMode.Ignore };
            _seedHud.style.position = Position.Absolute;
            _seedHud.style.right = 200;
            _seedHud.style.top = 28;
            _seedHud.style.flexDirection = FlexDirection.Row;
            _seedHud.style.alignItems = Align.Center;
            var seedIcon = new VisualElement { pickingMode = PickingMode.Ignore, tooltip = "Семена" };
            seedIcon.generateVisualContent += context => {
                var painter = context.painter2D;
                painter.fillColor = Brass;
                painter.BeginPath(); painter.MoveTo(new Vector2(5, 32));
                painter.BezierCurveTo(new Vector2(-2, 13), new Vector2(9, 2), new Vector2(24, 3));
                painter.BezierCurveTo(new Vector2(29, 20), new Vector2(20, 36), new Vector2(5, 32));
                painter.ClosePath(); painter.Fill();
                painter.lineWidth = 2; painter.strokeColor = Ink;
                painter.BeginPath(); painter.MoveTo(new Vector2(7, 29)); painter.LineTo(new Vector2(21, 7)); painter.Stroke();
            };
            seedIcon.style.width = 30;
            seedIcon.style.height = 34;
            seedIcon.style.marginRight = 17;
            seedIcon.style.backgroundColor = Color.clear;
            seedIcon.style.borderTopColor = Paper;
            seedIcon.style.borderBottomColor = Paper;
            seedIcon.style.borderLeftColor = Paper;
            seedIcon.style.borderRightColor = Paper;
            _seedHud.Add(seedIcon);
            _seedCount = new Label { pickingMode = PickingMode.Ignore };
            _seedCount.style.fontSize = 38;
            _seedCount.style.color = Paper;
            _seedHud.style.backgroundColor = new Color(.035f,.095f,.075f,.90f);
            _seedHud.style.paddingLeft = 12; _seedHud.style.paddingRight = 12;
            _seedHud.style.borderTopLeftRadius = _seedHud.style.borderBottomLeftRadius = 8;
            _seedHud.Add(_seedCount);
            _ui.Content.Add(_seedHud);
            _pauseHint = new Label(PauseHint) { pickingMode = PickingMode.Ignore };
            _pauseHint.style.marginTop = 9;
            _pauseHint.style.backgroundColor = new Color(.035f,.095f,.075f,.96f);
            _pauseHint.style.paddingLeft = 12; _pauseHint.style.paddingRight = 12;
            _pauseHint.style.paddingTop = 6; _pauseHint.style.paddingBottom = 6;
            _pauseHint.style.alignSelf = Align.FlexStart;
            _pauseHint.style.fontSize = 21;
            _pauseHint.style.color = Paper;
            _pauseHint.style.opacity = 1f;
            _pauseHint.style.position = Position.Absolute;
            _pauseHint.style.left = 196; _pauseHint.style.top = 28;
            _pauseHint.style.backgroundColor = Color.clear;
            _pauseHint.style.unityFontStyleAndWeight = FontStyle.Bold;
            _pauseHint.style.unityTextOutlineColor = new Color(.035f, .095f, .075f, 1f);
            _pauseHint.style.unityTextOutlineWidth = 1.3f;
            _ui.Content.Add(_pauseHint);
            _legend = MainMenuScreen.Legend("выше", "ниже", "подержи — выбрать");
            foreach (var label in _legend.Query<Label>().ToList()) BackLabel(label);
            _ui.Content.Add(_legend);
            _pauseButton = new Button(ShowPause) { text = "Пауза" };
            _pauseButton.AddToClassList("pause-button");
            _pauseButton.style.position = Position.Absolute;
            _pauseButton.style.top = StyleKeyword.Auto;
            _pauseButton.style.backgroundColor = new Color(.035f,.095f,.075f,.90f);
            _pauseButton.style.right = 196; _pauseButton.style.bottom = 28;
            _pauseButton.style.fontSize = 24;
            _pauseButton.style.paddingLeft = 24; _pauseButton.style.paddingRight = 24;
            _pauseButton.style.paddingTop = 12; _pauseButton.style.paddingBottom = 12;
            _ui.Content.Add(_pauseButton);

            _mechanicProgress = new ProgressBar { name = "level-mechanic-progress", lowValue = 0f, highValue = 1f, pickingMode = PickingMode.Ignore };
            _mechanicProgress.style.position = Position.Absolute;
            _mechanicProgress.style.width = 180; _mechanicProgress.style.height = 16;
            _mechanicProgress.style.display = DisplayStyle.None;
            var progressBackground = _mechanicProgress.Q<VisualElement>(className: "unity-progress-bar__background");
            var progressFill = _mechanicProgress.Q<VisualElement>(className: "unity-progress-bar__progress");
            if (progressBackground != null) progressBackground.style.backgroundColor = new Color(.035f, .095f, .075f, .96f);
            if (progressFill != null) progressFill.style.backgroundColor = Brass;
            var progressTitle = _mechanicProgress.Q<Label>();
            if (progressTitle != null) progressTitle.style.display = DisplayStyle.None;
            _ui.Content.Add(_mechanicProgress);
            _pauseRing = new VisualElement { name = "mode-pause-progress", pickingMode = PickingMode.Ignore };
            _pauseRing.style.position = Position.Absolute; _pauseRing.style.width = _pauseRing.style.height = 60;
            _pauseRing.style.right = 196; _pauseRing.style.bottom = 28;
            _pauseRing.style.display = DisplayStyle.None;
            _pauseRing.generateVisualContent += context => {
                float progress = _simulation?.PauseProgress ?? 0f;
                var painter = context.painter2D;
                painter.lineWidth = 5; painter.strokeColor = Brass;
                painter.BeginPath();
                for (int i = 0; i <= 48; i++) {
                    float angle = -Mathf.PI * .5f + Mathf.PI * 2f * progress * i / 48;
                    var point = new Vector2(30 + Mathf.Cos(angle) * 25, 30 + Mathf.Sin(angle) * 25);
                    if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
                }
                painter.Stroke();
            };
            _ui.Content.Add(_pauseRing);
            _ui.Safe.RegisterCallback<GeometryChangedEvent>(_ => ApplyLevelLayout());
            RostokApp.Instance.SettingsChanged += ApplyLevelLayout;
            Time.timeScale = 1f;
            if (LevelSession.ShowSelection) ShowSelection();
            else BeginLevel(LevelSession.SelectedId);
        }

        void ApplyLevelLayout()
        {
            if (_caption == null || _ui == null) return;
            float panelWidth = _ui.Safe.resolvedStyle.width;
            if (!(panelWidth > 0f)) return;
            bool compact = Screen.width / (float)Mathf.Max(1,Screen.height) < 1.55f;
            bool leftHand = RostokApp.Instance.Settings.HealthyHand == HealthyHand.Left;
            float left = 196f;
            float right = 196f;
            float budget = Mathf.Max(240f, panelWidth - left - right);
            float width = Mathf.Min(_phase == Phase.Selection ? 600f : 760f,budget);
            _caption.style.left = left; _caption.style.right = StyleKeyword.Auto;
            _caption.style.width = width; _caption.style.maxWidth = width;
            _pauseHint.text = PauseHint;
            _pauseButton.style.left = leftHand ? 20f : StyleKeyword.Auto;
            _pauseButton.style.right = leftHand ? StyleKeyword.Auto : 20f;
            foreach (var element in new[] { (VisualElement)_status, _seedHud })
            {
                element.style.left = StyleKeyword.Auto;
                element.style.right = 196f;
                element.style.maxWidth = 280f;
            }
            _status.style.unityTextAlign = TextAnchor.UpperRight;
            _legend.style.left = left; _legend.style.right = right; _legend.style.width = StyleKeyword.Auto;
            ApplyNotebookLayout();
            foreach (var label in _caption.Query<Label>().ToList())
            {
                label.style.maxWidth = Length.Percent(100f);
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.flexShrink = 1f;
            }
            _caption.Q<Label>(className:"caption__title").style.fontSize = compact ? 46f : 64f;
            _caption.Q<Label>(className:"caption__text").style.fontSize = compact ? 28f : 32f;
            if (_phase == Phase.Selection) FitSelectionSigns();
        }

        void ApplyNotebookLayout()
        {
            if (_notebookPage == null) return;
            _notebookPage.style.left = 196f;
            _notebookPage.style.right = 196f;
            _notebookPage.style.width = StyleKeyword.Auto;
        }

        void FitSelectionSigns()
        {
            var menu = World.LevelSigns; var camera = World.SceneCamera;
            if (!menu || !camera) return;
            // Restore the authored placement before applying a screen-specific horizontal offset.
            menu.transform.localPosition = Vector3.zero;
            float right = float.NegativeInfinity;
            foreach (var sign in menu.GetComponentsInChildren<MenuSign>())
            {
                if (menu.IndexOf(sign) < 0) continue; // Ignore boards awaiting Destroy after rebuilding.
                foreach (var renderer in sign.GetComponentsInChildren<Renderer>())
                {
                    if (!renderer.enabled || renderer is ParticleSystemRenderer) continue;
                    var b = renderer.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = b.center + Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                        var point = camera.WorldToViewportPoint(corner);
                        if (point.z > 0f) right = Mathf.Max(right,point.x);
                    }
                }
            }
            const float rightLimit = .86f; // Leave the right touch gauge unobstructed.
            if (!(right > rightLimit)) return;
            float depth = camera.WorldToViewportPoint(menu.Top.position).z;
            var from = camera.ViewportToWorldPoint(new Vector3(right,.5f,depth));
            var to = camera.ViewportToWorldPoint(new Vector3(rightLimit,.5f,depth));
            menu.transform.position += to-from;
        }

        static void BackLabel(Label label)
        {
            if (label == null) return;
            label.style.backgroundColor = new Color(.035f,.095f,.075f,.96f);
            label.style.paddingLeft = 10; label.style.paddingRight = 10;
            label.style.borderTopLeftRadius = label.style.borderTopRightRadius = 6;
            label.style.borderBottomLeftRadius = label.style.borderBottomRightRadius = 6;
            label.style.alignSelf = Align.FlexStart;
        }

        VisualElement ReadabilityScrim(string name, bool horizontal, bool reversed, float extent, float plateau, float alpha)
        {
            const int n = 256;
            var texture = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false)
            { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int i = 0; i < n; i++)
            {
                float k = i / (n - 1f);
                float a = alpha * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(plateau, 1f, k)));
                int pixel = reversed ? n - 1 - i : i;
                texture.SetPixel(horizontal ? pixel : 0, horizontal ? 0 : n - 1 - pixel, new Color(.035f,.095f,.075f,a));
            }
            texture.Apply(); _readabilityTextures.Add(texture);
            var element = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            element.style.position = Position.Absolute;
            element.style.backgroundImage = new StyleBackground(texture);
            if (horizontal)
            {
                element.style.top = 0; element.style.bottom = 0; element.style.width = extent;
                if (reversed) element.style.right = 0; else element.style.left = 0;
            }
            else
            {
                element.style.left = 0; element.style.right = 0; element.style.height = extent;
                if (reversed) element.style.bottom = 0; else element.style.top = 0;
            }
            return element;
        }

        void OnDestroy()
        {
            if (RostokApp.Instance != null) {
                RostokApp.Instance.SettingsChanged -= ApplyLevelLayout;
                if (RostokApp.Instance.Signals.SuppressCoActivationCoach == SuppressModeCoach) RostokApp.Instance.Signals.SuppressCoActivationCoach = null;
            }
            foreach (var texture in _readabilityTextures) if (texture) Destroy(texture);
        }

        void ShowSelection()
        {
            _phase = Phase.Selection;
            _ui.Gauges.SetPrecisionMode(false);
            _caption.style.display = DisplayStyle.Flex;
            _mechanicProgress.style.display = DisplayStyle.None;
            _selectionBack.Reset();
            _pauseButton.style.display = DisplayStyle.None;
            SetToastVisible(true);
            _spec = LevelSession.CreateSpec("seed-hall");
            World.Build(_spec, _spec.Profile);
            World.SetRouteVisible(false);
            RostokApp.Instance.Audio.PlayMusic("music_garden_bluebonnet");
            RostokApp.Instance.Signals.NavigationSuspended = false;
            RostokApp.Instance.Signals.ResetAll();
            _legend.style.display = DisplayStyle.Flex;
            _status.style.display = DisplayStyle.None;
            _seedHud.style.display = DisplayStyle.None;
            _pauseHint.style.display = DisplayStyle.None;
            _caption.ShowMessage("Оранжерея", "Три комнаты. Каждая тренирует своё движение.");
            _caption.ShowHint(ControlTerms.Current.MenuHint + "\n" + ControlTerms.Current.BackHint);
            var signs = World.LevelSigns;
            if (!signs)
            {
                _ui.Toast("Таблички комнат не назначены в сцене");
                return;
            }
            var pointer = signs.GetComponent<MenuSignPointerInput>();
            if (pointer) pointer.enabled = true;
            signs.SelectionChanged += ShowSelectionCaption;
            signs.Message += (message, co) => _ui.Toast(message, co);
            signs.transform.localPosition = Vector3.zero;
            signs.SetVisible(true);
            signs.Build(LevelSelection.Entries());
            LevelStars.AttachToSigns(signs);
            LevelSelection.DecorateSigns(signs);
            int selected = LevelProgress.IndexOf(LevelSession.SelectedId);
            signs.Select(Mathf.Max(0, selected));
            World.FollowCamera?.Snap(World.Point(0f, 2.4f));
            ApplyLevelLayout();
        }

        void ShowSelectionCaption(MenuEntry entry)
        {
            int index = World.LevelSigns.Index;
            if (index >= LevelCatalog.Ids.Count)
            {
                _caption.ShowMessage("Оранжерея", "Прогресс сохранён. Можно вернуться в меню.");
                return;
            }
            var spec = LevelSession.CreateSpec(LevelCatalog.Ids[index]);
            _caption.ShowMessage(spec.Title, entry.Enabled ? spec.Objective : entry.DisabledReason);
            _caption.ShowHint(entry.Enabled ? $"{LevelProgress.StarText(spec.Id)}  ·  около полутора минут" : "Заверши комнаты по порядку");
        }

        /// <summary>Используется сценой и сценариями DebugCapture без изменения сохранённого прогресса.</summary>
        public void DebugBeginLevel(string id)
        {
            LevelSession.SelectedId = id;
            LevelSession.ShowSelection = false;
            BeginLevel(id, false);
        }

        void BeginLevel(string id, bool showIntro = true)
        {
            _overlay?.RemoveFromHierarchy();
            _overlay = null;
            _choices = null;
            _phase = Phase.Playing;
            _metaResult = null;
            _resultRecorded = false;
            _finalePending = false;
            _ui.Gauges.SetPrecisionMode(true);
            LevelSession.BeginIfFinished();
            _pauseButton.style.display = DisplayStyle.Flex;
            SetToastVisible(true);
            _spec = LevelSession.CreateSpec(id);
            _accumulator = 0f;
            _hudClock = 0f;
            _idleSeconds = 0f;
            _wasGripping = false;
            World.Build(_spec, _spec.Profile);
            World.LevelSigns?.SetVisible(false);
            _simulation = new LevelSimulation(_spec, this, RostokApp.Instance.SessionTime);
            _simulation.FinaleCompleted += () => _finalePending = true;
            var app = RostokApp.Instance;
            app.Signals.NavigationSuspended = true;
            app.Signals.SuppressCoActivationCoach = SuppressModeCoach;
            app.Signals.ResetAll();
            app.Audio.PlayMusic("music_garden_bluebonnet");
            app.Audio.Play("level_open");
            _caption.style.display = DisplayStyle.None;
            _topScrim.style.display = DisplayStyle.None;
            _legend.style.display = DisplayStyle.None;
            _status.style.display = DisplayStyle.None;
            _seedHud.style.display = _spec.Id == "greenhouse-heart" ? DisplayStyle.None : DisplayStyle.Flex;
            _pauseHint.style.display = DisplayStyle.None;
            SetToastVisible(false);
            ApplyLevelLayout();
            UpdateHud();
            SyncVisuals(0f);
            if (showIntro)
            {
                _phase = Phase.Intro;
                _pauseButton.style.display = DisplayStyle.None;
                LevelIntroCard.Show(id, () => {
                    if (!this || _phase != Phase.Intro) return;
                    app.Signals.ResetAll(); _accumulator = 0f;
                    _phase = Phase.Playing; _pauseButton.style.display = DisplayStyle.Flex;
                });
            }
        }

        void Update()
        {
            if (!World || _caption == null) return;
            var app = RostokApp.Instance;
            var hub = app.Signals;
            if (hub.Connection.Paused) { SyncVisuals(0f); return; }
            if (_phase == Phase.Selection)
            {
                if (_selectionBack.Step(hub.Current.State, Time.unscaledDeltaTime, UiRoot.BackPressedThisFrame))
                { SceneManager.LoadScene("MainMenu"); return; }
                World.LevelSigns?.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
                return;
            }
            if (_phase == Phase.Paused || _phase == Phase.Results || _phase == Phase.Details || _phase == Phase.SessionResults)
            {
                _choices?.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
                SyncVisuals(Time.unscaledDeltaTime);
                return;
            }
            if (_simulation == null) return;
            if (_phase == Phase.Intro || _phase == Phase.Finale) { SyncVisuals(Time.unscaledDeltaTime); return; }
            if (UiRoot.BackPressedThisFrame) { ShowPause(); return; }
            _idleSeconds = hub.Current.State == ControlState.Rest ? _idleSeconds + Time.deltaTime : 0f;
            _accumulator += Mathf.Min(Time.deltaTime, 0.2f);
            while (_accumulator >= FixedStep && !_simulation.Finished && !_simulation.IsPaused)
            {
                bool intentional = _spec.CoContraction != CoContractionMode.Stand || _simulation.CurrentMode != RostokMode.Flight ||
                    _simulation.UpcomingGripIndex >= 0 || _simulation.NearGripIndex >= 0 || _simulation.ActiveGateIndex >= 0 || _simulation.NearbyFlowerIndex >= 0 || _simulation.Spec.FinalCommands.Count > 0 && _simulation.Flight.X >= _simulation.Spec.FinishX - 1.5f;
                float bandMin = _spec.Profile.BandMin, bandMax = _spec.Profile.BandMax;
                if (_simulation.ActiveForceChannel > 0)
                { bandMin = _simulation.ForceBandMin; bandMax = _simulation.ForceBandMax; }
                app.StepMeta(hub.Current, FixedStep, intentional, bandMin, bandMax);
                if (app.Host.Active)
                {
                    app.Host.Metrics.Step(hub.Current, FixedStep, bandMin, bandMax);
                    app.Host.Metrics.StepCorridor(_simulation.Flight.Y, _spec.Route.CenterAt(_simulation.Flight.X),
                        _spec.Profile.CorridorHalfHeight - FlightModel.RobotRadius, FixedStep);
                }
                _simulation.Step(hub.Current, FixedStep);
                World.UpdateCorridor(_simulation, FixedStep);
                _accumulator -= FixedStep;
            }
            if (_simulation.Finished && (!_simulation.FinaleStarted || World.FinalePresentationReady))
            {
                if (_finalePending)
                {
                    _finalePending = false; _phase = Phase.Finale;
                    _pauseButton.style.display = DisplayStyle.None;
                    _mechanicProgress.style.display = DisplayStyle.None;
                    FinaleScene.Play(() => { if (this && _phase == Phase.Finale) ShowResults(); });
                }
                else ShowResults();
            }

            else if (_simulation.IsPaused) ShowPause();
            _hudClock -= Time.deltaTime;
            if (_hudClock <= 0f) { UpdateHud(); _hudClock = 0.1f; }
            SyncVisuals(Time.deltaTime);
        }

        /// <summary>Refresh labels after capture-only staged movement, before freezing the simulation.</summary>
        public void DebugRefreshHud() => UpdateHud();

        bool SuppressModeCoach() => _simulation != null && _phase != Phase.Selection &&
            (_simulation.CurrentMode != RostokMode.Flight || _simulation.UpcomingGripIndex >= 0 || _simulation.NearGripIndex >= 0 || _simulation.ActiveGateIndex >= 0 || _simulation.NearbyFlowerIndex >= 0);

        void UpdateHud()
        {
            if (_simulation == null || _phase != Phase.Playing) return;
            var sim = _simulation;
            _caption.style.display = DisplayStyle.None;
            bool pauseReminder = sim.CurrentMode == RostokMode.Flight && !sim.Finished &&
                ((_spec.Id == "seed-hall" && sim.Time < 10f) || _idleSeconds >= 30f);
            _pauseHint.style.display = pauseReminder ? DisplayStyle.Flex : DisplayStyle.None;
            _seedHud.style.display = _spec.Id == "greenhouse-heart" ? DisplayStyle.None : DisplayStyle.Flex;
            _status.text = "Цветок раскрылся!";
            _status.style.display = sim.FinaleProgress >= 1f ? DisplayStyle.Flex : DisplayStyle.None;
            _pauseRing.style.display = sim.PauseProgress > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            _pauseRing.MarkDirtyRepaint();
            _seedCount.text = $"{sim.Result.SeedsCollected}/{sim.Result.SeedsTotal}";
            _ui.Gauges.SetBand(ControlState.Rest, 0f, 0f);
            string modeLabel = sim.CurrentMode == RostokMode.Grip ? "Хват" : sim.CurrentMode == RostokMode.Gate ? "Шлюз" : sim.CurrentMode == RostokMode.Water ? "Полив" : null;
            _ui.Gauges.SetForceContext(sim.ActiveForceChannel, modeLabel);
            float progress = -1f, x = sim.Flight.X, y = sim.Flight.Y;
            if (sim.ActiveForceChannel > 0)
            {
                ShowForceBand(sim.ActiveForceChannel == 1 ? ControlState.Up : ControlState.Down, sim.ForceBandMin, sim.ForceBandMax);
                progress = sim.ForceProgress;
                if (sim.CurrentMode == RostokMode.Grip)
                { var spot = _spec.GripSpots[sim.ActiveGripIndex]; x = spot.X; y = spot.Y + 2f; }
                else if (sim.CurrentMode == RostokMode.Gate)
                { x = _spec.Sluices[sim.ActiveGateIndex].X; y = _spec.Route.CenterAt(x) + 1.2f; }
                else if (sim.NearbyFlowerIndex >= 0)
                { var flower = _spec.Flowers[sim.NearbyFlowerIndex]; x = flower.X; y = flower.Y + 1.2f; }
            }
            else if (sim.ModeEntryProgress > 0f && sim.NearbyFlowerIndex >= 0)
            {
                var flower = _spec.Flowers[sim.NearbyFlowerIndex];
                progress = sim.ModeEntryProgress; x = flower.X; y = flower.Y + 1.2f;
            }
            _mechanicProgress.style.display = progress >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (progress < 0f || !World.SceneCamera) return;
            _mechanicProgress.value = Mathf.Clamp01(progress);
            if (sim.CurrentMode == RostokMode.Water)
            {
                // The raised wrist can sit above the flower's nominal HUD anchor.
                // Keep the bar above the real robot and both ends of its water jet.
                float actionTop = Mathf.Max(World.RobotCameraBounds.max.y, Mathf.Max(World.WaterJetOrigin.y, World.WaterJetTarget.y));
                y = Mathf.Max(y, actionTop - World.Point(0f, 0f).y + .35f);
            }
            var screen = World.SceneCamera.WorldToScreenPoint(World.Point(x, y));
            var panel = RuntimePanelUtils.ScreenToPanel(_ui.Content.panel, new Vector2(screen.x, Screen.height - screen.y));
            var local = _ui.Content.WorldToLocal(panel);
            _mechanicProgress.style.left = Mathf.Clamp(local.x - 90f, 196f, Mathf.Max(196f, _ui.Content.resolvedStyle.width - 376f));
            _mechanicProgress.style.top = Mathf.Max(16f, local.y);
        }

        void SyncVisuals(float dt)
        {
            if (_simulation == null || _phase == Phase.Selection) return;
            var sim = _simulation;
            World.Sync(sim, dt);
            bool quiet = _phase == Phase.Intro || _phase == Phase.Finale || _phase == Phase.Results || _phase == Phase.Details || _phase == Phase.Paused || _phase == Phase.SessionResults;
            var signal = RostokApp.Instance.Signals.Current;
            World.SyncRobotReactions(sim, signal, dt, quiet);
            if (World.Robot && !World.OwnsRobotPose)
            {
                bool gripping = sim.CurrentMode == RostokMode.Grip;
                var state = quiet || sim.CurrentMode != RostokMode.Flight ? ControlState.Rest : signal.State;
                World.Robot.Apply(World.Point(sim.Flight.X, sim.Flight.Y), quiet ? 0f : sim.Flight.VerticalVelocity,
                    state, quiet ? 0f : signal.ActiveIntensity, Mathf.Max(dt, .0001f));
                if (gripping)
                {
                    var target = World.GripTarget(sim.ActiveGripIndex);
                    World.Robot.SetReachTarget(target ? (Vector3?)target.position : null, target ? 1f : 0f);
                    World.Robot.Grip(sim.GripProgress > .8f);
                }
                else if (_wasGripping)
                {
                    World.Robot.SetReachTarget((Transform)null);
                    World.Robot.SetReach(0f);
                    World.Robot.Grip(false);
                }
                _wasGripping = gripping;
            }
            World.FollowCamera?.Follow(World.RobotVisualPoint);
            RostokApp.Instance.Audio.SetLoop("thruster_loop", quiet || sim.CurrentMode != RostokMode.Flight ? 0f : 0.10f + signal.ActiveIntensity * 0.22f,
                0.9f + signal.ActiveIntensity * 0.3f);
        }

        public void Emit(GameEvent gameEvent)
        {
            var app = RostokApp.Instance;
            if (gameEvent.Type == GameEventType.LevelCompleted)
            {
                app.Host.CompleteLevel(_spec.Id);
                _metaResult = app.CompleteMetaLevel(_spec.Seeds.Count + _spec.GripSpots.Count);
                if (_simulation != null && _metaResult?.Score != null)
                { _simulation.Result.Score = _metaResult.Score.Score; _simulation.Result.Stars = _metaResult.Score.Stars; }
            }
            else
            {
                if (gameEvent.Type == GameEventType.GateOpened && _simulation != null)
                    app.Meta.RecordGateAttempt(_spec.Id, _simulation.GateFirstTry(_simulation.NearbySluiceIndex));
                app.EmitMetaEvent(gameEvent);
            }
            switch (gameEvent.Type)
            {
                case GameEventType.WallBump:
                    if (app.Host.Active) app.Host.Metrics.WallBumps++;
                    if (_simulation != null) World.NotifyCorridorTouch(_simulation.Flight.X, _simulation.Flight.Y);
                    app.Audio.Play("wall_bump", 0.6f); Vibrate(); break;
                case GameEventType.SeedCollected: RostokApp.Instance.Audio.Play("seed_chime"); break;
                case GameEventType.GateOpened:
                    app.Audio.Play("lesson_step"); _ui?.Toast("Шлюз открыт"); break;
                case GameEventType.ModeSwitched: RostokApp.Instance.Audio.Play("ui_toggle"); break;
                case GameEventType.CapsuleCracked: app.Audio.Play("wall_bump", .3f); break;
                case GameEventType.FlowerWatered: RostokApp.Instance.Audio.Play("bloom_success", 0.7f); _ui?.Toast("Цветок полит"); break;
            }
        }

        void ShowPause()
        {
            if (_phase != Phase.Playing || RostokApp.Instance.Signals.Connection.Paused) return;
            _phase = Phase.Paused;
            _pauseRing.style.display = DisplayStyle.None;
            _mechanicProgress.style.display = DisplayStyle.None;
            _accumulator = 0f;
            Time.timeScale = 0f;
            BeginNotebook("Пауза", ControlTerms.Current.LevelPauseRest, out var page);
            _choices = new TagList(_ui, true);
            _choices.AddBack("Продолжить", Resume);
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
            _pauseButton.style.display = DisplayStyle.Flex;
            SetToastVisible(false);
            RostokApp.Instance.Signals.ResetAll();
            RostokApp.Instance.Signals.NavigationSuspended = true;
            _caption.style.display = DisplayStyle.None;
            _topScrim.style.display = DisplayStyle.None;
            _pauseHint.style.display = DisplayStyle.None;
            _status.style.display = DisplayStyle.None;
            _seedHud.style.display = _spec.Id == "greenhouse-heart" ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void ShowResults()
        {
            if (_phase == Phase.Results) return;
            _phase = Phase.Results;
            var result = _simulation.Result;
            if (!_resultRecorded)
            {
                LevelProgress.Complete(_spec.Id, result.Stars);
                LevelSession.AddResult(result); _resultRecorded = true;
            }
            RostokApp.Instance.Audio.Play("deliver_success");
            if (World.Robot && !World.Robot.IsCelebrating) World.Robot.Celebrate();
            BeginNotebook("Комната завершена", _spec.Title + "   ·   " + LevelProgress.StarText(result.Stars) + "   ·   " + Clock(result.Time), out var page);
            page.Add(LevelStars.Badge(result.Stars));
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.style.flexDirection = FlexDirection.Row;
            var figures = new ScrollView(ScrollViewMode.Vertical) { pickingMode = PickingMode.Ignore };
            figures.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            figures.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            figures.style.flexGrow = 1f;
            figures.style.flexBasis = 0f;
            figures.style.marginRight = 36;
            AddMetric(figures, result.Score.ToString(), "очков за комнату");
            AddMetric(figures, $"{result.SeedsCollected}/{result.SeedsTotal}", "семян собрано");
            AddMetric(figures, result.WallBumps.ToString(), "касаний стены");
            int rewards = _metaResult?.NewAchievements.Count ?? 0;
            int missions = _metaResult?.CompletedMissionIds.Count ?? 0;
            AddMetric(figures, $"{rewards} / {missions}", "новых достижений / выполненных заданий");
            body.Add(figures);
            _choices = new TagList(_ui, true);
            _choices.Container.style.flexGrow = 1f;
            _choices.Container.style.flexBasis = 0f;
            int index = LevelProgress.IndexOf(_spec.Id);
            bool hasNext = index + 1 < LevelCatalog.Ids.Count;
            _choices.AddBack("Назад к комнатам", LevelSession.OpenSelection);
            _choices.Add(hasNext ? "Дальше" : "Итоги занятия", hasNext ? "Следующая комната" : "Результат всего маршрута", hasNext ? (Action)(() => LevelSession.Open(LevelCatalog.Ids[index + 1])) : ShowSessionResults);
            _choices.Add("Все показатели", "Управление, механики и награды", ShowLevelDetails);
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
            _seedHud.style.display = DisplayStyle.None;
            _ui.Gauges.SetForceContext(0, null);
            _overlay?.RemoveFromHierarchy();
            _overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _overlay.AddToClassList("scrim--full");
            page = new VisualElement { pickingMode = PickingMode.Ignore };
            page.AddToClassList("notebook");
            _notebookPage = page;
            _pauseButton.style.display = DisplayStyle.None;
            ApplyNotebookLayout();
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
            var hint = new Label(ControlTerms.Current.MenuHint + "\n" + ControlTerms.Current.BackHint) { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("notebook__hint");
            _notebookPage.Add(hint);
            _choices.SelectFirstContent();
            if (_phase == Phase.Paused) _choices.Select(0);
        }

        void ShowLevelDetails()
        {
            _phase = Phase.Details;
            BeginNotebook("Показатели комнаты", _spec.Title, out var page);
            var r = _simulation.Result;
            _choices = new TagList(_ui, true);
            _choices.AddBack("Назад к итогам", ShowResults);
            _choices.Add($"Время: {Clock(r.Time)}", "Без времени в паузе");
            _choices.Add($"Касаний стены: {r.WallBumps}", $"Попаданий под струю: {r.WetHits}");
            if (_spec.Sluices.Count > 0) _choices.Add($"Шлюзов с первой попытки: {r.GatesFirstTry}/{_spec.Sluices.Count}");
            if (_spec.Flowers.Count > 0) _choices.Add($"Цветов полито: {r.FlowersWatered}/{r.FlowersTotal}", $"Точность: {Percent(r.WateringAccuracy)}%");
            if (_spec.UsesAction3Commands) _choices.Add($"{r.IntentionalCoActivations} / {r.AccidentalCoActivations}", ControlTerms.Current.CoActivationCountLabel);
            if (_spec.GripSpots.Count > 0)
            {
                _choices.Add($"Семян взято хватом: {r.SeedsGripped}", $"Трещин капсул: {r.CapsuleCracks}");
                _choices.Add($"Капсул пропущено: {r.CapsulesMissed}");
            }
            _choices.Add($"{CommandName(ControlState.Up)}: {r.Channel1Seconds:0.0} с · {Percent(r.Channel1Fraction)}%");
            _choices.Add($"{CommandName(ControlState.Down)}: {r.Channel2Seconds:0.0} с · {100 - Percent(r.Channel1Fraction)}%");
            if (_metaResult != null)
            {
                foreach (var reward in _metaResult.NewAchievements) _choices.Add(reward.Title, "Новое достижение: " + reward.Description);
                foreach (var missionId in _metaResult.CompletedMissionIds)
                    foreach (var mission in RostokApp.Instance.Meta.ActiveMissions)
                        if (mission.Mission.Id == missionId)
                        {
                            string text = mission.Mission.Text;
                            foreach (var current in MissionCatalog.All)
                                if (current.Id == missionId) { text = current.Text; break; }
                            _choices.Add("Задание выполнено", text);
                        }
            }
            page.Add(_choices.Container); CompleteNotebook();
        }

        public void DebugShowSessionResults() => ShowSessionResults();

        void ShowSessionResults()
        {
            _phase = Phase.SessionResults;
            LevelSession.SessionFinished = true;
            var app = RostokApp.Instance;
            app.EndMetaSession();
            int score = 0, stars = 0, rooms = 0, seeds = 0;
            float seconds = 0f;
            var completed = new Dictionary<string,int>();
            foreach (var record in app.SessionRecords)
            {
                score += record.Score; seconds += record.DurationSeconds; seeds += record.SeedsCollected;
                if (record.Completed && LevelProgress.IndexOf(record.LevelId) >= 0)
                {
                    if (!completed.ContainsKey(record.LevelId)) completed[record.LevelId] = 0;
                    completed[record.LevelId] = Mathf.Max(completed[record.LevelId],record.Stars);
                }
            }
            rooms = completed.Count;
            foreach (int best in completed.Values) stars += best;
            BeginNotebook(rooms == 3 ? "Оранжерея ожила" : "Занятие завершено",
                rooms == 3 ? "Росток доставил семена, открыл воду и полил цветы. Маршрут завершён."
                    : $"За это занятие завершено комнат: {rooms}. Можно продолжить маршрут в следующий раз.", out var page);
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.style.flexDirection = FlexDirection.Row; body.style.flexGrow = 1;
            var figures = new ScrollView(ScrollViewMode.Vertical);
            figures.style.flexGrow = 1; figures.style.flexBasis = 0;
            figures.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            AddMetric(figures, score.ToString(), "очков за занятие");
            AddMetric(figures, $"{rooms}/3 · {stars}/9", "комнат завершено · звёзд получено");
            AddMetric(figures, Clock(seconds), "время игры без пауз");
            AddMetric(figures, seeds.ToString(), "семян собрано");
            float active = LevelSession.Channel1Seconds + LevelSession.Channel2Seconds;
            float first = active > 0f ? LevelSession.Channel1Seconds / active : .5f;
            AddMetric(figures, $"{Percent(first)}% / {100 - Percent(first)}%", CommandName(ControlState.Up) + " / " + CommandName(ControlState.Down));
            body.Add(figures);
            _choices = new TagList(_ui, true);
            _choices.Container.style.flexGrow = 1; _choices.Container.style.flexBasis = 0;
            _choices.AddBack("Назад к комнатам", LevelSession.OpenSelection);
            _choices.Add("В главное меню", "Задания и достижения сохранены", () => SceneManager.LoadScene("MainMenu"));
            if (app.Host.Active) _choices.Add("Вернуться в приложение", "Передать результаты занятия", () => { app.Host.ReturnToHost(); });
            body.Add(_choices.Container); page.Add(body); CompleteNotebook();
        }

        static string CommandName(ControlState channel)
        {
            var t = ControlTerms.Current;
            string value = channel == ControlState.Up ? t.Up : channel == ControlState.Down ? t.Down : channel == ControlState.Both ? t.Both : t.Rest;
            return string.IsNullOrEmpty(value) ? "" : char.ToUpperInvariant(value[0]) + value.Substring(1);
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
            _ui.Gauges.SetBand(channel, min, max);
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
