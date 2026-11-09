#!/usr/bin/env bash
set -euo pipefail
ROOT=$(cd "$(dirname "$0")" && pwd)
UNITY_EDITOR_ROOT="${UNITY_EDITOR_ROOT:-$HOME/Unity/Hub/Editor/6000.3.28f1/Editor}"
SDK="${ANDROID_SDK_ROOT:-$UNITY_EDITOR_ROOT/Data/PlaybackEngines/AndroidPlayer/SDK}"
JDK="${JAVA_HOME:-$UNITY_EDITOR_ROOT/Data/PlaybackEngines/AndroidPlayer/OpenJDK}"
BT="${ANDROID_BUILD_TOOLS:-$SDK/build-tools/36.0.0}"
PLATFORM="${ANDROID_PLATFORM_JAR:-$SDK/platforms/android-36/android.jar}"
OUT="${1:-$ROOT/Builds}"
mkdir -p "$OUT/classes" "$OUT/dex"
"$JDK/bin/javac" -source 8 -target 8 -classpath "$PLATFORM" -d "$OUT/classes" "$ROOT/src/com/goida/rostokprobe/ProbeActivity.java"
JAVA_HOME="$JDK" "$BT/d8" --min-api 26 --lib "$PLATFORM" --output "$OUT/dex" "$OUT/classes/com/goida/rostokprobe/ProbeActivity.class"
"$BT/aapt" package -f -M "$ROOT/AndroidManifest.xml" -I "$PLATFORM" -F "$OUT/probe-unsigned.apk"
(cd "$OUT/dex" && zip -q -u "$OUT/probe-unsigned.apk" classes.dex)
"$BT/zipalign" -f 4 "$OUT/probe-unsigned.apk" "$OUT/probe-aligned.apk"
if [ ! -f "$OUT/probe.keystore" ]; then
  "$JDK/bin/keytool" -genkeypair -keystore "$OUT/probe.keystore" -alias probe -storepass android -keypass android -dname 'CN=Local Rostok probe' -keyalg RSA -validity 1000 >/dev/null 2>&1
fi
JAVA_HOME="$JDK" "$BT/apksigner" sign --ks "$OUT/probe.keystore" --ks-key-alias probe --ks-pass pass:android --out "$OUT/RostokProbe.apk" "$OUT/probe-aligned.apk"
