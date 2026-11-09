#!/usr/bin/env python3
"""Check the packaged host bus, not only Unity's successful build status."""
import argparse
import subprocess
import zipfile

parser = argparse.ArgumentParser()
parser.add_argument("apk")
parser.add_argument("--aapt", required=True)
args = parser.parse_args()
with zipfile.ZipFile(args.apk) as apk:
    dex = b"".join(apk.read(name) for name in apk.namelist() if name.endswith(".dex"))
    for symbol in (b"Lcom/goida/rostok/RostokSignalBus;", b"pushEmg", b"pushPattern", b"rostok.command", b"rostok.result"):
        assert symbol in dex, f"Missing host API in APK dex: {symbol!r}"
    assert "lib/arm64-v8a/libil2cpp.so" in apk.namelist(), "Missing ARM64 IL2CPP"
manifest = subprocess.check_output([args.aapt, "dump", "xmltree", args.apk, "AndroidManifest.xml"], text=True)
activities = manifest.split("E: activity ")[1:]
player = next(block for block in activities if "com.unity3d.player.UnityPlayerGameActivity" in block)
assert "android:launchMode" in player and "(type 0x10)0x1" in next(line for line in player.splitlines() if "android:launchMode" in line), "Player must use singleTop for Activity results"
badging = subprocess.check_output([args.aapt, "dump", "badging", args.apk], text=True)
assert "android.permission.INTERNET" not in badging, "Unexpected INTERNET permission"
assert "sdkVersion:'26'" in badging and "targetSdkVersion:'37'" in badging
print("Host bus, launchMode, ARM64, SDK and offline manifest verified")
