using System;
using System.Collections;
using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using Rostok.Gameplay.Levels;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        /// <summary>Full runtime route: the pilot changes only source amplitudes, never simulation state.</summary>
        IEnumerator RcPlayLevel(LevelController controller, string prefix)
        {
            const float reactionDelay = .8f;
            var sim = controller.Simulation; var spec = controller.Spec;
            int flower = 0, reactionGrip = -1;
            float gripSeenAt = 0f, deadline = Time.realtimeSinceStartup + 600f;
            var captured = new HashSet<string>();
            AttachSource(); SetIntent(0, 0);
            yield return Capture(prefix + "_01_start");
            if (spec.Id == "seed-hall")
            {
                SubmitPauseButton();
                yield return Until(() => controller.PhaseName == "Paused", 3, "level touch pause");
                BlurPauseButton();
                yield return Capture(prefix + "_02_pause_right");
                var app = RostokApp.Instance;
                app.Settings.HealthyHand = HealthyHand.Left; app.SaveSettings(); AttachSource();
                yield return new WaitForSecondsRealtime(.4f);
                yield return Capture(prefix + "_03_pause_left");
                yield return RcChooseLevelRow(controller, "Продолжить");
                Require(controller.IsPlaying, "Touch pause did not resume through signals");
                app.Settings.HealthyHand = HealthyHand.Right; app.SaveSettings(); AttachSource();
            }
            while (!sim.Finished && Time.realtimeSinceStartup < deadline)
            {
                AttachSource();
                Require(controller.IsPlaying && !sim.IsPaused, "Room signal pilot unexpectedly paused");
                while (flower < spec.Flowers.Count && sim.FlowerWatered[flower]) flower++;

                if (sim.CurrentMode == RostokMode.Grip)
                {
                    RcSetSignal(ControlState.Down, (sim.GripBandMin + sim.GripBandMax) * .5f);
                    if (sim.GripProgress > .18f && captured.Add("grip-force"))
                        yield return Capture(prefix + "_04b_grip_force_channel2");
                    if (sim.GripProgress > .65f && captured.Add("grip-close"))
                        yield return Capture(prefix + "_04c_grip_close");
                }
                else if (sim.CurrentMode == RostokMode.Gate)
                {
                    int gateIndex = sim.ActiveGateIndex;
                    Require(gateIndex >= 0 && gateIndex < spec.Sluices.Count, "Docked gate has no force target");
                    var gate = spec.Sluices[gateIndex];
                    RcSetSignal(gate.Channel, (gate.Min + gate.Max) * .5f);
                    if (!sim.GateDocked && captured.Add("dock"))
                        yield return Capture(prefix + "_05a_gate_docking");
                    if (sim.GateHoldProgress > .3f && captured.Add("gate-" + gateIndex))
                        yield return Capture(prefix + "_05b_gate_" + gateIndex + "_channel" + sim.ActiveForceChannel + "_progress");
                }
                else if (sim.CurrentMode == RostokMode.Water)
                {
                    int current = sim.NearbyFlowerIndex >= 0 ? sim.NearbyFlowerIndex : flower;
                    Require(current >= 0 && current < spec.Flowers.Count, "Water mode has no flower");
                    var target = spec.Flowers[current];
                    bool final = current == spec.FinalFlowerIndex;
                    RcSetSignal(ControlState.Up, (target.Min + target.Max) * .5f);
                    if (sim.ForceProgress > .3f && captured.Add("flower-" + current))
                        yield return Capture(prefix + (final ? "_09a_final_flower_watering" : "_06_flower_" + current + "_watering"));
                }
                else if (sim.NearGripIndex >= 0)
                {
                    int near = sim.NearGripIndex;
                    if (reactionGrip != near) { reactionGrip = near; gripSeenAt = sim.Time; }
                    if (sim.Time - gripSeenAt < reactionDelay)
                    {
                        // Keep a tiny single-channel flight signal until the reaction delay expires.
                        // Rest would itself begin the two-gesture hover command.
                        RcSetSignal(ControlState.Down, .01f);
                        if (captured.Add("grip-near")) yield return Capture(prefix + "_04a_capsule_approach");
                    }
                    else yield return RcEnterItemMode(controller, RostokMode.Grip);
                }
                else if (flower < spec.Flowers.Count && sim.NearbyFlowerIndex == flower)
                {
                    if (flower == spec.FinalFlowerIndex && captured.Add("final-ready"))
                    {
                        RcSetSignal(ControlState.Rest, 0f);
                        yield return Capture(prefix + "_09_final_flower_waiting_for_command");
                    }
                    yield return RcEnterItemMode(controller, RostokMode.Water);
                }
                else RcTrackRoute(sim, flower);

                if (sim.Result.SeedsGripped > 0 && captured.Add("grip-success"))
                    yield return Capture(prefix + "_04d_capsule_success_empty_claw");
                if (sim.Flight.X > spec.FinishX * .5f && captured.Add("middle"))
                    yield return Capture(prefix + "_07_middle");
                if (sim.Flight.X > spec.FinishX - 4 && captured.Add("finish"))
                    yield return Capture(prefix + "_08_receiver");
                if (!spec.Action3Available)
                    Require(RostokApp.Instance.Signals.Current.State != ControlState.Both, "Two-gesture room produced action 3");
                yield return null;
            }
            SetIntent(0, 0);
            Require(sim.Finished, "Room failed to finish through real signals: " + spec.Id + ", x=" + sim.Flight.X + ", mode=" + sim.CurrentMode);
            Require(sim.Result.SeedsGripped == spec.GripSpots.Count, "Not all capsules were gripped: " + spec.Id);
            Require(sim.Result.CapsulesMissed == 0 && sim.Result.CapsuleCracks == 0, "Capsule failed after the 0.8 second reaction delay");
            Require(sim.Result.SeedsCollected == sim.Result.SeedsTotal, "Not all route seeds were collected: " + spec.Id);
            Require(sim.Result.GatesOpened == spec.Sluices.Count, "Not all gates opened");
            Require(sim.Result.FlowersWatered == spec.Flowers.Count, "Not all flowers watered");
            Require(sim.CurrentCommandIndex == spec.FinalCommands.Count, "Final plant commands incomplete");
            Require(sim.Result.WallBumps == 0, "Room route touched a corridor wall: " + spec.Id);
            Require(sim.Result.Time >= 70f && sim.Result.Time <= 90f, "Normal room outside 70–90 seconds: " + spec.Id + "=" + sim.Result.Time);
            float presentationStarted = Time.realtimeSinceStartup;
            if (sim.FinaleStarted)
            {
                Require(sim.FinaleProgress >= .999f, "Final flower did not complete its force hold");
                if (controller.PhaseName == "Playing")
                {
                    yield return Capture(prefix + "_09b_final_flower_opening");
                    yield return new WaitForSecondsRealtime(.8f);
                    if (controller.PhaseName == "Playing") yield return Capture(prefix + "_09c_final_flower_celebration");
                }
                yield return Until(() => controller.PhaseName == "Finale", 12f, "bloom and celebration before finale scene");
                Require(controller.World.FinalePresentationReady, "Vector finale covered an unfinished flower animation");
                yield return new WaitForSecondsRealtime(2f);
                yield return Capture(prefix + "_09d_vector_finale");
                yield return new WaitForSecondsRealtime(4.7f);
                if (controller.PhaseName == "Finale") yield return Capture(prefix + "_09e_vector_finale_caption");
            }
            else
            {
                yield return Until(() => controller.World.ReceiverDeliveryAge >= .08f, 3f, "seed delivery begins");
                Require(controller.IsPlaying && controller.World.ReceiverDeliveryAge < .5f, "Room results covered the falling seed");
                yield return Capture(prefix + "_08a_seed_drop");
                yield return Until(() => controller.World.ReceiverDeliveryAge >= 1.4f, 3f, "receiver sprout grows");
                Require(controller.IsPlaying, "Room results covered the receiver sprout");
                yield return Capture(prefix + "_08b_receiver_sprout");
            }
            yield return Until(() => controller.PhaseName == "Results", 18f, "room results after presentation");
            float presentationSeconds = Time.realtimeSinceStartup - presentationStarted;
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture(prefix + "_10_results_right");
            var settings = RostokApp.Instance.Settings;
            settings.HealthyHand = HealthyHand.Left; RostokApp.Instance.SaveSettings(); AttachSource();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture(prefix + "_11_results_left");
            settings.HealthyHand = HealthyHand.Right; RostokApp.Instance.SaveSettings(); AttachSource();
            _rcTiming.levels.Add(new RcLevelTiming
            {
                id = spec.Id, seconds = sim.Result.Time,
                firstChannelSeconds = sim.Result.Channel1Seconds, secondChannelSeconds = sim.Result.Channel2Seconds,
                seeds = sim.Result.SeedsCollected, seedsTotal = sim.Result.SeedsTotal, gripped = sim.Result.SeedsGripped,
                capsulesMissed = sim.Result.CapsulesMissed, capsuleCracks = sim.Result.CapsuleCracks,
                reactionDelaySeconds = reactionDelay, presentationSeconds = presentationSeconds,
                gates = sim.Result.GatesOpened, flowers = sim.Result.FlowersWatered,
                commands = sim.Result.CommandsCompleted, wallBumps = sim.Result.WallBumps
            });
            Debug.Log("[RostokRC] completed " + spec.Id + " seconds=" + sim.Result.Time + " flowers=" + sim.Result.FlowersWatered + " gripped=" + sim.Result.SeedsGripped + " reaction=" + reactionDelay);
        }

        void RcTrackRoute(LevelSimulation sim, int nextFlower)
        {
            var spec = sim.Spec;
            float x = sim.Flight.X, ahead = Mathf.Min(spec.FinishX, x + spec.Profile.ForwardSpeed * .14f);
            float desired = spec.Route.CenterAt(ahead);
            bool approachingFlower = nextFlower < spec.Flowers.Count && spec.Flowers[nextFlower].X >= x - 1.4f && spec.Flowers[nextFlower].X - x < 2.8f;
            if (approachingFlower) desired = spec.Flowers[nextFlower].Y;
            float force = 0;
            foreach (var current in spec.Currents) if (x >= current.StartX && x <= current.EndX) force += current.Drift;
            float slope = (spec.Route.CenterAt(Mathf.Min(spec.FinishX, ahead + .1f)) - spec.Route.CenterAt(ahead)) / .1f;
            if (approachingFlower) slope = 0;
            float velocity = slope * spec.Profile.ForwardSpeed + (desired - sim.Flight.Y) * 4f - force;
            if (Mathf.Abs(velocity) < .09f) RcSetSignal(ControlState.Rest, 0);
            else RcSetSignal(velocity > 0 ? ControlState.Up : ControlState.Down, Mathf.Min(1, Mathf.Abs(velocity) / spec.Profile.VerticalSpeed));
        }

        void RcSetSignal(ControlState state, float intensity)
        {
            var app = RostokApp.Instance; var channels = app.Settings.Channels;
            if (app.Signals.Source is PatternStreamSource)
            {
                float strength = Mathf.Lerp(.62f, 1f, Mathf.Clamp01(intensity));
                SetIntent(state == ControlState.Up || state == ControlState.Both ? strength : 0,
                    state == ControlState.Down || state == ControlState.Both ? strength : 0);
                return;
            }
            float firstOff = Mathf.Max(0, channels.Threshold1 - channels.Hysteresis), secondOff = Mathf.Max(0, channels.Threshold2 - channels.Hysteresis);
            float first = Mathf.Max(channels.Threshold1 + .012f, firstOff + Mathf.Clamp01(intensity / channels.Sensitivity) * (1 - firstOff));
            float second = Mathf.Max(channels.Threshold2 + .012f, secondOff + Mathf.Clamp01(intensity / channels.Sensitivity) * (1 - secondOff));
            SetIntent(state == ControlState.Up || state == ControlState.Both ? first : 0,
                state == ControlState.Down || state == ControlState.Both ? second : 0);
        }

        IEnumerator RcEnterItemMode(LevelController controller, RostokMode target)
        {
            var sim = controller.Simulation;
            if (sim.CurrentMode == target) yield break;
            SetIntent(0, 0);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 3, "release before item command");
            if (sim.Spec.UsesHoverGrip)
            {
                yield return Until(() => sim.CurrentMode == target, 3f, "hover enters " + target);
                yield break;
            }
            RcSetSignal(ControlState.Both, .7f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Both, 3, "item command activation");
            float begin = sim.Time;
            yield return Until(() => sim.Time >= begin + .28f, 3, "short item command hold");
            SetIntent(0, 0);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 3, "item command release");
            yield return Until(() => sim.CurrentMode == target, 3, "item mode change to " + target);
        }
    }
}
