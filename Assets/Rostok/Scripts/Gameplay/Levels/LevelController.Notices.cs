using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.UIElements;
namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelController
    {
        Label _goalSeeds, _goalFlowers, _goalGates;
        int _liveNotice;
        bool _receiverNotice, _helpNotice;
        static string StationIcon(LevelSimulation sim) => sim.CurrentMode==RostokMode.Grip ? HintIcons.Grip : sim.CurrentMode==RostokMode.Gate ? HintIcons.GateBand : HintIcons.Water;
        void Announce(string text, string icon) { _liveNotice=0; _ui?.Notify(text,icon); }
        void UpdateActionNotice()
        {
            if (_phase != Phase.Playing || _simulation==null || _simulation.Finished) return;
            var sim=_simulation;
            if(sim.ActiveForceChannel==0)_helpNotice=false;
            if(sim.ActiveForceChannel>0 && sim.StationAge>=8f && !_helpNotice) {_helpNotice=true;Announce("Светлая полоса стала шире",StationIcon(sim));}
            if (sim.PauseHoldProgress>0) {
                _liveNotice=2; _ui.Notify(ControlTerms.Current.PauseStarting, "hold", .3f, sim.PauseHoldProgress); return;
            }
            if(sim.StationLeaveOffered) {
                _liveNotice=1; _ui.Notify("Не выходит? Отпусти руку — полетим дальше",StationIcon(sim),.3f); return;
            }
            if(sim.AwaitingRelease){_liveNotice=3;_ui.Notify(sim.CleanRelease?"Чисто! +100 · Отпусти руку":"Отпусти руку", "hold", .3f);return;}
            if(_liveNotice!=0) { _ui.HideNotification(); _liveNotice=0; }
            if(!_receiverNotice && _spec.FinalFlowerIndex<0 && sim.CurrentMode==RostokMode.Flight && sim.Flight.X>=_spec.FinishX-sim.Profile.ForwardSpeed*3f) {
                _receiverNotice=true; Announce(ControlTerms.Current.ReceiverNotice,"hold");
            }
        }
        Label AddGoal(string icon, string name)
        {
            var group=new VisualElement { name=name, pickingMode=PickingMode.Ignore };
            group.style.flexDirection=FlexDirection.Row; group.style.alignItems=Align.Center; group.style.marginLeft=8;
            group.Add(HintIcons.Create(icon,36));
            var label=new Label { pickingMode=PickingMode.Ignore }; label.style.fontSize=28; label.style.color=Paper;
            label.style.marginLeft=6; label.style.marginRight=8; group.Add(label); _seedHud.Add(group); return label;
        }
        void UpdateRoomGoals()
        {
            if(_goalFlowers==null) {
                _seedHud.Clear(); _seedHud.style.paddingTop=_seedHud.style.paddingBottom=4;
                if(_spec.Id!="greenhouse-heart") {
                    _goalSeeds=AddGoal(HintIcons.Grip,"goal-seeds");
                    if(_spec.Sluices.Count>0) _goalGates=AddGoal(HintIcons.GateBand,"goal-gates");
                }
                _goalFlowers=AddGoal(HintIcons.Water,"goal-flowers");
            }
            if(_goalSeeds!=null) _goalSeeds.text=$"{_simulation.Result.SeedsCollected}/{_simulation.Result.SeedsTotal}";
            if(_goalGates!=null) _goalGates.text=$"{_simulation.Result.GatesOpened}/{_spec.Sluices.Count}";
            _goalFlowers.text=$"{_simulation.Result.FlowersWatered}/{_simulation.Result.FlowersTotal}";
        }
    }
}
