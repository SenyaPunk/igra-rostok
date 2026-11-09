using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Rostok.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        /// <summary>Four real signs, 30 fps, three seconds of forward/backward paging.</summary>
        IEnumerator CaptureSproutPaging()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            AttachSource();
            var menu = Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu && menu.Signs && menu.Signs.Robot, "Sprout paging capture requires MainMenu.");
            menu.enabled = false;
            var signs = menu.Signs;
            signs.Build(new List<MenuEntry> {
                new MenuEntry { Label = "Обучение" }, new MenuEntry { Label = "Оранжерея" },
                new MenuEntry { Label = "Настройки" }, new MenuEntry { Label = "Об игре" }
            });
            signs.enabled = false;
            yield return null; // Retire the old generated signs before the first image.
            var allSigns = Read<List<MenuSign>>(signs, "_signs");
            Require(allSigns.Count == 4, "Sprout capture must show exactly four signs.");
            foreach (var sign in allSigns)
            {
                sign.enabled = false;
                sign.ResetMotion();
                WriteCaptureField(sign, "_seed", 23f);
                foreach (var renderer in sign.Sprout.GetComponentsInChildren<Renderer>(true))
                    Require(renderer.shadowCastingMode == ShadowCastingMode.Off,
                        "Seedling casts a shadow: " + renderer.name);
            }
            _animationRig = signs.Robot;
            var order = new[] { 0, 1, 2, 3, 2, 1, 0 };
            var csv = new StringBuilder("frame,seconds,selected,sign,progress,sprout_scale,shadow_casters\n");
            int selected = -1, segmentStart = 0;
            for (int frame = 0; frame < 90; frame++)
            {
                int index = order[Mathf.Min(order.Length - 1, frame * order.Length / 90)];
                if (index != selected)
                {
                    selected = index;
                    segmentStart = frame;
                    signs.Select(index);
                }
                float progress = Mathf.Clamp01((frame - segmentStart) / 3f) * .65f;
                for (int i = 0; i < allSigns.Count; i++)
                {
                    var sign = allSigns[i];
                    sign.SetProgress(i == selected ? progress : 0f, false);
                    float before = sign.Sprout.localScale.x;
                    sign.AdvanceMotion(1f / 30f, frame / 30f);
                    float after = sign.Sprout.localScale.x;
                    Require(Mathf.Abs(after - before) < .35f, "Sprout skipped animation at frame " + frame);
                    int shadowCasters = 0;
                    foreach (var renderer in sign.Sprout.GetComponentsInChildren<Renderer>(true))
                        if (renderer.shadowCastingMode != ShadowCastingMode.Off) shadowCasters++;
                    Require(shadowCasters == 0, "Sprout shadow appeared at frame " + frame);
                    csv.Append(frame).Append(',').Append((frame / 30f).ToString("F6", CultureInfo.InvariantCulture))
                        .Append(',').Append(selected).Append(',').Append(i).Append(',')
                        .Append((i == selected ? progress : 0f).ToString("F6", CultureInfo.InvariantCulture)).Append(',')
                        .Append(after.ToString("F6", CultureInfo.InvariantCulture)).Append(',').Append(shadowCasters).Append('\n');
                }
                var current = allSigns[selected];
                _animationPosition = current.RobotAnchor.position;
                _animationRig.SetReachTarget(current.GripPoint.position, Mathf.SmoothStep(0f, 1f, progress));
                yield return Capture("sprout_paging_" + frame.ToString("D3"));
            }
            File.WriteAllText(Path.Combine(_folder, "sprout_paging.csv"), csv.ToString());
            _animationRig.SetReachTarget(null, 0f);
            _animationRig = null;
        }
    }
}
