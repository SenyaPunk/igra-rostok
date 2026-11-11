using System;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>Пункт 3D-меню.</summary>
    public sealed class MenuEntry
    {
        public string Label;
        public string Note;
        public Action OnConfirm;
        public bool Enabled = true;
        public string DisabledReason;
    }

    /// <summary>
    /// Меню внутри сцены: таблички висят столбиком, робот парит у выбранной.
    /// Канал 1 коротко — робот поднимается к табличке выше, канал 2 — опускается к нижней.
    /// Удержание — клешня тянется, на табличке прорастает росток; по заполнению робот берёт табличку.
    /// Это то же движение, что и в тренировке, поэтому меню само учит раскладке каналов.
    /// </summary>
    public sealed class SignMenu : MonoBehaviour
    {
        public MenuSign SignPrefab;
        [Tooltip("Точка подвеса верхней таблички. Остальные — ниже с шагом Spacing.")]
        public Transform Top;
        public float Spacing = 1.15f;
        public RobotRig Robot;
        [Tooltip("Смещение робота от таблички, если у префаба нет RobotAnchor.")]
        public Vector3 RobotOffset = new Vector3(-1.35f, -0.15f, -0.2f);
        [Tooltip("Задержка между подтверждением и действием — чтобы успела сыграть анимация захвата.")]
        public float ConfirmDelay = 0.55f;
        [Tooltip("Поворачиваться к табличке только при действии, затем возвращаться к зрителю.")]
        public bool FaceViewerWhenIdle = true;
        [Tooltip("Небольшой поворот от камеры к выбранной табличке, в градусах.")]
        [Range(0f, 90f)] public float MenuTurnDegrees = RobotRig.DefaultMenuTurnDegrees;

        readonly List<MenuSign> _signs = new List<MenuSign>();
        readonly List<MenuEntry> _entries = new List<MenuEntry>();
        public int Index { get; private set; }
        public MenuEntry Current => Index >= 0 && Index < _entries.Count ? _entries[Index] : null;
        public event Action<MenuEntry> SelectionChanged;
        /// <summary>Сообщение для подписи (недоступный пункт, совместная активация).</summary>
        public event Action<string, bool> Message;

        Vector3 _robotPos, _robotVel;
        float _pendingAction = -1f;
        Action _pending;
        bool _visible = true;
        float _attentionRemaining, _holdProgress;
        bool _grabbed;

        void Awake() { if (!GetComponent<MenuSignPointerInput>()) gameObject.AddComponent<MenuSignPointerInput>(); }

        void OnEnable() => ConfigureRobotAnimation();

        public void ConfigureRobotAnimation()
        {
            // Apply the shared style to existing scene components as well as new ones.
            FaceViewerWhenIdle = true;
            MenuTurnDegrees = RobotRig.DefaultMenuTurnDegrees;
        }

        public void Build(IList<MenuEntry> entries)
        {
            ConfigureRobotAnimation();
            foreach (var s in _signs) if (s) Destroy(s.gameObject);
            _signs.Clear(); _entries.Clear();
            // Keep a fifth main-menu entry above the footer, including its suspension hooks.
            float fit = entries.Count > 4 ? 0.85f : 1f;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var sign = Instantiate(SignPrefab, Top.position + Vector3.down * (Spacing * fit) * i, Top.rotation, transform);
                sign.transform.localScale *= fit;
                sign.name = "Sign_" + i;
                // На табличке — название; Note используется для отметки рекомендации в выборе уровня.
                sign.SetText(e.Label, e.Note); // Note stays hidden; recommendation still styles the rim.
                sign.SetEnabled(e.Enabled);
                // Aligned fixed posts form one continuous bracket from the top sign to the floor.
                sign.ConfigureSupport(Spacing * fit, i == entries.Count - 1, 0f);
                _signs.Add(sign); _entries.Add(e);
            }
            Index = 0;
            _attentionRemaining = _holdProgress = 0f;
            _robotPos = AnchorOf(0);
            Highlight();
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (!visible)
            {
                _attentionRemaining = _holdProgress = 0f;
                if (Robot)
                {
                    Robot.Grip(false);
                    Robot.SetArmTarget(null, 0f);
                    if (FaceViewerWhenIdle)
                    {
                        var camera = Camera.main;
                        Robot.SetMenuFacing(camera ? camera.transform.position - Robot.transform.position : Vector3.back);
                    }
                }
            }
            foreach (var s in _signs) if (s) s.gameObject.SetActive(visible);
        }

        Vector3 AnchorOf(int i)
        {
            if (i < 0 || i >= _signs.Count) return transform.position;
            var s = _signs[i];
            return s.RobotAnchor ? s.RobotAnchor.position : s.transform.position + RobotOffset;
        }

        public void Select(int i)
        {
            if (_entries.Count == 0) return;
            int next = Mathf.Clamp(i, 0, _entries.Count - 1);
            if (next != Index) _attentionRemaining = 0.85f;
            Index = next;
            _holdProgress = 0f;
            Highlight();
            SelectionChanged?.Invoke(_entries[Index]);
        }

        void Highlight()
        {
            for (int i = 0; i < _signs.Count; i++) _signs[i].SetSelected(i == Index);
        }

        /// <summary>Вызывается экраном каждый кадр с событием навигации.</summary>
        public void Handle(NavEvent e, float holdProgress, ControlState held)
        {
            if (!_visible || _entries.Count == 0) return;
            _holdProgress = e == NavEvent.Confirm ? 1f
                : held == ControlState.Up || held == ControlState.Down ? Mathf.Clamp01(holdProgress) : 0f;
            var audio = RostokApp.Instance.Audio;
            if (_pendingAction < 0f)
            {
                switch (e)
                {
                    case NavEvent.Previous:
                        if (Index > 0) { Select(Index - 1); audio.Play("ui_move"); }
                        else { _signs[Index].Nudge(-3f); audio.Play("ui_back", 0.5f); }
                        break;
                    case NavEvent.Next:
                        if (Index < _entries.Count - 1) { Select(Index + 1); audio.Play("ui_move", 1f, 0.92f); }
                        else { _signs[Index].Nudge(3f); audio.Play("ui_back", 0.5f); }
                        break;
                    case NavEvent.Confirm:
                        ConfirmCurrent();
                        break;
                    case NavEvent.CoActivation:
                        // Coaching is emitted only through SignalHub.CoachThisFrame.
                        break;
                }
            }
            var cue = RostokApp.Instance.Signals.CoachThisFrame;
            if (cue != CoachCue.None) { Message?.Invoke(CoActivationCoach.TextFor(cue), true); audio.Play("coactivation_soft", 0.7f); }
            for (int i = 0; i < _signs.Count; i++) _signs[i].SetProgress(i == Index ? holdProgress : 0f, held == ControlState.Down);
        }

        /// <summary>Касание таблички (для сопровождающего, если разрешено).</summary>
        public void Tap(int index)
        {
            if (!_visible || index < 0 || index >= _entries.Count || !RostokApp.Instance.Settings.Accessibility.TouchMenus || _pendingAction >= 0f) return;
            Select(index);
            ConfirmCurrent();
        }

        public int IndexOf(MenuSign sign) => _signs.IndexOf(sign);

        void ConfirmCurrent()
        {
            var entry = _entries[Index];
            var audio = RostokApp.Instance.Audio;
            if (!entry.Enabled)
            {
                _signs[Index].Locked();
                audio.Play("ui_back", 0.7f);
                Message?.Invoke(entry.DisabledReason ?? "Пока недоступно", false);
                return;
            }
            audio.Play("ui_confirm");
            _pending = entry.OnConfirm;
            _pendingAction = ConfirmDelay;
            _grabbed = false;
            // После удержания рука уже у края. При касании сначала успеваем повернуться и дотянуться.
            if (!FaceViewerWhenIdle || _holdProgress >= 0.85f) GrabCurrent();
        }

        void GrabCurrent()
        {
            _grabbed = true;
            _signs[Index].Confirmed(Robot ? Robot.transform.position : _signs[Index].transform.position);
            Robot?.Grip(true);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_pendingAction >= 0f)
            {
                _pendingAction -= dt;
                if (!_grabbed && _pendingAction <= ConfirmDelay - Mathf.Min(0.28f, ConfirmDelay * 0.5f)) GrabCurrent();
                if (_pendingAction < 0f)
                {
                    Robot?.Grip(false);
                    Robot?.SetArmTarget(null, 0f);
                    _holdProgress = 0f;
                    var a = _pending; _pending = null;
                    a?.Invoke();
                }
            }
            if (Robot && _visible && _signs.Count > 0) AnimateRobot(dt, RostokApp.Instance.Signals.Current);
        }

        void AnimateRobot(float dt, ProcessedSignal signal)
        {
            if (!Robot || !_visible || _signs.Count == 0) return;
            // Робот перелетает к выбранной табличке с пружинным сглаживанием; наклон — от вертикальной скорости.
            var target = AnchorOf(Index);
            var prev = _robotPos;
            _robotPos = Vector3.SmoothDamp(_robotPos, target, ref _robotVel, 0.28f, 12f, dt);
            var sign = _signs[Index];
            Vector3 grip = sign.GripPoint ? sign.GripPoint.position : sign.transform.position;
            bool confirming = _pendingAction >= 0f;
            float reach = confirming ? 1f : Mathf.SmoothStep(0f, 1f, _holdProgress);
            if (confirming || _holdProgress > 0.06f) _attentionRemaining = 0.5f;
            else _attentionRemaining = Mathf.Max(0f, _attentionRemaining - dt);

            // Контакт решается по настоящим концам пальцев, без подтягивания корпуса к табличке.
            if (FaceViewerWhenIdle)
            {
                Robot.PoseForMenu(_robotPos, _attentionRemaining > 0f ? grip : (Vector3?)null, reach,
                    confirming ? (float?)null : Mathf.InverseLerp(0.6f, 1f, _holdProgress), MenuTurnDegrees);
            }
            else Robot.SetReachTarget(reach > 0.001f ? grip : (Vector3?)null, reach);
            Robot.Apply(_robotPos, (_robotPos.y - prev.y) / Mathf.Max(dt, 1e-4f), signal.State, signal.ActiveIntensity, dt);
        }
    }
}
