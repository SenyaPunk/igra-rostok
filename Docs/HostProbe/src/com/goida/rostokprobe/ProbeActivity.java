package com.goida.rostokprobe;

import android.app.Activity;
import android.os.Bundle;
import android.content.Intent;
import android.widget.TextView;
import android.util.Log;

/** Manual acceptance host. It must be launched with --es command '<contract-json>'. */
public final class ProbeActivity extends Activity {
    private TextView status;
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        status = new TextView(this); status.setTextSize(18); status.setPadding(30, 50, 30, 30);
        status.setText("Waiting for Rostok result..."); setContentView(status);
        if (state == null) {
            String command = getIntent().getStringExtra("command");
            Intent game = new Intent();
            game.setClassName("com.goida.rostok", "com.unity3d.player.UnityPlayerGameActivity");
            game.putExtra("rostok.command", command);
            startActivityForResult(game, 73);
        }
    }
    @Override protected void onActivityResult(int request, int code, Intent data) {
        super.onActivityResult(request, code, data);
        String json = data == null ? null : data.getStringExtra("rostok.result");
        Log.i("RostokProbe", "request=" + request + " resultCode=" + code + " rostok.result=" + json);
        status.setText("request=" + request + " resultCode=" + code + "\n" + json);
    }
}
