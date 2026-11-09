using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Rostok.Core;
using Rostok.Runtime;
using Rostok.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.Gameplay
{
    /// <summary>Opt-in geometry QA of the shared gauges at phone and compact widths.</summary>
    [DefaultExecutionOrder(-950)]
    public sealed class GaugesDebugCapture : MonoBehaviour
    {
        [Serializable] sealed class Shot
        {
            public string file, layout, mode;
            public int width, height, activeForceChannel;
            public float value;
            public Rect firstGauge, secondGauge, firstTube, secondTube, firstLiquid, secondLiquid;
            public bool safeGauges;
        }
        [Serializable] sealed class Manifest
        {
            public string status = "running", error;
            public string method = "Rendering-only preview of the production ChannelGaugesView and CapsuleGaugeVisual; no gameplay signal is generated.";
            public List<Shot> shots = new List<Shot>();
        }
        readonly Manifest _manifest = new Manifest();
        string _folder;
        UiRoot _ui;
        int _requestedWidth, _requestedHeight;
        static readonly float[] Values = { 0f, .03f, .1f, .5f, 1f };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-rostokGaugeCapture");
            if (index < 0 || index + 1 >= args.Length) return;
            UiRoot.ForceTouch = true;
            var go = new GameObject("[GaugesDebugCapture]");
            DontDestroyOnLoad(go);
            go.AddComponent<GaugesDebugCapture>()._folder = args[index + 1];
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(_folder);
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            while (stack.Count > 0)
            {
                bool moved = false; object value = null; Exception failure = null;
                try { moved = stack.Peek().MoveNext(); if (moved) value = stack.Peek().Current; }
                catch (Exception e) { failure = e; }
                if (failure != null)
                {
                    _manifest.status = "failed"; _manifest.error = failure.ToString(); Write();
                    Debug.LogError("[GaugeCapture] " + failure); Application.Quit(2); yield break;
                }
                if (!moved) { stack.Pop(); continue; }
                if (value is IEnumerator nested) stack.Push(nested); else yield return value;
            }
            _manifest.status = "passed"; Write();
            Debug.Log("[GaugeCapture] PASS: " + _manifest.shots.Count); Application.Quit(0);
        }

        IEnumerator Run()
        {
            float until = Time.realtimeSinceStartup + 12f;
            while ((_ui = FindFirstObjectByType<UiRoot>()) == null || _ui.Gauges == null || _ui.Gauges.panel == null)
            {
                if (Time.realtimeSinceStartup > until) throw new InvalidOperationException("No UI root");
                yield return null;
            }
            var args = Environment.GetCommandLineArgs();
            int Dimension(string key, int fallback)
            { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int value) ? value : fallback; }
            _requestedWidth = Dimension("-screen-width", 2400); _requestedHeight = Dimension("-screen-height", 1080);
            Screen.SetResolution(_requestedWidth, _requestedHeight, FullScreenMode.Windowed);
            until = Time.realtimeSinceStartup + 8f;
            while (Screen.width != _requestedWidth || Screen.height != _requestedHeight)
            { if (Time.realtimeSinceStartup > until) throw new InvalidOperationException("Native resolution did not settle"); yield return null; }
            yield return new WaitForSecondsRealtime(.4f);
            Application.targetFrameRate = 60;
            var app = RostokApp.Instance;
            app.Signals.NavigationSuspended = true;
            // Keep the actual stage and edge gauges. Hide scene-specific labels only for clear form inspection.
            _ui.Content.style.display = DisplayStyle.None;
            _ui.Gauges.SetPrecisionMode(true);
            foreach (bool compact in new[] { false, true })
            {
                _ui.Root.EnableInClassList("has-pads", !compact);
                _ui.Gauges.SetForceContext(0, null);
                _ui.Gauges.SetBand(ControlState.Down, .4f, .65f);
                foreach (float value in Values)
                {
                    string layout = compact ? "compact" : "touch";
                    yield return Capture(layout + "_" + Mathf.RoundToInt(value * 100f).ToString("000"), layout, value, 0, "");
                }
            }
            _ui.Root.EnableInClassList("has-pads", true);
            _ui.Gauges.SetBand(ControlState.Down, .4f, .65f);
            yield return Capture("mode_grip", "touch", .5f, 2, "Хват");
            _ui.Gauges.SetBand(ControlState.Up, .35f, .7f);
            yield return Capture("mode_gate", "touch", .5f, 1, "Шлюз");
            yield return Capture("mode_water", "touch", .5f, 1, "Полив");
        }

        IEnumerator Capture(string filename, string layout, float value, int channel, string mode)
        {
            _ui.Gauges.SetForceContext(channel, mode);
            _ui.Gauges.DebugPreviewLevel(value);
            // Use active isolated input for the preview colors; the preview never reaches SignalHub.
            _ui.Gauges.Refresh(new ProcessedSignal(value, value, true, true, ControlState.Down, value, value), new ChannelSettings());
            yield return null; yield return null; yield return new WaitForEndOfFrame();
            var first = _ui.Gauges.Q<VisualElement>(className: "gauge--up");
            var second = _ui.Gauges.Q<VisualElement>(className: "gauge--down");
            var firstTube = first.Q<VisualElement>(className: "gauge__tube");
            var secondTube = second.Q<VisualElement>(className: "gauge__tube");
            var shot = new Shot { file = filename + ".png", layout = layout, mode = mode, value = value,
                activeForceChannel = channel, width = Screen.width, height = Screen.height,
                firstGauge = ScreenRect(first), secondGauge = ScreenRect(second), firstTube = ScreenRect(firstTube), secondTube = ScreenRect(secondTube),
                firstLiquid = CapsuleGaugeVisual.LiquidBounds(firstTube.contentRect.size, value),
                secondLiquid = CapsuleGaugeVisual.LiquidBounds(secondTube.contentRect.size, value) };
            var safe = _ui.Safe.worldBound;
            shot.safeGauges = safe.Contains(first.worldBound.min) && safe.Contains(first.worldBound.max) &&
                safe.Contains(second.worldBound.min) && safe.Contains(second.worldBound.max);
            if (!shot.safeGauges) throw new InvalidOperationException("Gauge outside safe area");
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            float captureDeadline = Time.realtimeSinceStartup + 8f;
            while (texture.width != _requestedWidth || texture.height != _requestedHeight)
            {
                int actualWidth = texture.width, actualHeight = texture.height;
                Destroy(texture);
                if (Time.realtimeSinceStartup >= captureDeadline)
                    throw new InvalidOperationException($"Screenshot size {actualWidth}x{actualHeight}, expected {_requestedWidth}x{_requestedHeight}");
                yield return null; yield return new WaitForEndOfFrame();
                texture = ScreenCapture.CaptureScreenshotAsTexture();
            }
            // Window geometry can lag behind Screen.width as well; sample it after the final framebuffer.
            shot.width = texture.width; shot.height = texture.height;
            shot.firstGauge = ScreenRect(first); shot.secondGauge = ScreenRect(second);
            shot.firstTube = ScreenRect(firstTube); shot.secondTube = ScreenRect(secondTube);
            shot.firstLiquid = CapsuleGaugeVisual.LiquidBounds(firstTube.contentRect.size, value);
            shot.secondLiquid = CapsuleGaugeVisual.LiquidBounds(secondTube.contentRect.size, value);
            File.WriteAllBytes(Path.Combine(_folder, shot.file), texture.EncodeToPNG()); Destroy(texture);
            yield return null;
            _manifest.shots.Add(shot); Write();
        }

        Rect ScreenRect(VisualElement element)
        {
            var bounds = element.worldBound; var root = _ui.Root.worldBound;
            return new Rect((bounds.x - root.x) / root.width * Screen.width, (bounds.y - root.y) / root.height * Screen.height,
                bounds.width / root.width * Screen.width, bounds.height / root.height * Screen.height);
        }
        void Write() => File.WriteAllText(Path.Combine(_folder, "capture-manifest.json"), JsonUtility.ToJson(_manifest, true));
    }
}
