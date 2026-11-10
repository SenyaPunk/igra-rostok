using UnityEngine;
using Rostok.Gameplay.Levels;
namespace Rostok.Gameplay
{
    public sealed partial class TutorialController
    {
        RobotCargoPresentation _plantingCargo;
        // Called by ReceiverBloom at the existing delivery success boundary. Does not
        // complete lessons, collect seeds or alter the simulation's stored count.
        public void BeginSeedPlanting(Transform target,int count=-1)
        {
            if(!Robot||!target||!SeedPrefab)return;
            if(_plantingCargo&&_plantingCargo.Busy)return;
            if(count<0)count=_flight!=null?_flight.Seeds.FindAll(seed=>seed.Collected).Count:0;
            _plantingCargo=Robot.GetComponent<RobotCargoPresentation>();
            if(!_plantingCargo){_plantingCargo=Robot.gameObject.AddComponent<RobotCargoPresentation>();_plantingCargo.Configure(Robot,SeedPrefab,UnityEngine.Camera.main);}
            Robot.CancelPayloadDrop();_plantingCargo.Deliver(target,count);
        }
        void LateUpdate()
        {
            if(!_plantingCargo)return;
            _plantingCargo.Aim();_plantingCargo.Advance(Time.deltaTime);
            if(_plantingCargo.Busy&&_phase==Phase.LessonDone)_doneTimer=Mathf.Max(_doneTimer,.12f);
        }
    }
}
