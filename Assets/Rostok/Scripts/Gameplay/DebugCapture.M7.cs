using System.Collections;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        IEnumerator RunM7Scroll()
        {
            var app = RostokApp.Instance;
            app.Graphics.SetDiagnosticOverride(GraphicsQualityLevel.High);
            app.Settings.Accessibility.TouchMenus = true;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.Channels = new ChannelSettings();
            app.Settings.HealthyHand = HealthyHand.Right;
            app.SaveSettings(); AttachSource();
            app.Progress.TutorialCompleted = true; app.Progress.CalibrationOffered = true;
            SceneManager.LoadScene("MainMenu"); yield return new WaitForSecondsRealtime(.8f);
            var menu = FindFirstObjectByType<MainMenuScreen>();
            yield return M5ATapSign(menu.Signs, 2);
            var settings = Read<SettingsScreen>(menu, "_settings");
            yield return Capture("settings_sections");
            yield return M5ATapRow(Read<TagList>(settings,"_list"), "Удобство");
            yield return M7CheckList(Read<TagList>(settings,"_list"), "settings_comfort");
            yield return M5ABack();
            yield return M5ATapRow(Read<TagList>(settings,"_list"), "Управление");
            yield return M7CheckList(Read<TagList>(settings,"_list"), "settings_controls");
            yield return M5ABack(); yield return M5ABack();
            menu.OpenMetaNotebook(); yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("notebook_contents");
            menu.ShowMetaAchievements(); yield return new WaitForSecondsRealtime(.3f);
            yield return M7CheckList(menu.MetaNotebook.List, "notebook_achievements");
        }

        IEnumerator M7CheckList(TagList list, string prefix)
        {
            list.SelectFirstContent(); yield return new WaitForSecondsRealtime(.3f);
            var scroll = list.Scroll; var cue = scroll.Q("scroll-more-below");
            Require(scroll.verticalScroller.highValue > 40, prefix+" must overflow");
            Require(scroll.verticalScroller.resolvedStyle.display != DisplayStyle.None, prefix+" thumb hidden");
            Require(cue != null && cue.resolvedStyle.display == DisplayStyle.Flex, prefix+" below cue hidden");
            yield return Capture(prefix+"_top");
            while(list.Index < list.Items.Count-1) yield return Tap(false);
            yield return Tap(false); // Back is the final visual row and index zero.
            yield return new WaitForSecondsRealtime(.3f);
            var viewport = scroll.contentViewport.worldBound;
            var selected = list.Items[list.Index].Root.worldBound;
            Require(selected.yMin >= viewport.yMin-1 && selected.yMax <= viewport.yMax+1, prefix+" signal selection clipped");
            Require(cue.resolvedStyle.display == DisplayStyle.None, prefix+" below cue persists at end");
            yield return Capture(prefix+"_bottom_signal");
            if(prefix.StartsWith("notebook"))
            {
                // Touch a partially visible row without moving the list in the harness.
                list.SelectFirstContent(); yield return new WaitForSecondsRealtime(.2f);
                int target = list.Items.Count / 2;
                var targetRoot = list.Items[target].Root;
                scroll.scrollOffset = new Vector2(0, Mathf.Max(0, targetRoot.layout.yMin-scroll.contentViewport.layout.height+24));
                yield return new WaitForSecondsRealtime(.3f);
                viewport = scroll.contentViewport.worldBound;
                Require(targetRoot.worldBound.yMin < viewport.yMax-4 && targetRoot.worldBound.yMax > viewport.yMax+2,
                    "Notebook touch row is not partially visible: "+targetRoot.worldBound+" viewport="+viewport);
                var row=list.Items[target].Root.worldBound; var root=FindFirstObjectByType<UiRoot>().Root.worldBound;
                var point=new Vector2(row.center.x, Mathf.Min(viewport.yMax-8,row.yMin+12));
                yield return M5ATapPoint(new Vector2((point.x-root.x)/root.width*Screen.width,Screen.height-(point.y-root.y)/root.height*Screen.height));
                Require(list.Index==target, "Touch did not select clipped notebook row");
                row=list.Items[target].Root.worldBound;
                Require(row.yMin>=viewport.yMin-1 && row.yMax<=viewport.yMax+1, "Touch selection not scrolled into view");
                yield return Capture(prefix+"_touch_selected");
            }
        }
    }
}
