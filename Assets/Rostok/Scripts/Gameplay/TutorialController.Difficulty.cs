using System.Collections.Generic;
using Rostok.Core;
using Rostok.UI.Hints;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    public sealed partial class TutorialController
    {
        readonly Rostok.UI.NotebookBackInput _difficultyBack = new Rostok.UI.NotebookBackInput();
        VisualElement _modeCard;
        VectorScenePlayer _modeScene;
        Label _modeRecommended;
        Label _modeTitle, _modeFor, _modeStatus;
        readonly List<Label> _modeValues = new List<Label>();
        readonly List<VisualElement> _modeSegments = new List<VisualElement>();
        DifficultyLevel _focusedMode;
        float _previewWidth, _previewFromWidth, _previewChange, _previewDistance, _cardChange;
        float _modeSavedAt = -1f;
        FlightRoute _previewRoute;

        void ShowDifficulty()
        {
            _phase = Phase.Difficulty;
            _recommended = _metrics.Recommend();
            _ui.Root.AddToClassList("difficulty-screen");
            _overlay?.RemoveFromHierarchy(); _overlayScrim?.RemoveFromHierarchy();
            _caption.style.display = DisplayStyle.None;
            _scrimTop.style.display = DisplayStyle.None;
            if (_pauseButton != null) _pauseButton.style.display = DisplayStyle.None;
            if (TargetMarker) TargetMarker.gameObject.SetActive(false);
            if (Receiver) Receiver.gameObject.SetActive(false);
            // Keep the preview and the bracket in an open bay, clear of shelf/bench silhouettes.
            var scenery = GameObject.Find("Conservatory corridor");
            if (scenery)
                foreach (Transform prop in scenery.transform)
                {
                    if (prop.position.x < 28f || prop.position.x > 36f) continue;
                    string n = prop.name;
                    bool structure = n.StartsWith("01-floor") || n.StartsWith("02-floor") || n.StartsWith("12-column")
                        || n.StartsWith("13-beam") || n.StartsWith("14-greenhouse") || n.StartsWith("15-window") || n.StartsWith("16-wall");
                    if (!structure) prop.gameObject.SetActive(false);
                }
            _overlay = new VisualElement { name = "difficulty", pickingMode = PickingMode.Ignore };
            _overlay.AddToClassList("screen");
            _overlayScrim = _ui.AddScrim(false);
            var column = new VisualElement { name = "difficulty-column", pickingMode = PickingMode.Ignore };
            column.AddToClassList("mode-column");
            var title = new Label("Выбери режим тренировок"); title.AddToClassList("mode-heading");
            var subtitle = new Label("Его можно сменить в настройках в любой момент"); subtitle.AddToClassList("mode-subtitle");
            var recommendation = new Label($"Тебе подойдёт «{DifficultyProfile.For(_recommended).Title}»: {_metrics.RecommendationEvidence(ControlTerms.Current)}.");
            recommendation.name = "difficulty-reason"; recommendation.AddToClassList("mode-recommendation");
            _modeCard = new VisualElement { name = "difficulty-card" }; _modeCard.AddToClassList("mode-card");
            _modeTitle = new Label(); _modeTitle.AddToClassList("mode-card__title"); _modeCard.Add(_modeTitle);
            _modeRecommended = new Label("рекомендуем"); _modeRecommended.AddToClassList("mode-card__recommended"); _modeCard.Add(_modeRecommended);
            _modeScene = new VectorScenePlayer(); _modeScene.AddToClassList("mode-card__scene");
            _modeScene.Load("mode_corridor"); _modeCard.Add(_modeScene);
            _modeValues.Clear(); _modeSegments.Clear();
            foreach (string label in new[] { "Коридор", "Скорость", "Допуск по силе" })
            {
                var row = new VisualElement(); row.AddToClassList("mode-scale");
                var caption = new Label(label); caption.AddToClassList("mode-scale__label"); row.Add(caption);
                var segments = new VisualElement(); segments.AddToClassList("mode-scale__segments");
                for (int i = 0; i < 3; i++) { var segment = new VisualElement(); segment.AddToClassList("mode-scale__segment"); segments.Add(segment); _modeSegments.Add(segment); }
                row.Add(segments);
                var value = new Label(); value.AddToClassList("mode-scale__value"); row.Add(value); _modeValues.Add(value);
                _modeCard.Add(row);
            }
            _modeFor = new Label(); _modeFor.AddToClassList("mode-card__for"); _modeCard.Add(_modeFor);
            _modeStatus = new Label(); _modeStatus.name = "difficulty-status"; _modeStatus.AddToClassList("mode-status");
            column.Add(title); column.Add(subtitle); column.Add(recommendation); column.Add(_modeCard); column.Add(_modeStatus);
            var footer = new VisualElement(); footer.AddToClassList("mode-footer");
            var navigation = new VisualElement(); navigation.AddToClassList("mode-controls");
            foreach (var item in new[] { (HintIcons.Channel1, ControlTerms.Current.Up + " · выше"), (HintIcons.Channel2, ControlTerms.Current.Down + " · ниже"), (HintIcons.Hold, ControlTerms.Current.AnyHoldToChoose) })
            {
                var control = new VisualElement(); control.AddToClassList("mode-control");
                control.Add(HintIcons.Create(item.Item1, 46));
                var words = new Label(item.Item2); words.AddToClassList("mode-footer__line"); control.Add(words); navigation.Add(control);
            }
            var back = new Label(ControlTerms.Current.DifficultyBackHint); back.AddToClassList("mode-footer__line");
            footer.Add(navigation); footer.Add(back);
            _overlay.Add(column); _overlay.Add(footer); _ui.Content.Add(_overlay);
            _previewRoute = new FlightRoute(new[] { (0f, 5f), (5f, 5f) });
            _previewWidth = _previewFromWidth = DifficultyProfile.For(_recommended).CorridorHalfHeight;
            _previewDistance = 0f; _modeSavedAt = -1f;
            DifficultySigns.Robot = null; // The same robot demonstrates actual forward speed in the ribbon.
            DifficultySigns.SelectionChanged -= FocusDifficulty;
            DifficultySigns.SelectionChanged += FocusDifficulty;
            var entries = new List<MenuEntry>();
            for (int i = 0; i < 3; i++)
            {
                var mode = (DifficultyLevel)i;
                entries.Add(new MenuEntry { Label = DifficultyProfile.For(mode).Title, Note = mode == _recommended ? "подходит" : null,
                    OnConfirm = () => PickDifficulty(mode) });
            }
            DifficultySigns.Build(entries); DifficultySigns.SetVisible(true); DifficultySigns.Select((int)_recommended);
            var highlight = DifficultySigns.GetComponent<ModeSignHighlight>() ?? DifficultySigns.gameObject.AddComponent<ModeSignHighlight>();
            highlight.Menu = DifficultySigns;
            _difficultyBack.Reset();
            RostokApp.Instance.Signals.NavigationSuspended = false;
            RostokApp.Instance.Signals.Navigator.WaitForRelease();
        }

        void FocusDifficulty(MenuEntry entry)
        {
            _focusedMode = (DifficultyLevel)DifficultySigns.Index;
            var profile = DifficultyProfile.For(_focusedMode);
            _modeTitle.text = profile.Title;
            _modeRecommended.style.display = _focusedMode == _recommended ? DisplayStyle.Flex : DisplayStyle.None;
            string mode = _focusedMode == DifficultyLevel.Gentle ? "soft" : _focusedMode == DifficultyLevel.Precise ? "precise" : "normal";
            if (_modeScene.Scene != null) foreach (var parameter in _modeScene.Scene.Params.Keys) _modeScene.SetParameter(parameter, mode, _modeScene.Elapsed == 0f);
            _modeFor.text = "Для кого: " + profile.Description;
            int intensity = (int)_focusedMode;
            int[] filled = { 3 - intensity, 1 + intensity, 3 - intensity };
            string[] words = { intensity == 0 ? "широкий" : intensity == 1 ? "средний" : "узкий",
                intensity == 0 ? "медленно" : intensity == 1 ? "средняя" : "быстро",
                intensity == 0 ? "широкий" : intensity == 1 ? "средний" : "узкий" };
            for (int row = 0; row < 3; row++)
            {
                _modeValues[row].text = words[row];
                for (int cell = 0; cell < 3; cell++) _modeSegments[row * 3 + cell].EnableInClassList("mode-scale__segment--filled", cell < filled[row]);
            }
            _previewFromWidth = _previewWidth; _previewChange = Time.unscaledTime; _cardChange = Time.unscaledTime;
            _previewDistance = 0f;
        }

        void TickDifficulty()
        {
            if (_modeSavedAt >= 0f)
            {
                if (Time.unscaledTime - _modeSavedAt >= 1.2f) Levels.LevelSession.Open("seed-hall");
                return;
            }
            var hub = RostokApp.Instance.Signals;
            if (_difficultyBack.Step(hub.Current.State, Time.unscaledDeltaTime, Rostok.UI.UiRoot.BackPressedThisFrame))
            { PickDifficulty(_recommended); return; }
            // Action 3 belongs to the mandatory-choice fallback here, so it must not emit a coach toast.
            if (hub.Current.State != ControlState.Both)
                DifficultySigns.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
        }

        void SyncDifficultyPreview()
        {
            var profile = DifficultyProfile.For(_focusedMode);
            float blend = Mathf.Clamp01((Time.unscaledTime - _previewChange) / .3f);
            _previewWidth = Mathf.Lerp(_previewFromWidth, profile.CorridorHalfHeight, Mathf.SmoothStep(0, 1, blend));
            Corridor?.ShowPreview(_previewRoute, _previewWidth, new Vector3(29f, 0, .4f));
            _previewDistance = Mathf.Repeat(_previewDistance + profile.ForwardSpeed * Time.unscaledDeltaTime, 10f);
            if (Robot) Robot.Apply(new Vector3(29f + Mathf.PingPong(_previewDistance, 5f), 5f, 0), 0,
                ControlState.Rest, .35f, Time.unscaledDeltaTime);
            if (Camera) { Camera.SetCelebration(false, Vector3.zero, Vector3.zero); Camera.Follow(new Vector3(26.7f, Camera.BaseY, 0)); }
            LayoutDifficultySigns();
            if (_modeCard != null)
            {
                float card = Mathf.Clamp01((Time.unscaledTime - _cardChange) / .18f);
                bool reduced = RostokApp.Instance.Settings.Accessibility.ReduceMotion;
                _modeCard.style.opacity = reduced ? 1f : Mathf.Lerp(.5f, 1f, card);
                _modeCard.style.translate = new Translate(0, reduced ? 0 : (1f - card) * 8f);
            }
        }

        void LayoutDifficultySigns()
        {
            var camera = UnityEngine.Camera.main;
            if (!_ui.TouchInput || !camera || !DifficultySigns || !DifficultySigns.Top) return;
            float rootWidth = _ui.Root.resolvedStyle.width;
            float safeWidth = _ui.Safe.resolvedStyle.width;
            if (float.IsNaN(rootWidth) || rootWidth <= 0 || float.IsNaN(safeWidth)) return;
            float cardRight = 196f + 760f;
            float freeRight = safeWidth - 196f;
            float center = _ui.Safe.worldBound.xMin + (cardRight + freeRight) * .5f;
            Vector3 screen = camera.WorldToScreenPoint(DifficultySigns.Top.position);
            Vector3 target = camera.ScreenToWorldPoint(new Vector3(center / rootWidth * Screen.width, screen.y, screen.z));
            DifficultySigns.transform.position += new Vector3(target.x - DifficultySigns.Top.position.x, 0, 0);
        }

        void PickDifficulty(DifficultyLevel level)
        {
            if (_modeSavedAt >= 0f) return;
            var app = RostokApp.Instance;
            app.Settings.Difficulty = level; app.SaveSettings();
            _modeStatus.text = $"Режим «{DifficultyProfile.For(level).Title}» сохранён";
            _modeSavedAt = Time.unscaledTime;
            DifficultySigns.SetVisible(false);
            app.Signals.Navigator.WaitForRelease();
        }
    }
}
