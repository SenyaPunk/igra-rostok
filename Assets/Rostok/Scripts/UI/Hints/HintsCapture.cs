#if UNITY_EDITOR || UNITY_STANDALONE_LINUX
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Rostok.Core;
using Rostok.Gameplay;
using Rostok.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    // Opt-in and isolated from DebugCapture. Uses the shipped player and the real mode screen.
    public sealed partial class HintsCapture : MonoBehaviour
    {
        [Serializable] sealed class Manifest { public string status = "running", error; public int width, height; public List<string> files = new List<string>(); }
        string _folder, _settingsBefore;
        bool _hadSettings;
        Manifest _manifest;
        System.Diagnostics.Process _encoder;
        Stream _pixels;
        const string Key = "rostok.settings.v1";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-rostokHintsCapture");
            if (at < 0 || at + 1 >= args.Length || FindFirstObjectByType<HintsCapture>()) return;
            var go = new GameObject("N2 capture"); DontDestroyOnLoad(go);
            var capture = go.AddComponent<HintsCapture>(); capture._folder = args[at + 1];
            Directory.CreateDirectory(capture._folder);
            capture._hadSettings = PlayerPrefs.HasKey(Key); capture._settingsBefore = PlayerPrefs.GetString(Key, "");
            capture._manifest = new Manifest { width = Screen.width, height = Screen.height };
            capture.StartCoroutine(capture.Guard(capture.Run()));
        }
        IEnumerator Guard(IEnumerator run)
        {
            var stack = new Stack<IEnumerator>(); stack.Push(run);
            while (stack.Count > 0)
            {
                object next = null; bool more = false; string error = null;
                try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; }
                catch (Exception e) { error = e.ToString(); }
                if (error != null) { _manifest.error = error; Debug.LogError(error); break; }
                if (!more) { stack.Pop(); continue; }
                if (next is IEnumerator child && !(next is CustomYieldInstruction)) stack.Push(child);
                else yield return next;
            }
            CloseEncoder(); Restore();
            _manifest.status = _manifest.error == null ? "passed" : "failed";
            File.WriteAllText(Path.Combine(_folder, "manifest.json"), JsonUtility.ToJson(_manifest, true));
            Application.Quit(_manifest.error == null ? 0 : 2);
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(2f);
            var args = Environment.GetCommandLineArgs();
            _manifest.width = Screen.width; _manifest.height = Screen.height;
            int widthAt = Array.IndexOf(args, "-screen-width"), heightAt = Array.IndexOf(args, "-screen-height");
            Require(widthAt < 0 || Screen.width == int.Parse(args[widthAt + 1]), "Window manager changed requested capture width");
            Require(heightAt < 0 || Screen.height == int.Parse(args[heightAt + 1]), "Window manager changed requested capture height");
            bool referencesOnly = Array.IndexOf(args, "-rostokHintsReferencesOnly") >= 0;
            int referenceAt = Array.IndexOf(args, "-rostokHintsReferences");
            Require(!referencesOnly || (referenceAt >= 0 && referenceAt + 1 < args.Length && Directory.Exists(args[referenceAt + 1])),
                "References-only capture needs -rostokHintsReferences <vector/scenes>");
            if (!referencesOnly && Array.IndexOf(args, "-rostokHintsLessonsOnly") >= 0) { yield return CaptureLessons(); yield break; }
            bool modesOnly = !referencesOnly && Array.IndexOf(args, "-rostokHintsModesOnly") >= 0;
            if (!modesOnly)
            {
                var ui = FindFirstObjectByType<UiRoot>();
                var cover = new VisualElement { name = "capture-vector-cover" };
                cover.style.position = Position.Absolute; cover.style.left = 0; cover.style.top = 0; cover.style.right = 0; cover.style.bottom = 0;
                cover.style.backgroundColor = new Color(.95f, .93f, .86f); ui.Root.Add(cover);
                var player = new VectorScenePlayer { AutoAdvance = false }; cover.Add(player);
                var assets = Resources.LoadAll<VectorSceneAsset>("Hints/Scenes");
                Array.Sort(assets, (a, b) => string.CompareOrdinal(a.name, b.name));
                if (!referencesOnly)
                foreach (var asset in assets)
                {
                    player.Load(asset); player.Pause();
                    var modes = player.Scene.Params.Count > 0 ? new[] { "soft", "normal", "precise" } : new[] { "" };
                    foreach (var mode in modes)
                    {
                        foreach (var parameter in player.Scene.Params.Keys) player.SetParameter(parameter, mode, true);
                        string name = asset.name + (mode == "" ? "" : "_" + mode);
                        int frames = Mathf.CeilToInt(Mathf.Min(10, player.Scene.Duration) * 30);
                        OpenEncoder(name);
                        for (int frame = 0; frame < frames; frame++)
                        {
                            player.Seek(frame / 30f); yield return new WaitForEndOfFrame();
                            WriteFrame(frame % 30 == 0 ? name + "_t" + (frame / 30f).ToString("0.0", CultureInfo.InvariantCulture) + ".png" : null);
                        }
                        CloseEncoder();
                    }
                    float[] motionTimes = asset.name == "intro_seed_hall" || asset.name == "lesson_both" ? new[] { 6.24f, 6.26f } :
                        asset.name == "intro_seed_hall_hover" ? new[] { 7.04f, 7.06f } :
                        asset.name == "intro_heart" ? new[] { 2.64f, 2.66f, 8.03f, 8.045f, 0f } :
                        asset.name == "intro_water" ? new[] { 7.49f, 0f } : Array.Empty<float>();
                    foreach (float time in motionTimes)
                    {
                        player.Seek(time); yield return new WaitForEndOfFrame();
                        Capture("motion_" + asset.name + "_t" + time.ToString("0.000", CultureInfo.InvariantCulture) + ".png");
                    }
                }
                if (referenceAt >= 0 && referenceAt + 1 < args.Length)
                foreach (var asset in assets)
                {
                    string directory = Path.Combine(args[referenceAt + 1], asset.name, "preview");
                    if (!Directory.Exists(directory)) continue;
                    var references = Directory.GetFiles(directory, "*.png");
                    Array.Sort(references, StringComparer.Ordinal);
                    foreach (var reference in references)
                    {
                        string name = Path.GetFileNameWithoutExtension(reference);
                        var match = Regex.Match(name, @"^t([0-9.]+)"); if (!match.Success) continue;
                        player.Load(asset); player.Pause();
                        string mode = name.Contains("precise") ? "precise" : name.Contains("soft") ? "soft" : "normal";
                        foreach (var parameter in player.Scene.Params.Keys) player.SetParameter(parameter, mode, true);
                        player.Seek(float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
                        yield return new WaitForEndOfFrame(); Capture("ref_" + asset.name + "_" + name + ".png");
                    }
                }
                cover.RemoveFromHierarchy();
                Require(!referencesOnly || _manifest.files.Count > 0, "No reference PNGs captured");
            }
            if (referencesOnly || Array.IndexOf(args, "-rostokHintsScenesOnly") >= 0) yield break;
            var app = RostokApp.Instance;
            app.Settings.Source = SignalSourceKind.ChannelEmulator;
            app.Settings.GraphicsQuality = GraphicsQualityLevel.High; app.Settings.GraphicsInitialized = true; app.Settings.GraphicsAutoCalibrated = true;
            UiRoot.ForceTouch = true;
            SceneManager.LoadScene("Tutorial"); yield return new WaitForSecondsRealtime(.9f);
            var controller = FindFirstObjectByType<TutorialController>();
            typeof(TutorialController).GetMethod("ShowDifficulty", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(controller, null);
            foreach (HealthyHand hand in new[] { HealthyHand.Left, HealthyHand.Right })
            {
                app.Settings.HealthyHand = hand; app.SaveSettings();
                foreach (DifficultyLevel mode in new[] { DifficultyLevel.Gentle, DifficultyLevel.Normal, DifficultyLevel.Precise })
                {
                    controller.DifficultySigns.Select((int)mode); yield return new WaitForSecondsRealtime(.8f);
                    yield return new WaitForEndOfFrame();
                    var ui = controller.GetComponent<UiRoot>();
                    var card = ui.Content.Q("difficulty-card"); var column = ui.Content.Q("difficulty-column");
                    var footer = ui.Content.Q(className: "mode-footer");
                    Require(Inside(ui.Safe.worldBound, column.worldBound), "Mode column outside safe area");
                    Require(!card.worldBound.Overlaps(footer.worldBound), "Mode card overlaps controls");
                    Require(Inside(ui.Safe.worldBound, footer.worldBound), "Mode controls outside safe area");
                    Capture("mode_" + hand.ToString().ToLowerInvariant() + "_" + mode.ToString().ToLowerInvariant() + ".png");
                }
            }
            var point = new GameObject("N2 world hint target");
            var camera = Camera.main; point.transform.position = camera.transform.position + camera.transform.forward * 10;
            var worldHint = point.AddComponent<WorldHintIcon>(); worldHint.Target = point.transform;
            yield return new WaitForSecondsRealtime(.3f);
            var hintElement = controller.GetComponent<UiRoot>().Root.Q("hint-icon-grip");
            Require(hintElement != null && hintElement.resolvedStyle.opacity > .9f, "World icon must fade in");
            float firstX = hintElement.style.left.value.value;
            point.transform.position += camera.transform.right;
            yield return new WaitForSecondsRealtime(.1f);
            Require(hintElement.style.left.value.value > firstX, "World icon must follow target");
            Capture("world_hint_icon.png");
            float nearScale = hintElement.style.scale.value.value.x;
            point.transform.position = camera.transform.position + camera.transform.forward * 24;
            yield return new WaitForSecondsRealtime(.1f);
            Require(hintElement.style.scale.value.value.x < nearScale, "World icon must scale with distance");
            worldHint.Visible = false; yield return new WaitForSecondsRealtime(.3f);
            Require(hintElement.resolvedStyle.opacity < .01f, "World icon must fade out"); Destroy(point);
            // Exercise overlays, input ownership, automatic timeout, and callback exactly once.
            bool done = false; int callbacks = 0;
            LevelIntroCard.Show("seed-hall", () => { done = true; callbacks++; });
            yield return new WaitForSecondsRealtime(.6f); Capture("intro_card.png");
            RequireIntroLayout(controller.GetComponent<UiRoot>());
            var active = HintOverlay.Active;
            using (var touch = PointerDownEvent.GetPooled()) controller.GetComponent<UiRoot>().Root.Q("hint-overlay").SendEvent(touch);
            active.Finish();
            Require(done && callbacks == 1, "Intro callback must run once");
            done = false;
            var beforeSource = app.Signals.Source;
            var source = new HintSignalSource(); app.Signals.UseSource(source);
            LevelIntroCard.Show("seed-hall", () => done = true);
            yield return new WaitForSecondsRealtime(.3f); source.Value = new SignalFrame(.9f, 0);
            yield return new WaitForSecondsRealtime(.3f);
            Require(done, "Signal must skip intro card");
            app.Signals.UseSource(beforeSource);
            done = false; FinaleScene.Play(() => done = true);
            yield return new WaitForSecondsRealtime(.6f); Capture("finale_overlay.png");
            yield return new WaitForSecondsRealtime(6.4f); Capture("finale_caption.png");
            Require(!string.IsNullOrEmpty(controller.GetComponent<UiRoot>().Root.Q<Label>(className: "hint-caption")?.text), "Finale caption must appear");
            float deadline = Time.unscaledTime + 15;
            while (!done && Time.unscaledTime < deadline) yield return null;
            Require(done, "Finale did not complete");
        }
        sealed class HintSignalSource : ISignalSource
        {
            public SignalFrame Value;
            public string DisplayName => "N2 signal skip test";
            public SignalFrame Read(float deltaTime) => Value;
            public void ResetSignals() => Value = SignalFrame.Rest;
        }
        // Also called by RC capture immediately after opening a fresh Level scene.
        public static void RequireIntroLayout(UiRoot ui)
        {
            Require(HintOverlay.Active != null, "Intro card did not attach");
            var card = ui.Root.Q("hint-card");
            Require(card != null, "Intro card element is missing");
            var safe = ui.Safe.worldBound; var bounds = card.worldBound;
            Require(Inside(safe, bounds), "Intro card is outside safe area");
            Require(Vector2.Distance(bounds.center, safe.center) <= 2f, "Intro card is not centered in safe area");
            Require(Mathf.Abs(bounds.width - Mathf.Min(980f, safe.width - 48f)) <= 2f &&
                Mathf.Abs(bounds.height - Mathf.Min(680f, safe.height - 48f)) <= 2f, "Intro card did not receive its full layout size");
            Require(HintOverlay.Active.Player.worldBound.height > 160f, "Intro diagram collapsed before the safe area was ready");
        }
        static bool Inside(Rect outer, Rect inner) => inner.xMin >= outer.xMin - 1 && inner.yMin >= outer.yMin - 1 && inner.xMax <= outer.xMax + 1 && inner.yMax <= outer.yMax + 1;
        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        void Capture(string file)
        {
            var texture = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(_folder, file), texture.EncodeToPNG()); Destroy(texture); _manifest.files.Add(file);
        }
        void OpenEncoder(string name)
        {
            string file = Path.Combine(_folder, name + ".mp4");
            var start = new System.Diagnostics.ProcessStartInfo("/usr/bin/ffmpeg", "-hide_banner -loglevel error -y -f rawvideo -pixel_format rgb24 -video_size " + Screen.width + "x" + Screen.height + " -framerate 30 -i pipe:0 -vf vflip -an -c:v libopenh264 -b:v 3500k -pix_fmt yuv420p -movflags +faststart \"" + file.Replace("\"", "\\\"") + "\"")
            { UseShellExecute = false, RedirectStandardInput = true };
            _encoder = System.Diagnostics.Process.Start(start); _pixels = _encoder.StandardInput.BaseStream; _manifest.files.Add(name + ".mp4");
        }
        void WriteFrame(string screenshot)
        {
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            if (screenshot != null) { File.WriteAllBytes(Path.Combine(_folder, screenshot), texture.EncodeToPNG()); _manifest.files.Add(screenshot); }
            var rgb = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            rgb.SetPixels32(texture.GetPixels32()); rgb.Apply(false);
            var bytes = rgb.GetRawTextureData<byte>().ToArray(); _pixels.Write(bytes, 0, bytes.Length);
            Destroy(rgb); Destroy(texture);
        }
        void CloseEncoder()
        {
            if (_encoder == null) return;
            _pixels.Close(); _encoder.WaitForExit();
            if (_encoder.ExitCode != 0) throw new InvalidOperationException("ffmpeg failed: " + _encoder.ExitCode);
            _encoder.Dispose(); _encoder = null; _pixels = null;
        }
        void Restore()
        {
            if (_hadSettings) PlayerPrefs.SetString(Key, _settingsBefore); else PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }
    }
}
#endif
