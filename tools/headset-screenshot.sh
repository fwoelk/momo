#!/usr/bin/env bash
# Takes screenshots of what the headset shows (Meta's capture service) and pulls them to tmp/headset-screenshots/.
# The headset must be worn and awake; the shot is the view the user has when it fires, passthrough room included, so
# look at the window to show. Several shots in a row let the user look at one window after the other.
#   tools/headset-screenshot.sh [count [seconds between shots]]     (default: 1 shot)
# Prints the path of each JPEG. Upload one to a merge request with tools/mr-upload.sh.
set -euo pipefail
. "$(dirname "$0")/unity-env.sh"
count=${1:-1}
pause=${2:-5}
dir="$(cd "$(dirname "$0")/.." && pwd)/tmp/headset-screenshots"
stamp=$(date +%Y%m%d-%H%M%S)
mkdir -p "$dir"

newest() { "$ADB" shell ls -t /sdcard/Oculus/Screenshots | head -1 | tr -d '\r'; }

for n in $(seq 1 "$count"); do
    before=$(newest)
    "$ADB" shell am startservice -n com.oculus.metacam/.capture.CaptureService -a TAKE_SCREENSHOT > /dev/null
    latest=$before
    for _ in $(seq 1 20); do
        sleep 0.5
        latest=$(newest)
        [ "$latest" != "$before" ] && break
    done
    [ "$latest" != "$before" ] || { echo "no new screenshot appeared: is the headset worn and awake?" >&2; exit 1; }
    sleep 1                                                    # the service is still writing the file
    out="$dir/headset-$stamp-$n.jpg"
    "$ADB" pull "/sdcard/Oculus/Screenshots/$latest" "$out" > /dev/null 2>&1
    echo "$out"
    [ "$n" -lt "$count" ] && sleep "$pause"
done
