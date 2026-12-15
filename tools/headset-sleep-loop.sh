#!/usr/bin/env bash
# Puts the headset to sleep and wakes it again, like the power button, and marks every cycle in logcat (tag SleepTest)
# so the log can be cut per cycle. The app must be running in the foreground.
#   tools/headset-sleep-loop.sh [cycles] [sleep seconds...]
#   tools/headset-sleep-loop.sh 3 3 15 60
set -u
. "$(dirname "$0")/unity-env.sh"
cycles=${1:-3}
[ $# -gt 0 ] && shift
[ $# -eq 0 ] && set -- 3 15
AWAKE_SECONDS=${AWAKE_SECONDS:-20}   # how long the app listens after each wake

mark() { "$ADB" shell log -t SleepTest "$1"; echo "$(date +%H:%M:%S) $1"; }

for ((i = 1; i <= cycles; i++)); do
    for s in "$@"; do
        mark "cycle $i: sleep ${s}s"
        "$ADB" shell input keyevent KEYCODE_SLEEP
        sleep "$s"
        "$ADB" shell input keyevent KEYCODE_WAKEUP
        mark "cycle $i: awake, listening ${AWAKE_SECONDS}s"
        sleep "$AWAKE_SECONDS"
    done
done
mark "done"
