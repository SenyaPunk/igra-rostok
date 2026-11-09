using System;
using System.Collections;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using Unity.Profiling;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class N3RobotCapture
    {
        [Serializable] sealed class EconomySample
        {
            public string room,stage,quality="Economy",device;
            public float averageFps,p95FrameMs,seconds;
            public long maximumDrawCalls;
            public bool drawCounterValid;
            public int frames;
        }
        IEnumerator EconomyPerformance()
        {
            // A separate player run: screenshot writes and video encoding are absent.
            foreach(string room in LevelCatalog.Ids)
            {
                Build(room);
                foreach(bool finish in new[]{false,true})
                {
                    float x=finish?_spec.FinishX-2f:_spec.FinishX*.5f;
                    if(finish&&room=="greenhouse-heart")x=_spec.Flowers[_spec.FinalFlowerIndex].X;
                    ResetAt(x,_spec.Route.CenterAt(x));yield return Settle();
                    if(finish&&room=="greenhouse-heart")
                    {
                        int final=_spec.FinalFlowerIndex;var flower=_spec.Flowers[final];
                        for(int frame=0;frame<140;frame++)
                        {
                            _sim.Flight.Teleport(flower.X,flower.Y+.7f);_signal=frame>=14&&frame<20?Signal(ControlState.Both,.5f):frame>=25?Signal(ControlState.Up,(flower.Min+flower.Max)*.5f):Signal(ControlState.Rest,0);_sim.Step(_signal,.04f);Pose(.04f);yield return null;
                        }
                    }
                    float warm=Time.realtimeSinceStartup+2;
                    while(Time.realtimeSinceStartup<warm){Pose(Time.unscaledDeltaTime);yield return null;}
                    var frames=new List<float>();float start=Time.realtimeSinceStartup,last=start;
                    long maxDraw=0;
                    using(var draw=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1))
                    {
                        while(Time.realtimeSinceStartup-start<6f)
                        {
                            _signal=Signal(ControlState.Rest,0);_sim.Step(_signal,Time.unscaledDeltaTime);_sim.Flight.Teleport(x,_spec.Route.CenterAt(x));
                            Pose(Time.unscaledDeltaTime);yield return null;
                            float now=Time.realtimeSinceStartup;frames.Add((now-last)*1000f);last=now;
                            if(draw.Valid&&draw.Count>0)maxDraw=Math.Max(maxDraw,draw.LastValue);
                        }
                        frames.Sort();float seconds=last-start;
                        var sample=new EconomySample{room=room,stage=finish?"finish":"middle",device=SystemInfo.graphicsDeviceName,frames=frames.Count,seconds=seconds,averageFps=frames.Count/seconds,p95FrameMs=frames[Mathf.Min(frames.Count-1,Mathf.FloorToInt(frames.Count*.95f))],drawCounterValid=draw.Valid,maximumDrawCalls=maxDraw};
                        _manifest.performance.Add(sample);Verify(room+" "+sample.stage+" Economy >=30 FPS",sample.averageFps>=30f,"fps="+sample.averageFps+", p95ms="+sample.p95FrameMs);Write();
                    }
                }
            }
        }
    }
}
