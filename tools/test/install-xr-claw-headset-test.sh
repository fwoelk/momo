#!/usr/bin/env bash
# Runs tools/install-xr-claw-headset.sh against stub adb, ssh, networksetup and ipconfig, without a headset or a network (#324): which adb it
# takes, the app ID from the APK's name, the token fetched from the OpenClaw Server (never printed), the Wi-Fi address of the Mac.
#   tools/test/install-xr-claw-headset-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT
unset ADB ANDROID_SERIAL OPENCLAW_GATEWAY_SSH GW_USER GW_HOST GW_PORT XRCLAW_SERVICE_HOST

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

stub() { printf '#!/bin/sh\n%s\n' "$2" > "$3/$1"; chmod +x "$3/$1"; }
# fresh: a work folder with an APK, stubs in bin/, no Unity (editors/ is empty) and an adb on the PATH.
fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX")
    mkdir -p "$d/work" "$d/bin" "$d/editors"; : > "$d/calls"; : > "$d/work/XRClaw-v0.5.0.apk"
    stub adb 'echo "path-adb $*" >> "$CALLS"; case $1 in devices) printf "List of devices attached\n%b" "${FAKE_DEVICES-HEAD123\tdevice\n}" ;; push) cp "$2" "$CALLS.push.$(basename "$2")" ;; esac' "$d/bin"
    stub ssh 'echo "ssh $*" >> "$CALLS"; [ -z "${FAKE_SSH_FAIL:-}" ] || exit 255; echo "{\"gateway\":{\"auth\":{\"token\":\"secret-token-123\"}}}"' "$d/bin"
    stub networksetup 'printf "Hardware Port: Wi-Fi\nDevice: en7\n"' "$d/bin"
    stub ipconfig 'case "$2" in en7) echo "${FAKE_IP-192.0.2.55}" ;; esac' "$d/bin"
}
# unity_adb <version>: an adb of an Editor in editors/ that logs as "unity-adb <version>".
unity_adb() {
    local dir=$d/editors/$1/PlaybackEngines/AndroidPlayer/SDK/platform-tools; mkdir -p "$dir"
    printf '#!/bin/sh\necho "unity-adb %s $*" >> "$CALLS"\ncase $1 in devices) printf "List of devices attached\\nHEAD123\\tdevice\\n" ;; esac\n' "$1" > "$dir/adb"; chmod +x "$dir/adb"
}
# run <stdin> [args]
run() {
    local input=$1; shift
    out=$(cd "$d/work" && printf '%b' "$input" | PATH="$d/bin:/usr/bin:/bin" CALLS="$d/calls" UNITY_EDITORS_DIR="$d/editors" bash "$repo/tools/install-xr-claw-headset.sh" "$@" 2>&1); code=$?
}
called() { grep -q -- "$1" "$d/calls"; }

fresh; GW_USER=ubuntu GW_HOST=192.0.2.7 GW_PORT=2222 run ''
assert "with GW_ variables and an adb on the PATH it succeeds" [ $code = 0 ]
assert "the adb of the PATH is used when there is no Unity" called 'path-adb install -r -g XRClaw-v0.5.0.apk'
assert "the token is fetched with ssh://user@host:port" called 'ssh ssh://ubuntu@192.0.2.7:2222 cat .openclaw/openclaw.json'
assert "the app ID comes from the APK's name" called 'path-adb shell mkdir -p /sdcard/Android/data/de.hawkiel.xrclaw.v0_5_0/files'
assert "the token is pushed to the app" [ "$(cat "$d/calls.push.OpenClawToken.txt" 2>/dev/null)" = "secret-token-123" ]
assert "xrclaw.json holds the Wi-Fi address of the Mac" bash -c "grep -q '\"serviceHost\": \"192.0.2.55\"' '$d/calls.push.xrclaw.json'"
assert "the app is not started: started on an unworn headset it is muted" bash -c "! grep -qE 'monkey|am start' '$d/calls'"
assert "... and it says to open it in the headset" [ "${out/Unknown Sources/}" != "$out" ]
assert "the token is never printed" [ "${out/secret-token-123/}" = "$out" ]
assert "it says to start the XR Claw Server in Wi-Fi mode" [ "${out/--wifi/}" != "$out" ]

