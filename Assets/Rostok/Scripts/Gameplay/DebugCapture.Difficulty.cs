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
        IEnumerator MeasureCalibration(CalibrationScreen screen, string prefix)
        {
            SetIntent(.85f, 0);
            yield return Until(() => screen.Session != null, 5, "begin raw calibration");
            SetIntent(0, 0);
            yield return Until(() => screen.IsMeasuring, 3, "release for calibration");
            yield return CaptureCalibration(prefix + "_rest", screen);
            yield return Until(() => screen.Session.Phase == CalibrationPhase.Channel1, 5, "first measurement");
            SetIntent(.92f, 0); yield return new WaitForSecondsRealtime(.25f);
            yield return CaptureCalibration(prefix + "_first", screen);
            yield return Until(() => screen.Session.Phase == CalibrationPhase.Channel2, 4, "second measurement");
            SetIntent(0, .88f); yield return new WaitForSecondsRealtime(.25f);
            yield return CaptureCalibration(prefix + "_second", screen);
            yield return Until(() => screen.Session.IsComplete, 4, "measurement result");
            SetIntent(0, 0); yield return new WaitForSecondsRealtime(.4f);
            yield return CaptureCalibration(prefix + "_saved", screen);
            Require(screen.Session.HasUsableRange, "Calibration must measure both ranges.");
            // Repeat with no signal: the error must keep settings and explain the next action.
            var old = RostokApp.Instance.Settings.Channels.Clone();
            SetIntent(0, .8f); yield return new WaitForSecondsRealtime(.12f); SetIntent(0, 0);
            yield return new WaitForSecondsRealtime(.35f);
            SetIntent(.8f, 0);
            yield return Until(() => screen.Session.Phase == CalibrationPhase.Rest, 5, "repeat selected by signals");
            SetIntent(0, 0);
            yield return Until(() => screen.Session.IsComplete, 10, "no-range measurement");
            yield return CaptureCalibration(prefix + "_no_range", screen);
            Require(!screen.Session.HasUsableRange, "No signal should report no usable range.");
            Require(Mathf.Approximately(old.Threshold1, RostokApp.Instance.Settings.Channels.Threshold1), "Failed repeat preserves thresholds.");
        }

        IEnumerator DifficultyModeScreenshots(TutorialController controller)
        {
            SetIntent(0, 0);
            var metrics = Read<TrainingMetrics>(controller, "_metrics");
            var recommended = metrics.Recommend();
            var ui = controller.GetComponent<UiRoot>();
            Require(ui.Content.Q("difficulty-recommended") != null, "The mode card must identify the recommended mode.");
            for (int target = 0; target < 3; target++)
            {
                while (controller.DifficultySigns.Index != target) yield return Tap(target < controller.DifficultySigns.Index);
                yield return new WaitForSecondsRealtime(.5f);
                var profile = DifficultyProfile.For((DifficultyLevel)target);
                Require(Mathf.Abs(Read<float>(controller, "_previewWidth") - profile.CorridorHalfHeight) < .001f, "Preview width matches selected profile.");
                float start = Time.unscaledTime;
                float startDistance = Read<float>(controller, "_previewDistance");
                yield return new WaitForSecondsRealtime(.4f);
                float speed = (Read<float>(controller, "_previewDistance") - startDistance) / (Time.unscaledTime - start);
                Require(Mathf.Abs(speed - profile.ForwardSpeed) < .08f, "Robot preview must fly at the actual mode speed.");
                yield return Capture("13_" + ((DifficultyLevel)target).ToString().ToLowerInvariant());
                var shot = _manifest.screenshots[_manifest.screenshots.Count - 1];
                shot.previewHalfHeight = Read<float>(controller, "_previewWidth");
                shot.previewExpectedSpeed = profile.ForwardSpeed; shot.previewMeasuredSpeed = speed; WriteManifest();
                Require(_manifest.screenshots[_manifest.screenshots.Count - 1].safeUiBoundsPassed, "Mode UI must fit safe area.");
            }
            yield return Confirm();
            Require(RostokApp.Instance.Settings.Difficulty == DifficultyLevel.Precise, "Confirmation saves focused mode.");
            yield return Capture("13d_saved");
            yield return Until(() => SceneManager.GetActiveScene().name == "Level", 5, "saved mode opens first level");
            yield return new WaitForSecondsRealtime(.4f); AttachSource();
            yield return Capture("13e_level_after_choice");
            // Reopen the choice with the actual training metrics to exercise the mandatory Back fallback.
            SceneManager.LoadScene("Tutorial"); yield return new WaitForSecondsRealtime(.8f); AttachSource();
            controller = Object.FindFirstObjectByType<TutorialController>();
            typeof(TutorialController).GetField("_metrics", PrivateInstance).SetValue(controller, metrics);
            typeof(TutorialController).GetMethod("ShowDifficulty", PrivateInstance).Invoke(controller, null);
            yield return new WaitForSecondsRealtime(.8f);
            SetIntent(0, 0); yield return new WaitForSecondsRealtime(.4f);
            SetIntent(1, 1);
            yield return Until(() => Read<float>(controller, "_modeSavedAt") >= 0, 6, "action 3 chooses recommended mode");
            SetIntent(0, 0);
            Require(RostokApp.Instance.Settings.Difficulty == recommended, "Back saves recommendation, regardless of previous selection.");
            yield return Capture("13f_back_saved");
            yield return Until(() => SceneManager.GetActiveScene().name == "Level", 4, "Back opens first level");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("13g_back_level");
        }
    }
}
