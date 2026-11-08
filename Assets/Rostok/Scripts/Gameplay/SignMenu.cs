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

        public void Build(IList<MenuEntry> entries)
        {
            foreach (var s in _signs) if (s) Destroy(s.gameObject);
            _signs.Clear(); _entries.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var sign = Instantiate(SignPrefab, Top.position + Vector3.down * Spacing * i, Top.rotation, transform);
                sign.name = "Sign_" + i;
                sign.SetText(e.Label, e.Note);
                sign.SetEnabled(e.Enabled);
                // Лёгкая асимметрия: таблички висят чуть вразнобой, как в настоящей оранжерее.
                sign.transform.position += new Vector3(((i * 37) % 5 - 2) * 0.04f, 0f, ((i * 53) % 3 - 1) * 0.05f);
                _signs.Add(sign); _entries.Add(e);
            }
            Index = 0;
            _robotPos = AnchorOf(0);
            Highlight();
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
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
            Index = Mathf.Clamp(i, 0, _entries.Count - 1);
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
                        Message?.Invoke("Обе мышцы сразу не считаются. Расслабься и напряги одну.", true);
                        audio.Play("coactivation_soft", 0.7f);
                        break;
                }
            }
            for (int i = 0; i < _signs.Count; i++) _signs[i].SetProgress(i == Index ? holdProgress : 0f, held == ControlState.Down);
            if (Robot) { Robot.SetReach(_pendingAction >= 0f ? 1f : holdProgress); }
        }

        /// <summary>Касание таблички (для сопровождающего, если разрешено).</summary>
        public void Tap(int index)
        {
            if (!RostokApp.Instance.Settings.Accessibility.TouchMenus || _pendingAction >= 0f) return;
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
            _signs[Index].Confirmed();
            Robot?.Grip(true);
            audio.Play("ui_confirm");
            _pending = entry.OnConfirm;
            _pendingAction = ConfirmDelay;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_pendingAction >= 0f)
            {
                _pendingAction -= dt;
                if (_pendingAction < 0f)
                {
                    Robot?.Grip(false);
                    var a = _pending; _pending = null;
                    a?.Invoke();
                }
            }
            if (!Robot || !_visible) return;
            // Робот перелетает к выбранной табличке с пружинным сглаживанием; наклон — от вертикальной скорости.
            var target = AnchorOf(Index);
            var prev = _robotPos;
            _robotPos = Vector3.SmoothDamp(_robotPos, target, ref _robotVel, 0.28f, 12f, dt);
            var s = RostokApp.Instance.Signals.Current;
            Robot.Apply(_robotPos, (_robotPos.y - prev.y) / Mathf.Max(dt, 1e-4f), s.State, s.ActiveIntensity, dt);
        }
    }
}
