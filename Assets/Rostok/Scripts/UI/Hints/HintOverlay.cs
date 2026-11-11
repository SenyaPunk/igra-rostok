using System;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    public static class LevelIntroCard
    {
        static readonly LevelIntroPolicy Policy = new LevelIntroPolicy();

        /// <summary>Новое занятие: вводные карточки снова покажутся при первом входе в каждую комнату.</summary>
        public static void BeginSession() => Policy.BeginSession();

        public static string SceneId(string roomId, bool hover)
        {
            string room = roomId == "water-channels" ? "water" : roomId == "greenhouse-heart" ? "heart" : roomId;
            string id = "intro_" + room.Replace('-', '_');
            return hover && Resources.Load<VectorSceneAsset>("Hints/Scenes/" + id + "_hover") ? id + "_hover" : id;
        }
        public static void Show(string roomId, Action onDone)
        {
            var app = RostokApp.Instance;
            if (app && !Policy.ShouldShow(roomId, app.Settings.ShowRepeatedRoomIntros)) { onDone?.Invoke(); return; }
            HintOverlay.Show(SceneId(roomId, app && app.Settings.HoverHooks), false, onDone);
        }
    }
    public static class FinaleScene
    {
        public static void Play(Action onDone) => HintOverlay.Show("finale", true, onDone);
    }

    // Owns input for the lifetime of the card, including callback and scene-unload cleanup.
    public sealed class HintOverlay : MonoBehaviour
    {
        VisualElement _overlay, _card, _progress;
        UiRoot _ui;
        Label _caption;
        Action _onDone;
        Button _begin;
        public bool Ready { get; private set; }
        bool _closed, _navigationBefore, _fullScreen, _layoutValid, _confirming;
        float _elapsed, _duration;
        public VectorScenePlayer Player { get; private set; }
        public static HintOverlay Active { get; private set; }

        public static void Show(string scene, bool fullScreen, Action onDone)
        {
            Active?.Finish();
            var ui = FindFirstObjectByType<UiRoot>();
            if (!ui) { Debug.LogWarning("Hint scene has no UiRoot: " + scene); onDone?.Invoke(); return; }
            var overlay = ui.gameObject.AddComponent<HintOverlay>();
            overlay.Initialize(ui, scene, fullScreen, onDone);
        }
        void Initialize(UiRoot ui, string scene, bool fullScreen, Action onDone)
        {
            Active = this; _ui = ui; _onDone = onDone; _fullScreen = fullScreen;
            var hub = RostokApp.Instance.Signals;
            _navigationBefore = hub.NavigationSuspended; hub.NavigationSuspended = true;
            _overlay = new VisualElement { name = "hint-overlay" }; _overlay.AddToClassList("hint-overlay");
            _overlay.EnableInClassList("hint-overlay--finale", fullScreen);
            _card = new VisualElement { name = "hint-card" }; _card.AddToClassList("hint-card");
            Player = new VectorScenePlayer(); _card.Add(Player);
            _caption = new Label(); _caption.AddToClassList("hint-caption"); _card.Add(_caption);
            _card.style.visibility = Visibility.Hidden;
            var track = new VisualElement(); track.AddToClassList("hint-timeline");
            _progress = new VisualElement(); _progress.AddToClassList("hint-timeline__fill"); track.Add(_progress); if (!fullScreen) _card.Add(track);
            if(!fullScreen) {
                _begin=new Button(RequestFinish) {text="Начать полёт",name="begin-flight"}; _begin.SetEnabled(true);
                _begin.RegisterCallback<FocusInEvent>(_ => _ui.PresentRobotChoice(this, _begin, 0f, changed: true));
                _begin.RegisterCallback<PointerEnterEvent>(_ => _ui.PresentRobotChoice(this, _begin, 0f, changed: true));
                _begin.style.fontSize=30; _begin.style.height=58; _card.Add(_begin);
            }
            _overlay.Add(_card); ui.Root.Add(_overlay);
            _overlay.RegisterCallback<PointerDownEvent>(e => { e.StopImmediatePropagation(); RequestFinish(); }, TrickleDown.TrickleDown);
            Player.CaptionChanged += text => _caption.text = HintText.Resolve(text, scene);
            if (Player.Load(scene)) { Player.ConfigureGaugeSide(1,RostokApp.Instance.Settings.HealthyHand==HealthyHand.Left); Player.Loop = false; _duration = Player.Scene.Duration; _caption.text = HintText.Resolve(Player.Caption, scene); }
            else { _duration = 6; Debug.LogWarning("Hint scene is not ready: " + scene); }
            Player.Pause();
            _overlay.RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            _ui.Root.RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            _ui.Safe.RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            Layout();
        }
        void OnGeometryChanged(GeometryChangedEvent _) => Layout();
        static bool ValidBounds(Rect bounds) => bounds.width > 0f && bounds.height > 0f &&
            !float.IsNaN(bounds.x) && !float.IsNaN(bounds.y) &&
            !float.IsInfinity(bounds.x) && !float.IsInfinity(bounds.y) &&
            !float.IsInfinity(bounds.width) && !float.IsInfinity(bounds.height);
        void Layout()
        {
            if (_closed) return;
            var root = _ui.Root.worldBound;
            var bounds = _overlay.worldBound;
            var safe = _ui.Safe.worldBound;
            if (!ValidBounds(root) || !ValidBounds(bounds) || !ValidBounds(safe) || safe.width <= 48f || safe.height <= 48f)
            {
                _layoutValid = false; _card.style.visibility = Visibility.Hidden; Player.Pause();
                return;
            }
            // Safe is laid out after Root on a newly opened scene. Never assign negative
            // card dimensions, and listen to Safe so its first valid size re-centers us.
            float w = _fullScreen ? bounds.width : Mathf.Min(980, safe.width - 48);
            float h = _fullScreen ? bounds.height : Mathf.Min(680, safe.height - 48);
            _card.style.width = w; _card.style.height = h;
            _card.style.left = _fullScreen ? 0 : safe.xMin - bounds.xMin + (safe.width - w) * .5f;
            _card.style.top = _fullScreen ? 0 : safe.yMin - bounds.yMin + (safe.height - h) * .5f;
            _card.style.visibility = Visibility.Visible;
            if (!_layoutValid) { _layoutValid = true; Player.Play(); }
        }
        void Update()
        {
            if (_closed) return;
            if (!_layoutValid) { Layout(); if (!_layoutValid) return; }
            if (!_fullScreen && _begin != null) _ui.PresentRobotChoice(this, _begin, _confirming ? 1f : 0f);
            _elapsed += Time.unscaledDeltaTime;
            _progress.style.width = Length.Percent(100 * (Player.Scene != null ? Player.Progress : Mathf.Clamp01(_elapsed / _duration)));
            bool ended = Player.Scene != null ? Player.Progress >= 1f : _elapsed >= _duration;
            if(ended) { Ready=true; _begin?.SetEnabled(true); if(_fullScreen) Finish(); }
            if(!_fullScreen && UiRoot.BackPressedThisFrame) {
                _onDone=null; Finish(); Rostok.Gameplay.Levels.LevelSession.OpenSelection();
            }
        }
        void RequestFinish()
        {
            if (_closed || _confirming) return;
            if (!_fullScreen && _begin != null && _ui.PresentRobotChoice(this, _begin, 1f, confirmed: true))
            {
                _confirming = true;
                _begin.schedule.Execute(Finish).StartingIn(350);
            }
            else Finish();
        }

        public void Finish()
        {
            if (_closed) return;
            _closed = true; Cleanup();
            var done = _onDone; _onDone = null; Destroy(this); done?.Invoke();
        }
        void Cleanup()
        {
            _ui?.ClearRobotChoice(this);
            _overlay?.UnregisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            _ui?.Root?.UnregisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            _ui?.Safe?.UnregisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            Player?.Pause(); _overlay?.RemoveFromHierarchy();
            if (Active == this) Active = null;
            if (RostokApp.Instance)
            {
                var hub = RostokApp.Instance.Signals;
                hub.NavigationSuspended = _navigationBefore; hub.Navigator.WaitForRelease();
            }
        }
        void OnDestroy() { if (!_closed) { _closed = true; Cleanup(); _onDone = null; } }
    }
}
