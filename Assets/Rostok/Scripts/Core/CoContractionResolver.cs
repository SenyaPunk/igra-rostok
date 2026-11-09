namespace Rostok.Core
{
    // A movement policy; navigation and metrics continue to receive the physical channel state.
    public sealed class CoContractionResolver
    {
        bool _one, _two;
        ControlState _latest = ControlState.Up;
        public void Reset() { _one = _two = false; _latest = ControlState.Up; }
        public ProcessedSignal Resolve(ProcessedSignal signal, CoContractionMode mode)
        {
            bool riseOne = signal.Active1 && !_one, riseTwo = signal.Active2 && !_two;
            if (riseOne && !riseTwo) _latest = ControlState.Up;
            else if (riseTwo && !riseOne) _latest = ControlState.Down;
            else if (riseOne && riseTwo) _latest = ControlState.Up;
            _one = signal.Active1; _two = signal.Active2;
            if (mode == CoContractionMode.Stand || signal.State != ControlState.Both) return signal;
            var state = mode == CoContractionMode.First ? ControlState.Up : _latest;
            return new ProcessedSignal(signal.Smoothed1, signal.Smoothed2, signal.Active1, signal.Active2, state, signal.Intensity1, signal.Intensity2);
        }
    }
}
