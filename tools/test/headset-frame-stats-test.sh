#!/usr/bin/env bash
# Runs tools/headset-frame-stats.py on a saved VrApi log and, with a fake adb, through its recording path (the fake sleeps or
# fails; FRAME_STATS_ADB_TIMEOUT shortens the tool's adb timeout so the timeout case runs fast).
#   tools/test/headset-frame-stats-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
line() { echo "11-19 14:00:$1.028 15480 15594 I VrApi   : FPS=$2/72,Prd=26ms,Tear=$3,Early=0,Stale=$4,Stale2/5/10/max=0/0/0/0,VSnc=1,Lat=-4,Fov=0,CPU4/GPU=2/2,1382/456MHz,OC=3F,TA=0/38/38,SP=N/N/N,Mem=1708MHz,Free=3755MB,PLS=0,Temp=32.0C/0.0C,TW=1.45ms,App=$5ms,GD=0.00ms,SPC=0.00ms,CPU&GPU=$6ms,LCnt=2(DR72,LM2),GPU%=0.30,CPU%=0.26(W0.28),CFL=11.32/14.44,ICFLp95=13.27,LD=0,SF=1.50,DpuScale=1.00,LP=0,DVFS=0,Preempt=160,PoseAgeP95=0.00"; }
{ echo "--------- beginning of main"; line 01 72 0 0 1.80 7.00; line 02 73 1 4 2.60 10.20; line 03 60 0 0 1.90 8.00; } > "$fake/log"

pass=0 fail=0
expect() { # expect <name> <text that must appear>
    if grep -qF -- "$2" <<<"$out"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1 (missing: $2)"; fi
}
out=$("$repo/tools/headset-frame-stats.py" --from-file "$fake/log" 2>&1)
expect "counts the samples" "3 samples"
expect "frame time max" "frame ms (CPU&GPU)       7.0    8.40    10.2"
expect "render scale" "render scale"
expect "second below the target, stale second, tear second" "seconds below the target: 1, with stale frames: 1, with a tear: 1"
echo "--------- beginning of main" > "$fake/empty"
out=$("$repo/tools/headset-frame-stats.py" --from-file "$fake/empty" 2>&1)
expect "says why when there are no lines" "no VrApi lines"
# a second process logging VrApi too (#345): only the one with more lines is counted
{ cat "$fake/log"; line 02 40 0 0 1.00 2.00 | sed 's/15480 15594/999 888/'; } > "$fake/two"
out=$("$repo/tools/headset-frame-stats.py" --from-file "$fake/two" 2>&1)
expect "warns when it has to guess the pid" "warning: no app pid known"
expect "counts the main pid only" "3 samples, one per second, lines of pid 999 left out"
fake_adb() { # fake_adb <script body>: an adb that answers `devices` with a headset unless the body handles it first
    printf '#!/bin/sh\n%s\n' "$1" > "$fake/adb"; chmod +x "$fake/adb"
}
run() { out=$(ADB="$fake/adb" FRAME_STATS_ADB_TIMEOUT=${TIMEOUT:-5} "$repo/tools/headset-frame-stats.py" 1 2>&1; echo "exit code $?"); }
devices='[ "$1" = devices ] && { echo "List of devices attached"; echo "ABC	device"; exit 0; }'

fake_adb 'echo "List of devices attached"'
run
expect "says when no headset is on adb" "no headset on adb: reconnect it"
expect "exit code 1 without a headset" "exit code 1"
fake_adb 'sleep 3'
TIMEOUT=0.5 run
expect "says when adb times out" "adb devices timed out after 0.5 s"
expect "exit code 1 on a timeout" "exit code 1"
fake_adb 'echo "no permissions" >&2; exit 1'
run
expect "says when adb fails" "adb devices failed (1): no permissions"
expect "exit code 1 when adb fails" "exit code 1"
fake_adb "$devices"'
[ "$1" = shell ] && exit 0'
run
expect "says when the app has no pid" "app not running or not in the foreground"
expect "exit code 1 without a pid" "exit code 1"
fake_adb "$devices"'
[ "$1" = shell ] && { echo 4242; exit 0; }
[ "$1" = logcat ] && [ "$2" = -d ] && cat "'"$fake/two"'"; exit 0'
run
expect "says when the app pid has no lines" "app not running or not in the foreground (no VrApi lines of its pid)"
expect "exit code 1 without lines of the pid" "exit code 1"
fake_adb "$devices"'
[ "$1" = shell ] && { echo 999; exit 0; }
[ "$1" = logcat ] && [ "$2" = -d ] && cat "'"$fake/two"'"; exit 0'
run
expect "counts the app pid even when another has more lines" "1 samples, one per second, lines of pid 15480 left out"
echo "$pass passed, $fail failed"
[ $fail = 0 ]
