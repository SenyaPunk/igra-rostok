using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Runtime;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class N3RobotCapture
    {
        IEnumerator ForegroundInspection()
        {
            _manifest.method="N3 art branch contract scene, current runtime bounds and HUD. Foreground-only on/off comparison; no Core replacement or M5 mechanic changes. Interaction hide tested through FollowCamera API.";
            bool perf=Array.IndexOf(Environment.GetCommandLineArgs(),"-rostokN3ForegroundPerf")>=0;
            if(perf){RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.Economy);Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;}
            foreach(var id in LevelCatalog.Ids)
            {
                Build(id);yield return Settle();var framing=_world.Foreground;
                if(!framing.enabled)
                {
                    // Matched to the pre-fix inspection frames, before the RC7 release hold.
                    float legacyX=id=="seed-hall"?4.5f:id=="water-channels"?4.66875f:4.6125f;
                    ResetForegroundFlightAt(legacyX);yield return Settle();framing.Refresh(1);
                    Verify(id+" foreground withheld",framing.VisibleCount==0&&framing.VisibleTriangles==0,"component disabled; no framing draws");
                    yield return ShotFile(id+"_02_after","RC7 floor stain removed / foreground disabled; matched pre-fix route position");
                    RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.Economy);yield return null;framing.Refresh(1);
                    Verify(id+" Economy foreground withheld",framing.VisibleCount==0,"visible="+framing.VisibleCount);
                    yield return ShotFile(id+"_economy_clear","foreground disabled in Economy too; atmosphere retained");
                    RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);yield return null;
                    bool clear=true;
                    for(int sample=0;sample<80;sample++)
                    {
                        ResetForegroundFlightAt(_spec.Route.Length*(sample+.5f)/80);yield return null;framing.Refresh(1);
                        clear&=framing.VisibleCount==0&&framing.VisibleTriangles==0;
                    }
                    Verify(id+" full route clear",clear,"80 production-camera route positions; framing absent");
                    continue;
                }
                Verify(id+" independent route points",framing&&framing.RoutePoints.Count>=3,"points="+framing.RoutePoints.Count);
                bool noShadows=true;
                foreach(var renderer in framing.GetComponentsInChildren<MeshRenderer>())noShadows&=renderer.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.Off&&!renderer.receiveShadows&&renderer.lightProbeUsage==UnityEngine.Rendering.LightProbeUsage.Off&&renderer.reflectionProbeUsage==UnityEngine.Rendering.ReflectionProbeUsage.Off&&renderer.gameObject.layer==Rostok.Gameplay.DecorationOverlay.Layer;
                Verify(id+" PNG overlay has no shadows or probes",noShadows,"unlit overlay layer; no depth or shadow caster pass");
                float first=-1,gap=-1,bestArea=0;int visibleFrames=0,emptyFrames=0,peak=0;bool safe=true;
                // Every sample uses production camera, current renderer bounds and the current live HUD.
                for(int i=0;i<80;i++)
                {
                    float x=_spec.Route.Length*(i+.5f)/80;
                    ResetForegroundFlightAt(x);for(int n=0;n<30;n++){Pose(.04f);yield return null;}
                    framing.Refresh(1);yield return null;
                    peak=Mathf.Max(peak,framing.VisibleCount);
                    if(framing.VisibleCount>0){visibleFrames++;float area=framing.VisibleCoverage;if(area>bestArea&&x<_spec.FinishX-8){bestArea=area;first=x;}}else{emptyFrames++;if(gap<0)gap=x;}
                    safe&=ForegroundSafe(framing);
                }
                Verify(id+" sweep avoids live bounds and UI",safe,"80 route samples; protected="+framing.ProtectedRectCount);
                Verify(id+" rare framing with clear gaps",visibleFrames>0&&visibleFrames<=56&&emptyFrames>0&&peak<=2,"visible="+visibleFrames+", clear="+emptyFrames+", max="+peak);
                if(first<0)throw new InvalidOperationException("No visible framing in "+id);
                ResetForegroundFlightAt(first);yield return Settle();framing.Refresh(1);
                if(perf)
                {
                    foreach(bool on in new[]{false,true})
                    {
                        framing.Suppressed=!on;framing.enabled=on;if(on)framing.Refresh(1);
                        Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;
                        Debug.Log("[N3ForegroundPerf] "+id+" enabled="+on+" target="+Application.targetFrameRate+" vsync="+QualitySettings.vSyncCount);
                        float warm=Time.realtimeSinceStartup+2;while(Time.realtimeSinceStartup<warm){Pose(Time.unscaledDeltaTime);yield return null;}
                        float start=Time.realtimeSinceStartup,last=start;var frames=new List<float>();long maxDraw=0;
                        using(var draw=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1))
                        {
                            while(Time.realtimeSinceStartup-start<6)
                            {
                                Pose(Time.unscaledDeltaTime);yield return null;float now=Time.realtimeSinceStartup;frames.Add((now-last)*1000);last=now;
                                if(draw.Valid&&draw.Count>0)maxDraw=Math.Max(maxDraw,draw.LastValue);
                            }
                            frames.Sort();float seconds=last-start;
                            var sample=new EconomySample{room=id,stage=on?"foreground-on":"foreground-off",device=SystemInfo.graphicsDeviceName,frames=frames.Count,seconds=seconds,averageFps=frames.Count/seconds,p95FrameMs=frames[Mathf.Min(frames.Count-1,Mathf.FloorToInt(frames.Count*.95f))],maximumDrawCalls=maxDraw,drawCounterValid=draw.Valid};
                            _manifest.performance.Add(sample);Verify(id+" "+sample.stage+" >=30 FPS",sample.averageFps>=30,"fps="+sample.averageFps+", p95="+sample.p95FrameMs+", draws="+maxDraw);Write();
                        }
                    }
                    continue;
                }
                framing.Suppressed=true;framing.Refresh(1);yield return ShotFile(id+"_01_before","same moment / framing off");
                framing.Suppressed=false;framing.Refresh(1);yield return null;framing.Refresh(1);Debug.Log("[N3ForegroundVisible] "+id+": count="+framing.VisibleCount+", area="+framing.VisibleCoverage+", opacity="+framing.Opacity);Verify(id+" selected after frame visibly framed",framing.VisibleCount>0,"visible="+framing.VisibleCount+", area="+framing.VisibleCoverage);yield return ShotFile(id+"_02_after","same moment / blurred foreground; selected maximum safe coverage="+bestArea);
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.Economy);yield return null;yield return null;framing.Refresh(1);
                Verify(id+" Economy foreground visible and safe",framing.VisibleCount>0&&ForegroundSafe(framing),"visible="+framing.VisibleCount+", area="+framing.VisibleCoverage);
                yield return ShotFile(id+"_economy_visible","same safe framing in Economy / Gaussian disabled");
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);yield return null;
                for(int frame=0;frame<6;frame++)
                {
                    ResetForegroundFlightAt(first+(frame-2)*1.45f);yield return Settle();framing.Refresh(1);
                    yield return ShotFile(id+"_v2_"+(frame+1).ToString("00"),"foreground passage, live bounds protected");
                }
                foreach(int fps in new[]{30,60})
                {
                    RostokApp.Instance.Graphics.SetDiagnosticOverride(fps==30?GraphicsQualityLevel.Economy:GraphicsQualityLevel.High);
                    ResetForegroundFlightAt(first-.15f);yield return Settle();
                    Application.targetFrameRate=fps;
                    float lastCamera=_world.SceneCamera.transform.position.x,lastAnchor=ForegroundAnchorScreenX(framing.RoutePoints[0]);
                    bool uniform=true;
                    for(int frame=0;frame<6;frame++)
                    {
                        float x=first-.15f+(frame+1)*_spec.Profile.ForwardSpeed/fps;
                        _sim.Flight.Teleport(x,_spec.Route.CenterAt(x));
                        Pose(1f/fps);framing.Refresh(1f/fps);
                        float nowCamera=_world.SceneCamera.transform.position.x,anchor=ForegroundAnchorScreenX(framing.RoutePoints[0]);
                        float depth=_world.SceneCamera.WorldToViewportPoint(_world.Point(0,0)).z;
                        float viewWidth=2*depth*Mathf.Tan(_world.SceneCamera.fieldOfView*Mathf.Deg2Rad*.5f)*_world.SceneCamera.aspect;
                        uniform&=Mathf.Abs((anchor-lastAnchor)+(nowCamera-lastCamera)/viewWidth*ForegroundFraming.Parallax)<.0001f;
                        lastCamera=nowCamera;lastAnchor=anchor;
                        yield return new WaitForEndOfFrame();
                        string adjacent=id+"_consecutive_"+fps+"_"+frame+".png";
                        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(_folder,adjacent));
                        _manifest.shots.Add(new Shot{file=adjacent,room=id,kind="adjacent rendered frame; cameraX="+nowCamera+"; anchor="+anchor,x=x});Write();
                    }
                    Verify(id+" continuous camera parallax "+fps,uniform,"6 consecutive frames; no quantization or blocker relocation");
                }
                RostokApp.Instance.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);Application.targetFrameRate=60;
                ResetForegroundFlightAt(first);yield return Settle();framing.Refresh(1);
                float screenA=ForegroundAnchorScreenX(framing.RoutePoints[0]);float backgroundA=_world.SceneCamera.WorldToViewportPoint(_world.Point(framing.RoutePoints[0],0)).x;float cameraA=_world.SceneCamera.transform.position.x;
                _sim.Flight.Teleport(first+.55f,_spec.Route.CenterAt(first+.55f));_world.FollowCamera.Snap(_world.Point(first+.55f,_spec.Route.CenterAt(first+.55f)));yield return Settle();
                float screenB=ForegroundAnchorScreenX(framing.RoutePoints[0]);float backgroundB=_world.SceneCamera.WorldToViewportPoint(_world.Point(framing.RoutePoints[0],0)).x;float cameraB=_world.SceneCamera.transform.position.x;
                float measuredRatio=Mathf.Abs((screenB-screenA)/(backgroundB-backgroundA));
                Verify(id+" foreground parallax faster than background",measuredRatio>1.8f&&measuredRatio<2.0f&&Mathf.Abs(cameraB-cameraA)>.1f,"measured ratio="+measuredRatio+", screen delta="+(screenB-screenA));
                yield return ShotFile(id+"_03_parallax","camera .55m farther / same route points");
                ResetForegroundFlightAt(gap);yield return Settle();framing.Refresh(1);yield return ShotFile(id+"_04_clear_gap","flight without framing");
                Verify(id+" gap remains clear",framing.VisibleCount==0,"visible="+framing.VisibleCount);
                // Exercise the production camera hide contract without modifying Core or driving M5 mechanics.
                ResetForegroundFlightAt(first);yield return Settle();
                var subject=_world.RobotCameraBounds;
                if(_world.InteractionSubjectBounds.size.sqrMagnitude>.001f)subject.Encapsulate(_world.InteractionSubjectBounds);
                _world.FollowCamera.SetInteraction(true,subject.center,5.5f);
                for(int f=0;f<24;f++){_world.FollowCamera.Advance(.04f);framing.Refresh(.04f);yield return null;}
                framing.Refresh(1);yield return ShotFile(id+"_05_interaction_clear","production interaction-camera API / foreground hidden, no Core interaction simulation");
                Verify(id+" interaction hides foreground",_world.InteractionCameraActive&&framing.VisibleCount==0,"interaction="+_world.InteractionCameraActive+", visible="+framing.VisibleCount);
            }
        }
        void ResetForegroundFlightAt(float x)
        {
            // Each teleport is an independent flight sample. Clear presentation held by a
            // previous finale sample; this never changes simulation state or level geometry.
            typeof(LevelWorldView).GetMethod("ConfigureLevelCamera",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(_world,null);
            ResetAt(x,_spec.Route.CenterAt(x));
        }
        float ForegroundAnchorScreenX(float x)
        {
            var camera=_world.SceneCamera;float depth=camera.WorldToViewportPoint(_world.Point(0,0)).z;
            float width=2*depth*Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad)*camera.aspect;
            return .5f+(_world.Point(x,0).x-camera.transform.position.x)/width*ForegroundFraming.Parallax;
        }
        static bool ForegroundSafe(ForegroundFraming framing)
        {
            foreach(var tile in framing.VisibleTiles)
            {
                if(tile.Overlaps(new Rect(.18001f,.25001f,.63998f,.49998f)))return false;
                foreach(var block in framing.ProtectedRects)if(tile.Overlaps(block))return false;
            }
            return true;
        }
    }
}
