using System.Collections.Generic;
using Rostok.Core;
using Rostok.UI.Hints;
using Rostok.UI;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    public sealed partial class TutorialController
    {
        readonly Rostok.UI.NotebookBackInput _difficultyBack = new Rostok.UI.NotebookBackInput();
        ScrollView _modeColumn;
        VisualElement _modeCard;
        Vector3 _modeSignScale, _modeRobotScale;
        VectorScenePlayer _modeScene;
        Label _modeRecommended;
        Label _modeTitle, _modeFor, _modeStatus;
        readonly List<Label> _modeValues = new List<Label>();
        readonly List<VisualElement> _modeSegments = new List<VisualElement>();
        DifficultyLevel _focusedMode;
        float _previewWidth, _previewFromWidth, _previewChange, _cardChange;
        float _modeSavedAt = -1f;
        FlightRoute _previewRoute;

        void ShowDifficulty()
        {
            _phase = Phase.Difficulty;
            _ui.ClearRobotChoice();
            if (Robot) { Robot.gameObject.SetActive(true); Robot.InputFrozen = false; }
            Corridor?.Hide();
            _recommended = _metrics.Recommend();
            _ui.Root.AddToClassList("difficulty-screen");
            _overlay?.RemoveFromHierarchy(); _overlayScrim?.RemoveFromHierarchy();
            _caption.style.display = DisplayStyle.None;
            _scrimTop.style.display = DisplayStyle.None;
            if (_pauseButton != null) _pauseButton.style.display = DisplayStyle.None;
            if (TargetMarker) TargetMarker.gameObject.SetActive(false);
            if (Receiver) Receiver.gameObject.SetActive(false);
            // Keep the robot and the bracket in an open bay, clear of shelf silhouettes.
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
            _modeColumn = new ScrollView(ScrollViewMode.Vertical) { name = "difficulty-column", focusable = false };
            _modeColumn.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _modeColumn.AddToClassList("mode-column");
            var column = new VisualElement();
            var title = new Label("Выбери режим тренировок"); title.AddToClassList("mode-heading");
            var subtitle = new Label("Его можно сменить в настройках в любой момент"); subtitle.AddToClassList("mode-subtitle");
            _modeCard = new VisualElement { name = "difficulty-card" }; _modeCard.AddToClassList("mode-card");
            var cardHeader = new VisualElement(); cardHeader.AddToClassList("mode-card__header"); _modeCard.Add(cardHeader);
            _modeTitle = new Label(); _modeTitle.AddToClassList("mode-card__title"); cardHeader.Add(_modeTitle);
            _modeRecommended = new Label("рекомендуем") { name = "difficulty-recommended" };
            _modeRecommended.AddToClassList("mode-card__recommended"); cardHeader.Add(_modeRecommended);
            var cardBody = new VisualElement(); cardBody.AddToClassList("mode-card__body"); _modeCard.Add(cardBody);
            _modeScene = new VectorScenePlayer(); _modeScene.AddToClassList("mode-card__scene");
            _modeScene.style.flexGrow = 0;
            _modeScene.Load("mode_corridor"); cardBody.Add(_modeScene);
            var scales = new VisualElement(); scales.AddToClassList("mode-scales"); cardBody.Add(scales);
            _modeValues.Clear(); _modeSegments.Clear();
            foreach (string label in new[] { "Коридор", "Скорость", "Светлая полоса" })
            {
                var row = new VisualElement(); row.AddToClassList("mode-scale");
                var caption = new Label(label); caption.AddToClassList("mode-scale__label"); row.Add(caption);
                var segments = new VisualElement(); segments.AddToClassList("mode-scale__segments");
                for (int i = 0; i < 3; i++) { var segment = new VisualElement(); segment.AddToClassList("mode-scale__segment"); segments.Add(segment); _modeSegments.Add(segment); }
                row.Add(segments);
                var value = new Label(); value.AddToClassList("mode-scale__value"); row.Add(value); _modeValues.Add(value);
                scales.Add(row);
            }
            _modeFor = new Label(); _modeFor.AddToClassList("mode-card__for"); _modeCard.Add(_modeFor);
            _modeStatus = new Label(); _modeStatus.name = "difficulty-status"; _modeStatus.AddToClassList("mode-status");
            _modeStatus.style.display = DisplayStyle.None;
            column.Add(title); column.Add(subtitle); column.Add(_modeCard); column.Add(_modeStatus);
            _modeColumn.Add(column);
            _overlay.Add(_modeColumn);
            _overlay.Add(MainMenuScreen.NavigationLegend(BackFromDifficulty));
            _ui.Content.Add(_overlay);
            _previewRoute = new FlightRoute(new[] { (0f, 5f), (5f, 5f) });
            _previewWidth = _previewFromWidth = DifficultyProfile.For(_recommended).CorridorHalfHeight;
            _modeSavedAt = -1f;
            DifficultySigns.Robot = Robot;
            _modeSignScale = DifficultySigns.transform.localScale;
            if (Robot) _modeRobotScale = Robot.transform.localScale;
            if (Camera && DifficultySigns.Top)
                Camera.Snap(new Vector3(DifficultySigns.Top.position.x - Camera.Offset.x - 3.9f, Camera.BaseY, 0f));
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
            _modeFor.text = profile.Description;
            int intensity = (int)_focusedMode;
            int[] filled = { 3 - intensity, 1 + intensity, 3 - intensity };
            string[] words = { intensity == 0 ? "широкий" : intensity == 1 ? "средний" : "узкий",
                intensity == 0 ? "медленно" : intensity == 1 ? "средняя" : "быстро",
                intensity == 0 ? "широкая" : intensity == 1 ? "средняя" : "узкая" };
            for (int row = 0; row < 3; row++)
            {
                _modeValues[row].text = words[row];
                for (int cell = 0; cell < 3; cell++) _modeSegments[row * 3 + cell].EnableInClassList("mode-scale__segment--filled", cell < filled[row]);
            }
            _previewFromWidth = _previewWidth; _previewChange = Time.unscaledTime; _cardChange = Time.unscaledTime;

        }

        void TickDifficulty()
        {
            if (_modeSavedAt >= 0f)
            {
                if (Time.unscaledTime - _modeSavedAt >= .5f) Levels.LevelSession.Open("seed-hall");
                return;
            }
            var hub = RostokApp.Instance.Signals;
            var backSignal = RostokApp.Instance.Settings.HasAction3 ? hub.Current.State : ControlState.Rest;
            if (_difficultyBack.Step(backSignal, Time.unscaledDeltaTime, UiRoot.BackPressedThisFrame))
            { BackFromDifficulty(); return; }
            // Action 3 belongs to the mandatory-choice fallback here, so it must not emit a coach toast.
            if (hub.Current.State != ControlState.Both)
                DifficultySigns.Handle(hub.NavThisFrame, hub.Navigator.HoldProgress, hub.Navigator.HeldChannel);
        }

        void BackFromDifficulty()
        {
            if (_modeSavedAt < 0f) SceneManager.LoadScene("MainMenu");
        }

        void SyncDifficultyPreview()
        {
            var profile = DifficultyProfile.For(_focusedMode);
            float blend = Mathf.Clamp01((Time.unscaledTime - _previewChange) / .3f);
            _previewWidth = Mathf.Lerp(_previewFromWidth, profile.CorridorHalfHeight, Mathf.SmoothStep(0, 1, blend));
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
            var camera = Camera ? Camera.GetComponent<UnityEngine.Camera>() : UnityEngine.Camera.main;
            if (!camera || !DifficultySigns || !DifficultySigns.Top || _modeColumn == null) return;
            Rect root = _ui.Root.worldBound;
            Rect safe = _ui.Safe.worldBound;
            if (!(root.width > 0f && root.height > 0f && safe.width > 0f)) return;

            float gutter = Mathf.Min(_ui.TouchInput ? 162f : 128f, safe.width * .105f);
            float columnWidth = Mathf.Min(820f, (safe.width - 2f * gutter) * .53f);
            _modeColumn.style.left = gutter;
            _modeColumn.style.width = columnWidth;
            bool largeText = _ui.Root.ClassListContains("large-text");
            _modeColumn.EnableInClassList("mode-column--narrow", columnWidth < (largeText ? 700f : 610f));

            float left = (safe.xMin + gutter + columnWidth + 20f - root.xMin) / root.width;
            float right = (safe.xMax - gutter - root.xMin) / root.width;
            float bottom = 1f - (safe.yMax - root.yMin) / root.height;
            float height = safe.height / root.height;
            var top = DifficultySigns.Top;
            float depth = camera.WorldToViewportPoint(top.position).z;
            if (depth <= camera.nearClipPlane) return;

            // The composition extends left of the suspension point to include the robot and selection arrow.
            const float leftExtent = 3.25f, rightExtent = 1.5f;
            Vector3 start = camera.ViewportToWorldPoint(new Vector3(left, 0f, depth));
            Vector3 end = camera.ViewportToWorldPoint(new Vector3(right, 0f, depth));
            float availableWidth = Vector3.Distance(start, end);
            float scale = Mathf.Clamp(availableWidth / (leftExtent + rightExtent), .1f, 1.1f);
            float anchor = Mathf.Lerp(left, right, .5f) + (leftExtent - rightExtent) * .5f * scale * (right - left)
                / Mathf.Max(.001f, availableWidth);
            float topHeight = bottom + height * .54f + DifficultySigns.Spacing * scale
                / Vector3.Distance(camera.ViewportToWorldPoint(new Vector3(0f, 0f, depth)),
                    camera.ViewportToWorldPoint(new Vector3(0f, 1f, depth)));
            Vector3 target = camera.ViewportToWorldPoint(new Vector3(anchor, topHeight, depth));
            var signs = DifficultySigns.transform;
            Vector3 targetScale = _modeSignScale * scale;
            if (signs.localScale == targetScale && (target - top.position).sqrMagnitude < .000001f) return;
            signs.localScale = targetScale;
            signs.position += target - top.position;
            if (Robot) Robot.transform.localScale = _modeRobotScale * scale;
            foreach (var sign in DifficultySigns.GetComponentsInChildren<MenuSign>())
                sign.ConfigureSupport(DifficultySigns.Spacing * scale, DifficultySigns.IndexOf(sign) == 2, 0f);
        }

        void PickDifficulty(DifficultyLevel level)
        {
            if (_modeSavedAt >= 0f) return;
            var app = RostokApp.Instance;
            app.Settings.Difficulty = level; app.SaveSettings();
            _modeStatus.text = $"Режим «{DifficultyProfile.For(level).Title}» сохранён";
            _modeStatus.style.display = DisplayStyle.Flex;
            _modeSavedAt = Time.unscaledTime;
            DifficultySigns.SetVisible(false);
            app.Signals.Navigator.WaitForRelease();
        }
    }
}
