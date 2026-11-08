#!/usr/bin/env bash
set -euo pipefail
if (( $# < 4 )); then
 echo "Usage: $0 WIDTH HEIGHT OUTPUT_FOLDER PLAYER_LOG [DebugCapture arguments...]" >&2
 exit 2
fi
rostok_width=$1
rostok_height=$2
rostok_folder=$3
rostok_log=$4
shift 4
rostok_tools_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
rostok_project=$(cd -- "$rostok_tools_dir/.." && pwd)
rostok_binary=${ROSTOK_PLAYER:-"$rostok_project/Builds/Linux/Rostok.x86_64"}
if ! swaymsg -t get_outputs -r | jq -e 'any(.[]; .name == "HEADLESS-1")' >/dev/null; then
 swaymsg create_output >/dev/null
fi
mkdir -p "$rostok_folder" "$(dirname "$rostok_log")"
swaymsg "output HEADLESS-1 enable mode ${rostok_width}x${rostok_height} pos 1920 0 scale 1" >/dev/null
"$rostok_binary" -force-glcore -screen-fullscreen 0 -screen-width "$rostok_width" -screen-height "$rostok_height" -popupwindow -rostokCapture "$rostok_folder" -logFile "$rostok_log" "$@" &
rostok_capture_pid=$!
printf '%s\n' "$rostok_capture_pid" > "$rostok_folder/player.pid"
trap 'swaymsg "output HEADLESS-1 disable" >/dev/null || true; swaymsg "seat seat0 cursor set 960 540" >/dev/null || true' EXIT
swaymsg "seat seat0 cursor set $((1920 + rostok_width / 2)) $((rostok_height / 2))" >/dev/null
rostok_mapped=false
for ((rostok_attempt = 0; rostok_attempt < 400; rostok_attempt++)); do
 if swaymsg -t get_tree -r | jq -e --argjson p "$rostok_capture_pid" '[.. | objects | select(.pid? == $p)] | length > 0' >/dev/null; then
  rostok_mapped=true
  break
 fi
 if ! kill -0 "$rostok_capture_pid" 2>/dev/null; then wait "$rostok_capture_pid"; exit 1; fi
 sleep 0.05
done
if [[ $rostok_mapped != true ]]; then echo 'Player did not map a window'; exit 1; fi
swaymsg "[pid=$rostok_capture_pid] move container to output HEADLESS-1, fullscreen enable" >/dev/null
swaymsg -t get_tree -r | jq --argjson p "$rostok_capture_pid" '.. | objects | select(.pid? == $p) | {pid,name,rect,window_rect,fullscreen_mode}' > "$rostok_folder/window.json"
wait "$rostok_capture_pid"
python3 - "$rostok_folder/capture-manifest.json" "$rostok_width" "$rostok_height" <<'PY'
import json,sys,struct
from pathlib import Path
path=Path(sys.argv[1]); w,h=map(int,sys.argv[2:]); m=json.loads(path.read_text())
assert m['status']=='passed', m.get('error',m['status'])
wrong=[(x['file'],x['width'],x['height']) for x in m['screenshots'] if (x['width'],x['height'])!=(w,h)]
assert not wrong, wrong
for shot in m['screenshots']:
 png=path.parent/shot['file']
 assert struct.unpack('>II',png.read_bytes()[16:24])==(w,h), str(png)
print('Verified',len(m['screenshots']),'screenshots',w,h,path)
PY
