using System.Collections;
using UnityEngine;
using Rostok.Core.Levels;
namespace Rostok.Gameplay.Levels
{
    public sealed partial class N3RobotCapture
    {
        IEnumerator LastGatesInspection()
        {
            _manifest.method="Every gate in merged UX room catalogue; gameplay and oblique views, common frame/shutter plane and local corridor height. Presentation only.";
            foreach(var id in LevelCatalog.Ids)
            {
                Build(id);yield return Settle();
                if(id=="water-channels")
                {
                    ResetForegroundFlightAt(59.3f);yield return Settle();
                    yield return ShotFile("water-channels_waterfall_removed","clear corridor at former waterfall");
                    Verify("waterfall and frame absent",GameObject.Find("Декоративный водопад без столкновений")==null&&GameObject.Find("Труба над водопадом")==null,"decorative waterfall disabled");
                }
                if(_spec.Sluices.Count==0){ResetForegroundFlightAt(_spec.Route.Length*.43f);yield return Settle();yield return ShotFile(id+"_no_gates","room has no gates");}
                for(int i=0;i<_spec.Sluices.Count;i++)
                {
                    var g=_spec.Sluices[i];ResetForegroundFlightAt(g.X-1.7f);yield return Settle();
                    _world.Foreground.Suppressed=true;
                    yield return ShotFile(id+"_gate_"+i+"_01_game","closed gate / gameplay camera");
                    var root=_world.GateAssemblyRoot(i);var frame=root.Find("Портал: плоскость YZ, проход вдоль X");var shutter=root.Find("Секционная подъемная створка");
                    Verify(id+" gate "+i+" shutter in frame",Mathf.Abs(shutter.localPosition.x-frame.localPosition.x)<.01f,"frame="+frame.localPosition+", shutter="+shutter.localPosition);
                    bool inside=true;int sections=0;
                    foreach(Transform section in shutter)if(section.gameObject.activeSelf){sections++;inside&=section.localScale.z>0&&section.localScale.z<=1;}
                    Verify(id+" gate "+i+" sections inside measured aperture",inside&&sections>0,"visible sections="+sections);
                    Verify(id+" gate "+i+" local corridor center",Mathf.Abs(_world.GatePassCenter(i).y-_world.Point(g.X,_spec.Route.CenterAt(g.X)).y)<.01f,"height="+_spec.Route.CenterAt(g.X));
                    _world.FollowCamera.enabled=false;var cam=_world.SceneCamera;var target=_world.GatePassCenter(i);
                    _world.DepthFocus.Suppressed=true;_world.DepthFocus.Refresh();
                    cam.transform.position=target+new Vector3(-4,.8f,-6);cam.transform.LookAt(target);
                    yield return ShotFile(id+"_gate_"+i+"_02_oblique","frame and shutter alignment / oblique");
                    var bounds=ArtFixtureGeometry.Bounds(frame);float distance=bounds.size.y/(2*Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f))*1.15f;
                    cam.transform.position=bounds.center+new Vector3(-.62f,.06f,-.78f)*distance;cam.transform.LookAt(bounds.center);
                    yield return ShotFile(id+"_gate_"+i+"_04_whole_frame","whole stone arch and shutter / geometry inspection without DOF");
                    cam.transform.position=target+new Vector3(-4,.8f,-6);cam.transform.LookAt(target);
                    _world.ArtPreviewGate(i,1,true,1);yield return ShotFile(id+"_gate_"+i+"_03_open","shutter fully in cassette");
                    Verify(id+" gate "+i+" opens clear",_world.GateVisualPassable(i),"passage clear");
                    cam.transform.rotation=Quaternion.identity;_world.FollowCamera.enabled=true;_world.DepthFocus.Suppressed=false;
                }
            }
        }
    }
}
