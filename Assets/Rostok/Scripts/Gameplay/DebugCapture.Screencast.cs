#if UNITY_STANDALONE_LINUX
// Opt-in player render capture. Gameplay and the existing acceptance pilot stay unchanged.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Collections;
using UnityEngine;

namespace Rostok.Gameplay
{
    public sealed partial class DebugCapture
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartScreencast()
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-rostokScreencast");
            if (at < 0) return;
            var capture = UnityEngine.Object.FindFirstObjectByType<DebugCapture>();
            if (!capture || at + 1 >= args.Length || Array.IndexOf(args, "-rostokRc") < 0) throw new ArgumentException("Screencast requires -rostokCapture, -rostokRc and an encoder path");
            capture.enabled = false;
            capture._started = Time.realtimeSinceStartup;
            var recorder = capture.gameObject.AddComponent<RostokScreencastRecorder>();
            recorder.Initialize(capture, args[at + 1], capture._folder);
        }

        internal void ScreencastUpdate() { Update(); }
        internal void ScreencastRestore() { RestorePreferences(); }
        internal IEnumerator ScreencastPilot()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-rostokScreencastSettings") >= 0)
            {
                yield return new WaitForSecondsRealtime(1.4f);
                var app = Rostok.Runtime.RostokApp.Instance;
                app.Settings.GraphicsQuality = Rostok.Core.GraphicsQualityLevel.High;
                app.Settings.GraphicsInitialized = true;
                app.Settings.GraphicsAutoCalibrated = true;
                app.Settings.Source = Rostok.Core.SignalSourceKind.ChannelEmulator;
                app.Settings.HealthyHand = Rostok.Core.HealthyHand.Right;
                app.SaveSettings(); AttachSource();
                var menu = UnityEngine.Object.FindFirstObjectByType<Rostok.UI.MainMenuScreen>();
                yield return RcSettings(menu);
            }
            else yield return RunRc();
            yield return RcLevelLoss();
            yield return new WaitForSecondsRealtime(5);
        }
        internal void ScreencastFinish(string error)
        {
            _manifest.status = error == null ? "passed" : "failed";
            _manifest.error = error;
            WriteManifest();
            RestorePreferences();
        }
        internal bool ScreencastCanHold(string name)
        {
            return name == "01_menu" || name.Contains("results") || name == "20_mode_choice" ||
                name.Contains("notebook") || name.Contains("missions") || name.Contains("achievements") ||
                name.StartsWith("5", StringComparison.Ordinal) || name.Contains("paused");
        }
    }

    [DefaultExecutionOrder(-950)]
    internal sealed class RostokScreencastRecorder : MonoBehaviour
    {
        DebugCapture _capture;
        System.Diagnostics.Process _encoder;
        Stream _pixels;
        BinaryWriter _audio;
        StreamWriter _markers;
        Texture2D _texture;
        int _frame, _audioBytes, _rate, _channels;
        bool _recording, _finished;
        string _folder;

        internal void Initialize(DebugCapture capture, string encoder, string folder)
        {
            _capture = capture; _folder = folder;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Time.captureFramerate = 30;
            _texture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            string target = Path.Combine(folder, "render.mp4");
            var info = new System.Diagnostics.ProcessStartInfo(encoder,
                "-hide_banner -loglevel error -y -f rawvideo -pixel_format rgb24 -video_size " + Screen.width + "x" + Screen.height +
                " -framerate 30 -i pipe:0 -vf vflip -an -c:v libx264 -threads 3 -preset veryfast -crf 18 -pix_fmt yuv420p -movflags +faststart \"" + target + "\"")
            { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true };
            _encoder = System.Diagnostics.Process.Start(info);
            _encoder.ErrorDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) Debug.LogError("[ScreencastEncoder] " + e.Data); };
            _encoder.BeginErrorReadLine();
            _pixels = _encoder.StandardInput.BaseStream;
            _markers = new StreamWriter(Path.Combine(folder, "markers.jsonl"));
            _rate = AudioSettings.outputSampleRate;
            _channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            _recording = AudioRenderer.Start();
            Debug.Log("[Screencast] audio=" + _recording + " rate=" + _rate + " channels=" + _channels + " size=" + Screen.width + "x" + Screen.height);
            _audio = new BinaryWriter(File.Create(Path.Combine(folder, "game.wav")));
            WriteWavHeader(0);
            StartCoroutine(RenderFrames());
            Application.quitting += Finish;
        }
        void Update() { if (!_finished) _capture.ScreencastUpdate(); }
        IEnumerator Start()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(_capture.ScreencastPilot());
            string failure = null;
            while (stack.Count > 0)
            {
                object next = null; bool advance = false;
                try { advance = stack.Peek().MoveNext(); if (advance) next = stack.Peek().Current; }
                catch (Exception e) { failure = e.ToString(); }
                if (failure != null) break;
                if (!advance) { stack.Pop(); continue; }
                if (next is IEnumerator nested)
                {
                    var nameField = nested.GetType().GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (nested.GetType().Name.StartsWith("<Capture>", StringComparison.Ordinal) && nameField?.GetValue(nested) is string name)
                    {
                        _markers.WriteLine("{\"frame\":" + _frame + ",\"name\":\"" + name + "\"}"); _markers.Flush();
                        Debug.Log("[Screencast] frame=" + _frame + " name=" + name);
                        // Capture overhead can trigger the menu's automatic quality fallback.
                        // Start the settings demonstration from an explicit High fixture.
                        if (name == "50_settings_sections")
                        {
                            var app = Rostok.Runtime.RostokApp.Instance;
                            app.Settings.GraphicsQuality = Rostok.Core.GraphicsQualityLevel.High;
                            app.Settings.GraphicsInitialized = true;
                            app.Settings.GraphicsAutoCalibrated = true;
                            app.SaveSettings();
                        }
                        if (_capture.ScreencastCanHold(name))
                        {
                            int stop = _frame + (name == "01_menu" ? 150 : 90);
                            while (_frame < stop) yield return null;
                        }
                    }
                    // Yield instructions must go to Unity, not be manually unwound.
                    if (nested is CustomYieldInstruction) yield return nested;
                    else stack.Push(nested);
                }
                else yield return next;
            }
            if (failure != null) Debug.LogError("[Screencast] " + failure);
            _capture.ScreencastFinish(failure);
            Finish();
            Application.Quit(failure == null ? 0 : 2);
        }
        IEnumerator RenderFrames()
        {
            while (!_finished)
            {
                yield return new WaitForEndOfFrame();
                _texture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
                _pixels.Write(_texture.GetRawTextureData<byte>().ToArray(), 0, Screen.width * Screen.height * 3);
                if (_recording)
                {
                    int count = AudioRenderer.GetSampleCountForCaptureFrame() * _channels;
                    if (count > 0)
                    {
                        using (var samples = new NativeArray<float>(count, Allocator.Temp))
                        {
                            if (AudioRenderer.Render(samples))
                                for (int i = 0; i < count; i++) { _audio.Write((short)(Mathf.Clamp(samples[i], -1f, 1f) * 32767)); _audioBytes += 2; }
                        }
                    }
                }
                _frame++;
            }
        }
        void WriteWavHeader(int length)
        {
            _audio.Seek(0, SeekOrigin.Begin);
            _audio.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); _audio.Write(36 + length);
            _audio.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); _audio.Write(16);
            _audio.Write((short)1); _audio.Write((short)_channels); _audio.Write(_rate);
            _audio.Write(_rate * _channels * 2); _audio.Write((short)(_channels * 2)); _audio.Write((short)16);
            _audio.Write(System.Text.Encoding.ASCII.GetBytes("data")); _audio.Write(length);
        }
        void Finish()
        {
            if (_finished) return; _finished = true;
            if (_recording) AudioRenderer.Stop();
            _pixels?.Dispose();
            if (_encoder != null) { _encoder.WaitForExit(); Debug.Log("[Screencast] encoder exit=" + _encoder.ExitCode); _encoder.Dispose(); }
            if (_audio != null) { WriteWavHeader(_audioBytes); _audio.Dispose(); }
            _markers?.Dispose();
            File.WriteAllText(Path.Combine(_folder, "render-summary.json"), "{\"frames\":" + _frame + ",\"audioBytes\":" + _audioBytes + ",\"sampleRate\":" + _rate + ",\"channels\":" + _channels + "}");
            _capture.ScreencastRestore(); Time.captureFramerate = 0;
            Application.quitting -= Finish;
        }
    }
}

#endif
