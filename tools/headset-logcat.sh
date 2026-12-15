#!/usr/bin/env bash
# Writes the headset's logcat (only the lines about the app, audio, power and the lock screen) to tmp/headset-logs/ until stopped (Ctrl-C), and starts again when adb drops,
# e.g. while the headset sleeps. Note the time of day of a failure
# and look it up in the newest file.
#   tools/headset-logcat.sh
set -u
. "$(dirname "$0")/unity-env.sh"
dir="$(cd "$(dirname "$0")/.." && pwd)/tmp/headset-logs"
mkdir -p "$dir"
file="$dir/headset-$(date +%Y%m%d-%H%M%S).log"
echo "logging to $file"
while true; do
    "$ADB" wait-for-device
    "$ADB" logcat -v time | grep --line-buffered -E "Unity|XRClaw|xrclaw|Audio|AAudio|SleepTest|vrlockscreen|VrPower|vrpower|ActivityManager|PowerManager" >> "$file"
    echo "--- logcat ended $(date +%H:%M:%S), starting again" >> "$file"
    sleep 1
done
