using System;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Scripting;

namespace Rostok.Runtime
{
    /// <summary>One native event is shared by all UI readers in one Unity frame.</summary>
    public sealed class BackEventLatch
    {
        int _pending;
        int _frame = int.MinValue;
        bool _pressed;

        public void Post() => Interlocked.Exchange(ref _pending, 1);
        public bool Read(int frame, bool escape)
        {
            if (_frame != frame)
            {
                bool pending = Interlocked.Exchange(ref _pending, 0) != 0;
                _pressed = pending || escape;
                _frame = frame;
            }
            return _pressed;
        }
    }

    /// <summary>Escape on desktop/API26–32; predictive system Back on Android13+.</summary>
    public static class BackInput
    {
        static readonly BackEventLatch Events = new BackEventLatch();
        public static bool PressedThisFrame => Events.Read(Time.frameCount,
            Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame);

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject _activity, _dispatcher;
        static SystemBackCallback _callback;

        [Preserve]
        sealed class SystemBackCallback : AndroidJavaProxy
        {
            public SystemBackCallback() : base("android.window.OnBackInvokedCallback") { }
            // Called from Android's UI thread, never touch Unity objects here.
            [Preserve] public void onBackInvoked() => Events.Post();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void RegisterSystemBack()
        {
            try
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                if (version.GetStatic<int>("SDK_INT") < 33) return;
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                _activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                _callback = new SystemBackCallback();
                _activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    try
                    {
                        _dispatcher = _activity.Call<AndroidJavaObject>("getOnBackInvokedDispatcher");
                        // Android PRIORITY_OVERLAY: notebook/pause owns the Back action.
                        _dispatcher.Call("registerOnBackInvokedCallback", 1000000, _callback);
                    }
                    catch (Exception e) { Debug.LogWarning("[Rostok] Android Back registration: " + e.Message); }
                }));
                Application.quitting += UnregisterSystemBack;
            }
            catch (Exception e) { Debug.LogWarning("[Rostok] Android Back initialization: " + e.Message); }
        }

        static void UnregisterSystemBack()
        {
            if (_activity == null || _dispatcher == null || _callback == null) return;
            _activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                try { _dispatcher.Call("unregisterOnBackInvokedCallback", _callback); }
                catch (Exception) { /* Activity may already be destroyed on process exit. */ }
            }));
        }
#endif
    }
}
