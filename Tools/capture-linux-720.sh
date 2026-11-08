#!/usr/bin/env bash
# Sway/XWayland: capture a floating 1280x720 player instead of a tiled window.
set -euo pipefail

rostok_tools_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
rostok_project=$(cd -- "$rostok_tools_dir/.." && pwd)
rostok_binary="$rostok_project/Builds/Linux/Rostok.x86_64"
rostok_output=${1:-"$rostok_project/Builds/Captures/run2_720"}
rostok_log=${2:-"$rostok_project/Logs/capture-720.log"}

for rostok_tool in swaymsg jq python3; do
    if ! command -v "$rostok_tool" >/dev/null 2>&1; then
        echo "Required command is missing: $rostok_tool" >&2
        exit 1
    fi
done
if [[ -z ${SWAYSOCK:-} ]]; then
    echo "Run this helper in the active Sway session." >&2
    exit 1
fi
if [[ ! -x "$rostok_binary" ]]; then
    echo "Build the Linux player first: $rostok_binary" >&2
    exit 1
fi
mkdir -p "$rostok_output" "$(dirname -- "$rostok_log")"

"$rostok_binary" -force-glcore -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -popupwindow \
    -rostokCapture "$rostok_output" -logFile "$rostok_log" &
rostok_capture_pid=$!

rostok_cleanup() {
    if kill -0 "$rostok_capture_pid" 2>/dev/null; then
        kill "$rostok_capture_pid" 2>/dev/null || true
        wait "$rostok_capture_pid" 2>/dev/null || true
    fi
}
trap rostok_cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

rostok_mapped=false
for ((rostok_attempt = 0; rostok_attempt < 400; rostok_attempt++)); do
    if swaymsg -t get_tree -r | jq -e --argjson p "$rostok_capture_pid" \
        '[.. | objects | select(.pid? == $p)] | length > 0' >/dev/null; then
        rostok_mapped=true
        break
    fi
    if ! kill -0 "$rostok_capture_pid" 2>/dev/null; then
        wait "$rostok_capture_pid"
        exit 1
    fi
    sleep 0.05
done
if [[ $rostok_mapped != true ]]; then
    echo "No Sway window mapped for Rostok PID $rostok_capture_pid" >&2
    exit 1
fi

swaymsg "[pid=$rostok_capture_pid] fullscreen disable, floating enable, border none, resize set width 1280 px height 720 px, move position center"
rostok_sized=false
for ((rostok_attempt = 0; rostok_attempt < 40; rostok_attempt++)); do
    if swaymsg -t get_tree -r | jq -e --argjson p "$rostok_capture_pid" \
        '[.. | objects | select(.pid? == $p and .window_rect.width == 1280 and .window_rect.height == 720 and .fullscreen_mode == 0)] | length > 0' >/dev/null; then
        rostok_sized=true
        break
    fi
    sleep 0.05
done
if [[ $rostok_sized != true ]]; then
    echo "Sway did not give the player an exact 1280x720 content area." >&2
    exit 1
fi
swaymsg -t get_tree -r | jq --argjson p "$rostok_capture_pid" \
    '.. | objects | select(.pid? == $p) | {pid, name, rect, window_rect, fullscreen_mode}'

wait "$rostok_capture_pid"
python3 - "$rostok_output/capture-manifest.json" <<'PY'
import json
import sys
from pathlib import Path

path = Path(sys.argv[1])
manifest = json.loads(path.read_text())
shots = manifest.get("screenshots", [])
wrong = [(shot["file"], shot["width"], shot["height"]) for shot in shots
         if (shot["width"], shot["height"]) != (1280, 720)]
assert manifest["status"] == "passed", manifest.get("error", manifest["status"])
assert len(shots) == 21, len(shots)
assert not wrong, wrong
print(f"Verified {len(shots)} real 1280x720 screenshots: {path}")
PY
