using UnityEngine;

namespace Rostok.Gameplay
{
    public sealed partial class RobotRig
    {
        public const float DefaultMenuTurnDegrees = 48f;

        Vector3 _menuChoiceTarget;
        float _menuChoiceLease, _menuChoiceAttention, _menuChoiceHold, _menuChoiceConfirm;
        bool _menuChoiceOwned, _applyingMenuChoice;

        /// <summary>Shared pose for world signs and notebook choices. This never moves the body.</summary>
        public void PoseForMenu(Vector3 position, Vector3? target, float reach, float? gripForce = null,
            float turnDegrees = DefaultMenuTurnDegrees)
        {
            var camera = Camera.main;
            Vector3 viewer = camera ? camera.transform.position - position : Vector3.back;
            Vector3 direction = Vector3.ProjectOnPlane(viewer, Vector3.up);
            if (target.HasValue)
            {
                Vector3 toward = Vector3.ProjectOnPlane(target.Value - position, Vector3.up);
                float yaw = Vector3.SignedAngle(direction, toward, Vector3.up);
                float limit = Mathf.Clamp(turnDegrees, 0f, 90f);
                direction = Quaternion.AngleAxis(Mathf.Clamp(yaw, -limit, limit), Vector3.up) * direction;
            }
            SetMenuFacing(direction);
            SetArmTarget(target.HasValue && reach > .001f ? target : null, reach);
            if (gripForce.HasValue) SetGripForce(gripForce.Value);
        }

        /// <summary>Renewed by the active notebook, with unscaled animation even while paused.</summary>
        public void PresentMenuChoice(Vector3 target, float hold, bool selectionChanged = false, bool confirmed = false)
        {
            _menuChoiceOwned = true;
            _menuChoiceTarget = target;
            _menuChoiceLease = .2f;
            _menuChoiceHold = Mathf.Clamp01(hold);
            if (selectionChanged) _menuChoiceAttention = .85f;
            if (confirmed)
            {
                _menuChoiceAttention = .85f;
                _menuChoiceConfirm = .4f;
                Grip(true);
            }
        }

        public void ClearMenuChoice()
        {
            if (!_menuChoiceOwned) return;
            _menuChoiceOwned = false;
            _menuChoiceLease = _menuChoiceAttention = _menuChoiceHold = _menuChoiceConfirm = 0f;
            SetArmTarget(null, 0f);
            Grip(false);
            SetStationFacing(null, true);
        }

        void AdvanceMenuChoice(float dt)
        {
            if (!_menuChoiceOwned) return;
            _menuChoiceLease -= dt;
            if (_menuChoiceLease < 0f) { ClearMenuChoice(); return; }
            _menuChoiceConfirm = Mathf.Max(0f, _menuChoiceConfirm - dt);
            float hold = _menuChoiceConfirm > 0f ? 1f : _menuChoiceHold;
            if (hold > .06f) _menuChoiceAttention = .5f;
            else _menuChoiceAttention = Mathf.Max(0f, _menuChoiceAttention - dt);
            float reach = Mathf.SmoothStep(0f, 1f, hold);
            _applyingMenuChoice = true;
            PoseForMenu(transform.position, _menuChoiceAttention > 0f ? _menuChoiceTarget : (Vector3?)null,
                reach, Mathf.InverseLerp(.6f, 1f, hold));
            _applyingMenuChoice = false;
        }
    }
}
