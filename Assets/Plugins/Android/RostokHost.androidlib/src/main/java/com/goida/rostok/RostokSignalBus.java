package com.goida.rostok;

import android.app.Activity;
import android.content.Intent;
import android.os.SystemClock;

/** Same-process latest-value mailbox. Host writers may run on any thread. */
public final class RostokSignalBus {
    private static final double[] emg = new double[4], pattern = new double[4];
    private RostokSignalBus() {}
    public static synchronized void pushEmg(int a1, int a2) {
        emg[0] = Math.max(0, Math.min(255, a1)); emg[1] = Math.max(0, Math.min(255, a2));
        emg[2]++; emg[3] = SystemClock.elapsedRealtime();
    }
    // 0 neutral, 1 flexion, 2 extension, 3 pronation, 4 supination, 5 adduction, 6 abduction.
    public static synchronized void pushPattern(int gesture, float confidence) {
        if (gesture < 0 || gesture > 6 || Float.isNaN(confidence) || Float.isInfinite(confidence)) return;
        pattern[0] = gesture; pattern[1] = Math.max(0, Math.min(1, confidence));
        pattern[2]++; pattern[3] = SystemClock.elapsedRealtime();
    }
    public static synchronized double[] poll(boolean gestures) { double[] s = gestures ? pattern : emg; return new double[] { s[0], s[1], s[2], s[3], SystemClock.elapsedRealtime() - s[3] }; }
    public static synchronized String takeCommand(Activity activity) {
        Intent intent = activity.getIntent();
        if (intent == null) return null;
        String command = intent.getStringExtra("rostok.command");
        intent.removeExtra("rostok.command");
        return command;
    }
    public static void returnResult(final Activity activity, final String json) {
        activity.runOnUiThread(() -> {
            activity.setResult(Activity.RESULT_OK, new Intent().putExtra("rostok.result", json));
            activity.finish();
        });
    }
}
