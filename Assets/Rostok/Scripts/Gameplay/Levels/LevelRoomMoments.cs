using UnityEngine;
using Rostok.Core.Levels;
using Rostok.Runtime;
namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        readonly LineRenderer[] _fallLines = new LineRenderer[9];
        float _fallClock, _splashClock;
        const float WaterfallX = 59.3f;
        void MakeRoomMomentArt()
        {
            for(int i=0;i<_fallLines.Length;i++)_fallLines[i]=null;
            _fallClock=_splashClock=0;
            if(_spec.Id!="water-channels")return;
            var root=new GameObject("Декоративный водопад без столкновений").transform;root.SetParent(_mechanics,false);
            float top=_spec.Route.CenterAt(WaterfallX)+_spec.Profile.CorridorHalfHeight+1f;
            var water=SceneTransparent("Водопад: прозрачные струи за Ростком",new Color(.6f,.87f,.95f,.46f));
            for(int i=0;i<_fallLines.Length;i++) {
                var line=ArtLine("Струя водопада "+i,root,water,.09f,3);
                line.widthCurve=AnimationCurve.Constant(0,1,1);
                float x=WaterfallX+(i-4)*.12f;
                line.SetPosition(0,new Vector3(x,top,.8f));line.SetPosition(1,new Vector3(x,top*.5f,.8f));line.SetPosition(2,new Vector3(x,.24f,.8f));
                _fallLines[i]=line;
            }
            var pipe=ArtLine("Труба над водопадом",root,_brass,.12f,4);
            pipe.SetPositions(new[]{new Vector3(WaterfallX-.7f,0,1.1f),new Vector3(WaterfallX-.7f,top,1.1f),new Vector3(WaterfallX+.7f,top,1.1f),new Vector3(WaterfallX+.7f,0,1.1f)});
        }
        void SyncRoomMomentArt(LevelSimulation sim,float dt)
        {
            if(_spec.Id!="water-channels"||!_fallLines[0])return;
            bool motion=!(RostokApp.Instance&&RostokApp.Instance.Settings.Accessibility.ReduceMotion);
            _fallClock+=motion?dt:0;
            for(int i=0;i<_fallLines.Length;i++) {
                var line=_fallLines[i];line.widthMultiplier=.09f*(.8f+.2f*Mathf.Sin(_fallClock*4f+i));
                var mid=line.GetPosition(1);mid.x=WaterfallX+(i-4)*.12f+Mathf.Sin(_fallClock*3f+i)*.025f;line.SetPosition(1,mid);
            }
            _splashClock-=dt;
            if(Mathf.Abs(sim.Flight.X-WaterfallX)<.65f&&_splashClock<=0) {
                Atmosphere?.Burst(RobotVisualPoint+Vector3.down*.35f,"water");_splashClock=.35f;
            }
        }
    }
}
