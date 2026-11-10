using Rostok.Core;
using UnityEngine;
namespace Rostok.Gameplay
{
    public sealed partial class TutorialController
    {
        readonly System.Collections.Generic.List<GameObject> _strengthRings = new System.Collections.Generic.List<GameObject>();
        float _strengthStartX;
        void ClearStrengthRings() { foreach(var ring in _strengthRings) if(ring) Destroy(ring); _strengthRings.Clear(); }
        void StartStrengthFlight()
        {
            _tutorial.ConfigureStrengthFlight(ControlTerms.GaugeMirrored ? ControlState.Up : ControlState.Down);
            _strengthStartX = _flight.X;
            if(TargetMarker) for(int i=0;i<TutorialBandFlight.RingCount;i++) {
                var ring=Instantiate(TargetMarker.gameObject,TargetMarker.parent);
                ring.name="Strength ring "+(i+1);
                ring.transform.position=WorldPoint(_strengthStartX+(i+1)*TutorialBandFlight.RingSpacing,StationY+TutorialBandFlight.RingHeight(i));
                ring.SetActive(true);_strengthRings.Add(ring);
            }
            ShowStrengthRing();
        }
        void ShowStrengthRing()
        {
            var band=_tutorial.StrengthFlight;var l=_tutorial.Current;
            l.Instruction=ControlTerms.HoldBand(band.Channel==ControlState.Up?1:2);
            _caption.UpdateAction($"Сила · кольцо {band.RingIndex+1} из {TutorialBandFlight.RingCount}",l.Instruction,band.Channel==ControlState.Up?1:2);
            _ui.Gauges.SetBand(band.Channel,band.BandMin,band.BandMax);
            _ui.Gauges.ShowTouchSlide(band.Channel);
        }
        void MoveStrengthFlight(float dt)
        {
            var band=_tutorial.StrengthFlight;
            _flight.Teleport(_strengthStartX+band.Distance,StationY+band.Height);
            for(int i=0;i<_strengthRings.Count;i++) if(i<band.RingsPassed&&_strengthRings[i]) _strengthRings[i].SetActive(false);
        }
    }
}
