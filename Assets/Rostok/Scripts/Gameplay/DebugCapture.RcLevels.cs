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
        IEnumerator RcPlayLevel(LevelController controller, string prefix)
        {
            var sim = controller.Simulation; var spec = controller.Spec;
            var usedAnchors = new bool[spec.Anchors.Count];
            int heldAnchor = -1, flower = 0;
            float anchorStarted = 0, deadline = Time.realtimeSinceStartup + 300;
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
                while (flower < spec.Flowers.Count && (sim.FlowerWatered[flower] || sim.Time > spec.Flowers[flower].OpenUntil))
                {
                    if (sim.Mode == LevelMode.Watering && spec.Action3Available) yield return RcToggleWatering(controller, false);
                    flower++;
                }
                if (heldAnchor >= 0)
                {
                    if (sim.Time - anchorStarted < (spec.Action3Available ? .9f : 1.3f))
                        RcSetSignal(spec.Action3Available ? ControlState.Both : ControlState.Rest, .7f);
                    else { heldAnchor = -1; RcSetSignal(spec.Action3Available ? ControlState.Rest : ControlState.Up, .65f); }
                }
                else if (RcFindAnchor(sim, usedAnchors, out heldAnchor))
                {
                    usedAnchors[heldAnchor] = true; anchorStarted = sim.Time;
                    RcSetSignal(spec.Action3Available ? ControlState.Both : ControlState.Rest, .7f);
                }
                else if (sim.NearbySluiceIndex >= 0)
                {
                    var gate = spec.Sluices[sim.NearbySluiceIndex];
                    RcSetSignal(gate.Channel, (gate.Min + gate.Max) * .5f);
                    if (sim.SluiceProgress[sim.NearbySluiceIndex] > .25f && captured.Add("gate"))
                        yield return Capture(prefix + "_05_gate");
                }
                else if (spec.FinalCommands.Count > 0 && sim.Flight.X >= spec.FinishX - 1.5f && sim.CurrentCommandIndex < spec.FinalCommands.Count)
                {
                    var command = spec.FinalCommands[sim.CurrentCommandIndex];
                    RcSetSignal(sim.CurrentCommandChannel, (command.Min + command.Max) * .5f);
                    if (sim.CommandProgress > .2f && captured.Add("final")) yield return Capture(prefix + "_09_final_command");
                }
                else if (flower < spec.Flowers.Count && (sim.Mode == LevelMode.Watering ||
                    Math.Abs(sim.Flight.X - spec.Flowers[flower].X) <= 1.1f && Math.Abs(sim.Flight.Y - spec.Flowers[flower].Y) < .6f))
                {
                    var target = spec.Flowers[flower];
                    if (spec.Action3Available && sim.Mode != LevelMode.Watering)
                        yield return RcToggleWatering(controller, true);
                    if (sim.Time < target.OpenFrom) RcSetSignal(ControlState.Rest, 0);
                    else RcSetSignal(ControlState.Up, (target.Min + target.Max) * .5f);
                    if (sim.FlowerProgress[flower] > .25f && captured.Add("flower")) yield return Capture(prefix + "_06_watering");
                }
                else RcTrackRoute(sim, flower);

                if (sim.IsAnchored && captured.Add("anchor"))
                    yield return Capture(prefix + "_04_hook_attached");
                if (!spec.Action3Available && sim.AnchorRestProgress > .25f && sim.AnchorRestProgress < .9f && captured.Add("hover"))
                    yield return Capture(prefix + "_04a_hook_filling");
                if (sim.Flight.X > spec.FinishX * .5f && captured.Add("middle"))
                    yield return Capture(prefix + "_07_middle");
                if (sim.Flight.X > spec.FinishX - 4 && captured.Add("finish"))
                    yield return Capture(prefix + "_08_receiver");
                if (RostokApp.Instance.Settings.PatternGestures == 2 && (RostokApp.Instance.Settings.Source == SignalSourceKind.PatternStreamEmulator || RostokApp.Instance.Settings.Source == SignalSourceKind.HostPattern))
                    Require(RostokApp.Instance.Signals.Current.State != ControlState.Both, "Two-gesture room produced action 3");
                yield return null;
            }
            SetIntent(0, 0);
            Require(sim.Finished && controller.PhaseName == "Results", "Room failed to finish through real signals: " + spec.Id + ", x=" + sim.Flight.X + ", mode=" + sim.Mode + ", command=" + sim.CurrentCommandIndex);
            Require(captured.Contains("anchor"), "Room pilot never docked at a hook: " + spec.Id);
            if (spec.Sluices.Count > 0) Require(sim.Result.GatesOpened == spec.Sluices.Count, "Not all gates opened");
            Require(sim.CurrentCommandIndex == spec.FinalCommands.Count, "Final plant commands incomplete");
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
                seeds = sim.Result.SeedsCollected, anchors = sim.Result.AnchorsGrabbed,
                gates = sim.Result.GatesOpened, flowers = sim.Result.FlowersWatered,
                commands = sim.Result.CommandsCompleted, wallBumps = sim.Result.WallBumps
            });
            Debug.Log("[RostokRC] completed " + spec.Id + " seconds=" + sim.Result.Time + " flowers=" + sim.Result.FlowersWatered);
        }
        static bool RcFindAnchor(LevelSimulation sim, bool[] used, out int index)
        {
            for (int i = 0; i < used.Length; i++)
            {
                var anchor = sim.Spec.Anchors[i];
                float dx = sim.Flight.X - anchor.X, dy = sim.Flight.Y - anchor.Y;
                if (!used[i] && dx * dx + dy * dy < anchor.Radius * anchor.Radius * .80f)
                { index = i; return true; }
            }
            index = -1; return false;
        }
        void RcTrackRoute(LevelSimulation sim, int nextFlower)
        {
            var spec = sim.Spec;
            float x = sim.Flight.X, ahead = Mathf.Min(spec.FinishX, x + spec.Profile.ForwardSpeed * .14f);
            float desired = spec.Route.CenterAt(ahead);
            if (nextFlower < spec.Flowers.Count && spec.Flowers[nextFlower].X - x < 2.8f)
                desired = spec.Flowers[nextFlower].Y;
            float force = 0;
            foreach (var gust in spec.Gusts) if (x >= gust.StartX && x <= gust.EndX) force += gust.VelocityAt(sim.Time + .02f);
            foreach (var current in spec.Currents) if (x >= current.StartX && x <= current.EndX) force += current.Drift;
            float slope = (spec.Route.CenterAt(Mathf.Min(spec.FinishX, ahead + .1f)) - spec.Route.CenterAt(ahead)) / .1f;
            if (nextFlower < spec.Flowers.Count && spec.Flowers[nextFlower].X - x < 2.8f) slope = 0;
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
        IEnumerator RcToggleWatering(LevelController controller, bool watering)
        {
            SetIntent(0, 0);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 3, "release before watering pulse");
            RcSetSignal(ControlState.Both, .7f);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Both, 3, "watering pulse activation");
            float begin = controller.Simulation.Time;
            yield return Until(() => controller.Simulation.Time >= begin + .28f, 3, "watering pulse hold");
            SetIntent(0, 0);
            yield return Until(() => RostokApp.Instance.Signals.Current.State == ControlState.Rest, 3, "watering pulse release");
            yield return Until(() => (controller.Simulation.Mode == LevelMode.Watering) == watering, 3, "watering mode change");
        }
    }
}
