using System.Collections;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        IEnumerator CalibrationEdgeScreenshots()
        {
            var menu = Object.FindFirstObjectByType<MainMenuScreen>();
            yield return Tap(true); // About -> Settings.
            yield return Confirm();
            yield return Confirm(); // Control.
            for (int i = 0; i < 8; i++) yield return Tap(false);
            yield return Confirm();
            var settings = Read<SettingsScreen>(menu, "_settings");
            var calibration = Read<CalibrationScreen>(settings, "_calibration");
            Require(calibration.IsOpen, "Settings / Control must reopen calibration.");
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("18_settings_calibration");
            SetIntent(0f, .08f);
            yield return Until(() => !calibration.IsOpen, 5f, "weak second-muscle hold skips settings calibration");
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.3f);
            Require(SettingsList(menu).Index == 8, "Calibration skip must return to its Control row.");
            yield return Capture("18a_calibration_skipped");

            // Reproduce first launch with a weak .08 raw signal below the old .18 threshold.
            var app = RostokApp.Instance;
            float threshold1 = app.Settings.Channels.Threshold1, threshold2 = app.Settings.Channels.Threshold2;
            app.Progress.CalibrationOffered = false;
            app.SaveProgress();
            SceneManager.LoadScene("MainMenu");
            yield return new WaitForSecondsRealtime(1f);
            AttachSource();
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.6f);
            menu = Object.FindFirstObjectByType<MainMenuScreen>();
            calibration = Read<CalibrationScreen>(menu, "_calibration");
            SetIntent(.08f, 0f);
            yield return Until(() => calibration.IsOpen, 6f, "weak first muscle enters calibration through the main menu");
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("18b_weak_signal_offer");
            SetIntent(0f, .08f);
            yield return Until(() => SceneManager.GetActiveScene().name == "Tutorial", 6f, "weak second muscle skips first launch calibration");
            SetIntent(0f, 0f);
            yield return new WaitForSecondsRealtime(.4f);
            Require(app.Progress.CalibrationOffered, "Skipped first-launch calibration is remembered.");
            Require(Mathf.Abs(app.Settings.Channels.Threshold1 - threshold1) < .0001f &&
                Mathf.Abs(app.Settings.Channels.Threshold2 - threshold2) < .0001f,
                "Skipping calibration must preserve the previous channel settings.");
            yield return Capture("18c_weak_signal_skipped");
        }
    }
}
