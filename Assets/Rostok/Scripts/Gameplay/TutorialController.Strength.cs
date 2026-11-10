using Rostok.Core;
using UnityEngine;
namespace Rostok.Gameplay
{
    public sealed partial class TutorialController
    {
        readonly System.Collections.Generic.List<GameObject> _strengthRings = new System.Collections.Generic.List<GameObject>();
        float _strengthStartX;
        GameObject _strengthPath;
        Material _strengthPathMaterial;
        void ClearStrengthRings() { foreach(var ring in _strengthRings) if(ring) Destroy(ring); _strengthRings.Clear(); if(_strengthPath) Destroy(_strengthPath); if(_strengthPathMaterial) Destroy(_strengthPathMaterial); }
        void StartStrengthFlight()
        {
            _tutorial.ConfigureStrengthFlight(ControlTerms.StrengthRiseChannel);
            _strengthStartX = _flight.X;
            if(TargetMarker) for(int i=0;i<TutorialBandFlight.RingCount;i++) {
                var ring=Instantiate(TargetMarker.gameObject,TargetMarker.parent);
                ring.name="Strength ring "+(i+1);
                ring.transform.position=WorldPoint(_strengthStartX+(i+1)*TutorialBandFlight.RingSpacing,StationY+TutorialBandFlight.RingHeight(i));
                ring.SetActive(true);_strengthRings.Add(ring);
            }
            DrawStrengthPath();
            ShowStrengthRing();
        }
        void DrawStrengthPath()
        {
            _strengthPath = new GameObject("Strength dotted diagonals");
            _strengthPath.transform.SetParent(transform,false);
            _strengthPathMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _strengthPathMaterial.color = new Color(.64f,.85f,.70f);
            for(int leg=0;leg<TutorialBandFlight.RingCount;leg++)
            {
                float fromY=leg==0?TutorialBandFlight.StartHeight:TutorialBandFlight.RingHeight(leg-1);
                Vector3 from=WorldPoint(_strengthStartX+leg*TutorialBandFlight.RingSpacing,StationY+fromY);
                Vector3 to=WorldPoint(_strengthStartX+(leg+1)*TutorialBandFlight.RingSpacing,StationY+TutorialBandFlight.RingHeight(leg));
                from.z=to.z=-.45f;
                for(int dash=0;dash<12;dash++)
                {
                    var go=new GameObject("Diagonal "+(leg+1)+" dash "+dash);
                    go.transform.SetParent(_strengthPath.transform,false);
                    var line=go.AddComponent<LineRenderer>();line.useWorldSpace=true;
                    line.sharedMaterial=_strengthPathMaterial;line.positionCount=2;
                    line.startWidth=line.endWidth=.026f;line.numCapVertices=2;
                    line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;
                    line.SetPosition(0,Vector3.Lerp(from,to,(dash+.15f)/12f));
                    line.SetPosition(1,Vector3.Lerp(from,to,(dash+.65f)/12f));
                }
            }
        }
        void ShowStrengthRing()
        {
            var band=_tutorial.StrengthFlight;var l=_tutorial.Current;
            l.Instruction=ControlTerms.StrengthInstruction(band.Channel==ControlState.Up?1:2,band.Rising);
            _caption.UpdateAction($"Сила · кольцо {band.RingIndex+1} из {TutorialBandFlight.RingCount}",l.Instruction,band.Channel==ControlState.Up?1:2);
            _ui.Gauges.SetBand(band.Channel,band.BandMin,band.BandMax);

        }
        void MoveStrengthFlight(float dt)
        {
            var band=_tutorial.StrengthFlight;
            if(band.Retrying) _caption.ShowHint(ControlTerms.StrengthRetryHint);
            _flight.Teleport(_strengthStartX+band.Distance,StationY+band.Height);
            for(int i=0;i<_strengthRings.Count;i++) if(i<band.RingsPassed&&_strengthRings[i]) _strengthRings[i].SetActive(false);
        }
    }
}
