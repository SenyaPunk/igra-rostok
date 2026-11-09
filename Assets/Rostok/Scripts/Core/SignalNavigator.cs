namespace Rostok.Core
{
    public enum NavEvent { None, Previous, Next, Confirm, CoActivation }

    /// <summary>
    /// Управление интерфейсом только двумя сигналами (требование ТЗ: без тача и свайпов).
    /// Короткое изолированное сокращение канала 1 — шаг вверх, канала 2 — шаг вниз.
    /// Удержание любого одного канала дольше HoldToConfirmSeconds — выбор.
    /// Совместная активация отменяет текущее действие и подсказывает разделить каналы.
    /// Действие срабатывает при отпускании (коротко) или по заполнению (удержание), поэтому один импульс = одно действие.
    /// </summary>
    public sealed class SignalNavigator
    {
        public float HoldSeconds { get; set; }

        ControlState _held = ControlState.Rest;
        float _heldTime;
        bool _consumed;      // удержание уже засчитано или отменено, ждём полного покоя
        bool _coActivated;

        public SignalNavigator(float holdSeconds) { HoldSeconds = holdSeconds; }

        /// <summary>Доля заполнения удержания 0..1 (для кольца/стебелька на выбранном пункте).</summary>
        public float HoldProgress => _consumed || _held == ControlState.Rest ? 0f : MathUtil.Clamp01(_heldTime / HoldSeconds);
        /// <summary>Какой канал сейчас удерживается (Up/Down) или Rest.</summary>
        public ControlState HeldChannel => _consumed ? ControlState.Rest : _held;

        public void Reset()
        {
            _held = ControlState.Rest; _heldTime = 0f; _consumed = false; _coActivated = false;
        }

        /// <summary>Consume the current gesture when returning from a modal workflow.</summary>
        public void WaitForRelease()
        {
            Reset();
            _consumed = true;
        }

        public NavEvent Step(ControlState state, float dt)
        {
            if (state == ControlState.Both)
            {
                bool first = !_coActivated;
                _coActivated = true;
                _consumed = true;
                _held = ControlState.Rest;
                _heldTime = 0f;
                return first ? NavEvent.CoActivation : NavEvent.None;
            }

            if (state == ControlState.Rest)
            {
                var result = NavEvent.None;
                if (!_consumed && _held != ControlState.Rest)
                    result = _held == ControlState.Up ? NavEvent.Previous : NavEvent.Next;
                Reset();
                return result;
            }

            // Изолированный канал (Up или Down).
            if (_consumed) return NavEvent.None; // после выбора/совместной активации ждём покоя
            if (_held != state)
            {
                // Переключение с одного канала на другой без паузы: прежний импульс не считается.
                if (_held != ControlState.Rest) { _consumed = true; _held = ControlState.Rest; return NavEvent.None; }
                _held = state;
                _heldTime = 0f;
            }
            _heldTime += dt;
            if (_heldTime >= HoldSeconds)
            {
                _consumed = true;
                return NavEvent.Confirm;
            }
            return NavEvent.None;
        }
    }
}
