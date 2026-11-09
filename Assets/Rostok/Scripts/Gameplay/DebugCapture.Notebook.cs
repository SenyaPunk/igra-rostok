using System.Collections;
using Rostok.Runtime;
using Rostok.Core;
using Rostok.UI;
using UnityEngine;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        bool _notebookOnly;
        IEnumerator RunNotebook()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            AttachSource();
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("01_menu");
            var menu = Object.FindFirstObjectByType<MainMenuScreen>();
            Require(menu, "main menu missing");
            menu.OpenMetaNotebook();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("02_notebook");
            RostokApp.Instance.Progress.TutorialCompleted = true;
            menu.ShowMetaMissions();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("03_missions");
            var list = menu.MetaNotebook.List;
            int before = list.Index;
            yield return Tap(false);
            Require(list.Index != before, "Two-signal navigation did not move the mission selection");
            yield return Capture("03b_missions_next");
            menu.ShowMetaAchievements();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("04_achievements");
            list = menu.MetaNotebook.List;
            for (int i = 0; i < list.Items.Count - 2; i++) yield return Tap(false);
            yield return Capture("04b_achievements_end");
            // Exercise the same back row that touch/back input and both-signal hold use.
            list.Select(0);
            yield return Confirm();
            yield return new WaitForSecondsRealtime(.25f);
            Require(menu.MetaNotebook.Section == "contents", "Achievements back row did not return");
            menu.MetaNotebook.List.Select(0);
            yield return Confirm();
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("05_menu_return");
            menu.Signs.Select(2);
            yield return Confirm();
            for (int i = 0; i < 3; i++) yield return Tap(false);
            yield return Confirm();
            yield return new WaitForSecondsRealtime(.3f);
            var settingsList = SettingsList(menu);
            Require(settingsList.Items[settingsList.Index].Label.text == "Графика", "Manual graphics choice missing");
            yield return Capture("06_quality_high");
            yield return Confirm();
            yield return Tap(false);
            yield return Confirm();
            yield return new WaitForSecondsRealtime(.4f);
            Require(RostokApp.Instance.Settings.GraphicsQuality == GraphicsQualityLevel.Economy, "Economy was not selected");
            Require(RostokApp.Instance.Settings.GraphicsAutoCalibrated, "Manual graphics choice must suppress automatic overrides");
            yield return Capture("07_quality_economy");
        }
    }
}
