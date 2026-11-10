using System;
using System.Collections;
using System.Collections.Generic;
using Rostok.Core.Levels;
using Rostok.Core;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using UnityEngine;
namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        IEnumerator M5VarietyFrames(LevelController controller,HashSet<string> seen)
        {
            var sim=controller.Simulation;var spec=controller.Spec;string id=spec.Id;float x=sim.Flight.X;
            if(x>spec.TailwindStartX+1.2f&&x<spec.TailwindEndX&&seen.Add("var-wind")) {
                Require(sim.ForwardSpeedScale>1.1f,"Tailwind does not accelerate flight");
                yield return Capture(id+"_var_wind");
            }
            if(x>spec.CalmStartX+2.5f&&x<spec.CalmEndX&&seen.Add("var-calm")) {
                Require(Read<float>(RostokApp.Instance.Audio,"_roomGain")<.9f,"Calm music did not soften");
                yield return Capture(id+"_var_calm");
            }
            if(id=="seed-hall") {
                if(sim.CurrentMode==RostokMode.Grip&&sim.ActiveGripIndex>=1&&sim.ActiveGripIndex<=3&&sim.ForceProgress>.2f&&seen.Add("var-slalom"+sim.ActiveGripIndex))
                    yield return Capture(id+"_var_slalom_"+sim.ActiveGripIndex);
                var last=spec.GripSpots[spec.GripSpots.Count-1];
                if(x>last.X-4f&&x<last.X-1.5f&&seen.Add("var-gold-approach"))yield return Capture(id+"_var_golden_approach");
                if(sim.CurrentMode==RostokMode.Grip&&sim.ActiveGripIndex==spec.GripSpots.Count-1&&sim.ForceProgress>.15f&&seen.Add("var-gold-band"))yield return Capture(id+"_var_golden_band");
                if(sim.Result.BonusScore>0&&seen.Add("var-gold-taken")) {
                    Require(sim.Result.BonusScore==LevelSimulation.GoldenSeedBonus,"Golden bonus mismatch");
                    M5SetSignal(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.23f);yield return Capture(id+"_var_golden_claw");
                    yield return new WaitForSecondsRealtime(.27f);yield return Capture(id+"_var_golden_hatch");
                }
            }
            if(id=="water-channels") {
                if(x>56.8f&&x<58f&&seen.Add("var-waterfall-approach"))yield return Capture(id+"_var_waterfall_approach");
                if(x>59.1f&&x<59.65f&&seen.Add("var-waterfall"))yield return Capture(id+"_var_waterfall_spray");
                if(sim.CurrentMode==RostokMode.Gate&&sim.ActiveGateIndex==2&&sim.ForceProgress>.2f&&seen.Add("var-lastgate"))yield return Capture(id+"_var_last_gate");
            }
            if(id=="greenhouse-heart") {
                if(x>48f&&x<50f&&seen.Add("var-bed-approach"))yield return Capture(id+"_var_bed_approach");
                if(sim.CurrentMode==RostokMode.Water&&sim.NearbyFlowerIndex<3&&sim.ForceProgress>.2f&&seen.Add("var-bed"+sim.NearbyFlowerIndex))yield return Capture(id+"_var_bed_"+sim.NearbyFlowerIndex);
                if(sim.LastStationCompletedBed&&seen.Add("var-bed-done")) { M5SetSignal(ControlState.Rest,0);yield return new WaitForSecondsRealtime(.23f);yield return Capture(id+"_var_bed_complete"); }
                if(x>72f&&x<74f&&seen.Add("var-finale"))yield return Capture(id+"_var_final_approach");
                if(sim.FinaleStarted&&seen.Add("var-final-stage"+sim.FinaleStagesCompleted))yield return Capture(id+"_var_final_stage_"+sim.FinaleStagesCompleted);
            }
        }
    }
}