fresh; unity_adb 6000.0.1f1; unity_adb 6000.6.11f1; GW_USER=u GW_HOST=h run ''
assert "an Editor's adb wins over the PATH, the highest version of several" called 'unity-adb 6000.6.11f1 install'
assert "... and the adb of the PATH is not called" bash -c "! grep -q '^path-adb' '$d/calls'"

fresh; rm "$d/bin/adb"; GW_USER=u GW_HOST=h run ''
assert "no Unity and no adb on the PATH: it stops" [ $code != 0 ]
assert "... and names the download" [ "${out/developer.android.com\/tools\/releases\/platform-tools/}" != "$out" ]

fresh; unity_adb 6000.6.11f1; export ADB=$d/bin/adb; GW_USER=u GW_HOST=h run ''; unset ADB
assert "ADB overrides the Editor's adb" called 'path-adb install'

fresh; run 'ubuntu@192.0.2.7\n'
assert "without GW_ variables it asks for the target and succeeds" [ $code = 0 ]
assert "... and uses the answer" called 'ssh ubuntu@192.0.2.7 cat'

fresh; FAKE_DEVICES='' GW_USER=u GW_HOST=h run ''
assert "no headset: it stops" [ $code != 0 ]
assert "... naming USB debugging" [ "${out/USB debugging/}" != "$out" ]
fresh; FAKE_DEVICES='HEAD123\tunauthorized\n' GW_USER=u GW_HOST=h run ''
assert "an unauthorised headset: it stops" [ $code != 0 ]
assert "... naming Allow USB debugging" [ "${out/Allow USB debugging/}" != "$out" ]
fresh; FAKE_DEVICES='A\tdevice\nB\tdevice\n' GW_USER=u GW_HOST=h run ''
assert "two devices without ANDROID_SERIAL: it stops" [ $code != 0 ]
fresh; FAKE_SSH_FAIL=1 GW_USER=u GW_HOST=h run ''
assert "when ssh fails, it stops before it installs" bash -c "[ $code != 0 ] && ! grep -q 'install -r' '$d/calls'"
fresh; FAKE_IP='' GW_USER=u GW_HOST=h run ''
assert "no Wi-Fi address: it stops" [ $code != 0 ]
assert "... naming XRCLAW_SERVICE_HOST" [ "${out/XRCLAW_SERVICE_HOST/}" != "$out" ]
fresh; FAKE_IP='' XRCLAW_SERVICE_HOST=198.51.100.4 GW_USER=u GW_HOST=h run ''
assert "XRCLAW_SERVICE_HOST sets the address" bash -c "grep -q '198.51.100.4' '$d/calls.push.xrclaw.json'"
fresh; rm "$d/work/XRClaw-v0.5.0.apk"; GW_USER=u GW_HOST=h run ''
assert "no APK in the folder: it stops" [ $code != 0 ]
fresh; : > "$d/work/XRClaw-v0.4.0.apk"; GW_USER=u GW_HOST=h run ''
assert "two APKs and no argument: it stops" [ $code != 0 ]
fresh; : > "$d/work/XRClaw-v0.4.0.apk"; GW_USER=u GW_HOST=h run '' XRClaw-v0.4.0.apk
assert "an APK as argument is installed" called 'install -r -g XRClaw-v0.4.0.apk'
fresh; mv "$d/work/XRClaw-v0.5.0.apk" "$d/work/XRClaw-v0.5.0-rc1.apk"; GW_USER=u GW_HOST=h run ''
assert "a release candidate has the ID of its release" called 'shell mkdir -p /sdcard/Android/data/de.hawkiel.xrclaw.v0_5_0/files'
fresh; mv "$d/work/XRClaw-v0.5.0.apk" "$d/work/XRClaw-dev-v0.5.0-3-gabc.apk"; GW_USER=u GW_HOST=h run '' XRClaw-dev-v0.5.0-3-gabc.apk
assert "a dev build is refused" [ $code != 0 ]

echo "$pass passed, $fail failed"
[ $fail = 0 ]
