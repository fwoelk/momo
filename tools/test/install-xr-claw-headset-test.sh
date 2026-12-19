#!/usr/bin/env bash
# Runs tools/install-xr-claw-headset.sh against stub adb, ssh, networksetup and ipconfig, without a headset or a network (#324): which adb it
# takes, the app ID from the APK's name, the token fetched from the OpenClaw Server (never printed), the Wi-Fi address of the Mac.
#   tools/test/install-xr-claw-headset-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT
unset ADB ANDROID_SERIAL OPENCLAW_SSH XRCLAW_SERVICE_HOST XRCLAW_TLS_DIR XRCLAW_CA_FILE XRCLAW_HTTPS_PORT XRCLAW_SYSTEM_DIR

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

stub() { printf '#!/bin/sh\n%s\n' "$2" > "$3/$1"; chmod +x "$3/$1"; }
# fresh: a work folder with an APK, stubs in bin/, no Unity (editors/ is empty) and an adb on the PATH.
fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX")
    mkdir -p "$d/work" "$d/bin" "$d/editors" "$d/tls/caddy/pki/authorities/local"
    : > "$d/calls"; : > "$d/work/XRClaw-v0.5.0.apk"
    printf '%s\n' "-----BEGIN CERTIFICATE-----" "FAKECA" "-----END CERTIFICATE-----" > "$d/tls/caddy/pki/authorities/local/root.crt"
    stub adb 'echo "path-adb $*" >> "$CALLS"; case $1 in devices) printf "List of devices attached\n%b" "${FAKE_DEVICES-HEAD123\tdevice\n}" ;; push) cp "$2" "$CALLS.push.$(basename "$3")" ;; esac' "$d/bin"
    stub ssh 'echo "ssh $*" >> "$CALLS"; [ -z "${FAKE_SSH_FAIL:-}" ] || exit 255; echo "{\"gateway\":{\"auth\":{\"token\":\"secret-token-123\"}}}"' "$d/bin"
    stub networksetup 'printf "Hardware Port: Wi-Fi\nDevice: en7\n"' "$d/bin"
    stub ipconfig 'case "$2" in en7) echo "${FAKE_IP-192.0.2.55}" ;; esac' "$d/bin"
    stub curl 'echo "curl $*" >> "$CALLS"; if [ -n "${FAKE_CURL_TLS_FAIL:-}" ]; then printf 000; exit 60; fi; printf "%s" "${FAKE_CURL_CODE:-200}"' "$d/bin"
}
# unity_adb <version>: an adb of an Editor in editors/ that logs as "unity-adb <version>".
unity_adb() {
    local dir=$d/editors/$1/PlaybackEngines/AndroidPlayer/SDK/platform-tools; mkdir -p "$dir"
    printf '#!/bin/sh\necho "unity-adb %s $*" >> "$CALLS"\ncase $1 in devices) printf "List of devices attached\\nHEAD123\\tdevice\\n" ;; esac\n' "$1" > "$dir/adb"; chmod +x "$dir/adb"
}
# run <stdin> [args]
run() {
    local input=$1; shift
    out=$(cd "$d/work" && printf '%b' "$input" | PATH="$d/bin:/usr/bin:/bin" CALLS="$d/calls" UNITY_EDITORS_DIR="$d/editors" XRCLAW_TLS_DIR="${XRCLAW_TLS_DIR:-$d/tls}" bash "$repo/tools/install-xr-claw-headset.sh" "$@" 2>&1); code=$?
}
called() { grep -q -- "$1" "$d/calls"; }

fresh; OPENCLAW_SSH=ubuntu@192.0.2.7:2222 run ''
assert "with OPENCLAW_SSH and an adb on the PATH it succeeds" [ $code = 0 ]
assert "the adb of the PATH is used when there is no Unity" called 'path-adb install -r -g XRClaw-v0.5.0.apk'
assert "the token is fetched with ssh://user@host:port" called 'ssh ssh://ubuntu@192.0.2.7:2222 cat .openclaw/openclaw.json'
assert "other XR Claw versions on the headset stay: nothing is uninstalled or cleared" bash -c "! grep -qE 'uninstall|pm clear|rm ' '$d/calls'"
assert "the app ID comes from the APK's name" called 'path-adb shell mkdir -p /sdcard/Android/data/de.hawkiel.xrclaw.v0_5_0/files'
assert "the token is pushed to the app" [ "$(cat "$d/calls.push.OpenClawToken.txt" 2>/dev/null)" = "secret-token-123" ]
assert "xrclaw.json holds the Wi-Fi address of the Mac" bash -c "grep -q '\"serviceHost\": \"192.0.2.55\"' '$d/calls.push.xrclaw.json'"
assert "default httpsPort is omitted from xrclaw.json" bash -c "! grep -q 'httpsPort' '$d/calls.push.xrclaw.json'"
assert "xrclaw-ca.crt is pushed to the app" cmp -s "$d/tls/caddy/pki/authorities/local/root.crt" "$d/calls.push.xrclaw-ca.crt"
assert "HTTPS reachability is checked with --cacert on :18443" called 'curl .*--cacert .*root.crt.*https://192.0.2.55:18443/openclaw/v1/models'
assert "the token stays off command lines" bash -c "! grep -q 'secret-token-123' '$d/calls'"
assert "the app is not started: started on an unworn headset it is muted" bash -c "! grep -qE 'monkey|am start' '$d/calls'"
assert "... and it says to open it in the headset" [ "${out/Unknown Sources/}" != "$out" ]
assert "the token is never printed" [ "${out/secret-token-123/}" = "$out" ]
assert "it says to start the XR Claw Server in Wi-Fi mode" [ "${out/--wifi/}" != "$out" ]

fresh; unity_adb 6000.0.1f1; unity_adb 6000.6.11f1; OPENCLAW_SSH=u@h run ''
assert "an Editor's adb wins over the PATH, the highest version of several" called 'unity-adb 6000.6.11f1 install'
assert "... and the adb of the PATH is not called" bash -c "! grep -q '^path-adb' '$d/calls'"

fresh; rm "$d/bin/adb"; OPENCLAW_SSH=u@h run ''
assert "no Unity and no adb on the PATH: it stops" [ $code != 0 ]
assert "... and names the download" [ "${out/developer.android.com\/tools\/releases\/platform-tools/}" != "$out" ]

fresh; unity_adb 6000.6.11f1; export ADB=$d/bin/adb; OPENCLAW_SSH=u@h run ''; unset ADB
assert "ADB overrides the Editor's adb" called 'path-adb install'

fresh; run 'ubuntu@192.0.2.7\n'
assert "without OPENCLAW_SSH it asks for the target and succeeds" [ $code = 0 ]
assert "... and uses the answer" called 'ssh ubuntu@192.0.2.7 cat'

fresh; FAKE_DEVICES='' OPENCLAW_SSH=u@h run ''
assert "no headset: it stops" [ $code != 0 ]
assert "... naming USB debugging" [ "${out/USB debugging/}" != "$out" ]
fresh; FAKE_DEVICES='HEAD123\tunauthorized\n' OPENCLAW_SSH=u@h run ''
assert "an unauthorised headset: it stops" [ $code != 0 ]
assert "... naming Allow USB debugging" [ "${out/Allow USB debugging/}" != "$out" ]
fresh; FAKE_DEVICES='A\tdevice\nB\tdevice\n' OPENCLAW_SSH=u@h run ''
assert "two devices without ANDROID_SERIAL: it stops" [ $code != 0 ]
fresh; FAKE_SSH_FAIL=1 OPENCLAW_SSH=u@h run ''
assert "when ssh fails, it stops before it installs" bash -c "[ $code != 0 ] && ! grep -q 'install -r' '$d/calls'"
fresh; FAKE_IP='' OPENCLAW_SSH=u@h run ''
assert "no Wi-Fi address: it stops" [ $code != 0 ]
assert "... naming XRCLAW_SERVICE_HOST" [ "${out/XRCLAW_SERVICE_HOST/}" != "$out" ]
fresh; FAKE_IP='' XRCLAW_SERVICE_HOST=198.51.100.4 OPENCLAW_SSH=u@h run ''
assert "XRCLAW_SERVICE_HOST sets the address" bash -c "grep -q '198.51.100.4' '$d/calls.push.xrclaw.json'"
fresh; rm "$d/work/XRClaw-v0.5.0.apk"; OPENCLAW_SSH=u@h run ''
assert "no APK in the folder: it stops" [ $code != 0 ]
fresh; : > "$d/work/XRClaw-v0.4.0.apk"; OPENCLAW_SSH=u@h run ''
assert "two APKs and no argument: it stops" [ $code != 0 ]
fresh; : > "$d/work/XRClaw-v0.4.0.apk"; OPENCLAW_SSH=u@h run '' XRClaw-v0.4.0.apk
assert "an APK as argument is installed" called 'install -r -g XRClaw-v0.4.0.apk'
fresh; mv "$d/work/XRClaw-v0.5.0.apk" "$d/work/XRClaw-v0.5.0-rc1.apk"; OPENCLAW_SSH=u@h run ''
assert "a release candidate has the ID of its release" called 'shell mkdir -p /sdcard/Android/data/de.hawkiel.xrclaw.v0_5_0/files'
fresh; mv "$d/work/XRClaw-v0.5.0.apk" "$d/work/XRClaw-dev-v0.5.0-3-gabc.apk"; OPENCLAW_SSH=u@h run '' XRClaw-dev-v0.5.0-3-gabc.apk
assert "a dev build is refused" [ $code != 0 ]
fresh; XRCLAW_TLS_DIR="$d/missing-tls" OPENCLAW_SSH=u@h run ''
assert "missing local CA stops before install" bash -c "[ $code != 0 ] && ! grep -q 'install -r' '$d/calls'"
assert "... telling the user to start start-xr-claw-services.sh --wifi" [ "${out/start-xr-claw-services.sh --wifi/}" != "$out" ]
fresh; XRCLAW_HTTPS_PORT=19443 OPENCLAW_SSH=u@h run ''
assert "non-default XRCLAW_HTTPS_PORT is written to xrclaw.json" bash -c "grep -q '\"httpsPort\": 19443' '$d/calls.push.xrclaw.json'"
assert "... and checked on that port" called 'https://192.0.2.55:19443/openclaw/v1/models'
fresh; FAKE_CURL_CODE=000 OPENCLAW_SSH=u@h run ''
assert "unreachable HTTPS warns without aborting install" bash -c '[ "$1" = 0 ] && grep -qi "WARNING" <<<"$2"' _ "$code" "$out"

fresh
printf '%s\n' "-----BEGIN CERTIFICATE-----" "FAKEINTERMEDIATE" "-----END CERTIFICATE-----" > "$d/tls/caddy/pki/authorities/local/intermediate.crt"
cat "$d/tls/caddy/pki/authorities/local/root.crt" "$d/tls/caddy/pki/authorities/local/intermediate.crt" > "$d/expected-bundle.crt"
OPENCLAW_SSH=u@h run ''
assert "when intermediate.crt is present, install succeeds" [ $code = 0 ]
assert "... and xrclaw-ca.crt bundles root.crt + intermediate.crt" cmp -s "$d/expected-bundle.crt" "$d/calls.push.xrclaw-ca.crt"

# --wait (#412), as the XR Claw Installer runs it: only the next missing step, going on by itself. states: what adb and USB show, one
# line per look, the last one stays: none (nothing), usb (on USB, no developer mode), unauthorized, offline, device.
states() {
    printf '%s\n' "$@" > "$d/calls.states"
    stub adb 'echo "path-adb $*" >> "$CALLS"; case $1 in
    devices) now=$(head -n 1 "$CALLS.states"); [ "$(wc -l < "$CALLS.states")" -le 1 ] || sed -i "" 1d "$CALLS.states"; echo "$now" > "$CALLS.now"
        printf "List of devices attached\n"; case $now in device | unauthorized | offline) printf "HEAD123\t%s\n" "$now" ;; esac ;;
    esac' "$d/bin"
    stub ioreg 'case $(cat "$CALLS.now") in none) echo "\"idVendor\" = 1452" ;; *) echo "    \"idVendor\" = 10291" ;; esac' "$d/bin"
    # A wait that never ends is stopped after 50 looks.
    stub sleep 'echo "$*" >> "$CALLS.sleeps"; [ "$(wc -l < "$CALLS.sleeps")" -lt 50 ] || kill $PPID' "$d/bin"
}
count() { grep -c -- "$1" <<< "$out"; }
connect="Connect the headset" developer="Turn on developer mode" allow="Allow USB debugging" link=https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/

fresh; states none none usb usb unauthorized offline device; OPENCLAW_SSH=u@h run '' --wait
assert "--wait: it goes on by itself once the headset is ready" bash -c "[ $code = 0 ] && grep -q 'path-adb install' '$d/calls'"
assert "... each missing step is shown once" [ "$(count "$connect") $(count "$developer") $(count "$allow")" = "1 1 1" ]
assert "... in the order they are missing" [ "$(grep -oE "$connect|$developer|$allow" <<< "$out" | tr '\n' '|')" = "$connect|$developer|$allow|" ]
assert "... developer mode and USB debugging with a link" [ "$(count "$link")" = 2 ]
fresh; states none usb device; XRCLAW_STEP=9 OPENCLAW_SSH=u@h run '' --wait
assert "--wait in the installer's step: a step line for each wait, then the parts" [ "$(grep '^@@ ' <<< "$out" | tr '\n' '|')" = "@@ step 9 waiting $connect to this Mac with a USB-C cable and switch it on.|@@ step 9 waiting $developer for the headset: $link|@@ step 9 part Install the app|@@ step 9 part Token and settings for this Mac|" ]
fresh; states device; OPENCLAW_SSH=u@h run '' --wait
assert "... without XRCLAW_STEP, no step lines" bash -c "! grep -q '^@@ ' <<< \"\$1\"" _ "$out"
fresh; states unauthorized device; OPENCLAW_SSH=u@h run '' --wait
assert "--wait: a headset with developer mode on is asked only to allow USB debugging" [ "$(count "$connect") $(count "$developer") $(count "$allow")" = "0 0 1" ]
fresh; states device; OPENCLAW_SSH=u@h run '' --wait
assert "--wait: a ready headset shows no step" [ "$code $(count "$connect") $(count "$developer") $(count "$allow")" = "0 0 0 0" ]
fresh; states none; OPENCLAW_SSH=u@h run 's\n' --wait
assert "--wait: s and Return skip the step, with exit code 3" [ $code = 3 ]
assert "... nothing is installed" bash -c "! grep -qE 'install -r|^ssh' '$d/calls'"
assert "... it says how to run it later" [ "${out/install-xr-claw-headset.sh --wait/}" != "$out" ]
fresh; states none none device; OPENCLAW_SSH=u@h run '' --wait
assert "--wait: at the end of its input it looks for the headset every 2 seconds" [ "$(sort -u "$d/calls.sleeps")" = 2 ]
fresh; states none none device; OPENCLAW_SSH=u@h run 'r\n' --wait
assert "--wait: another line (Retry) looks again at once and says again what is missing" [ "$(count "$connect") $(wc -l < "$d/calls.sleeps" | tr -d ' ')" = "2 1" ]

# Machine-wide installed copy resolves shared config/OpenClawSsh.txt and data/tls/ for a second macOS account (#437).
fresh
sys=$d/sys home2=$d/home2
mkdir -p "$sys/server/tools" "$sys/config" "$sys/data/tls/caddy/pki/authorities/local" "$home2"
cp "$repo/tools/install-xr-claw-headset.sh" "$sys/server/"
cp "$repo/tools/xrclaw-paths.sh" "$sys/server/tools/"
: > "$sys/server/XRClaw-v0.5.0.apk"
printf '%s\n' "-----BEGIN CERTIFICATE-----" "SHAREDCA" "-----END CERTIFICATE-----" > "$sys/data/tls/caddy/pki/authorities/local/root.crt"
echo "ubuntu@192.0.2.99" > "$sys/config/OpenClawSsh.txt"
printf '%s\n' v0.5.0 "$(cd "$sys/server" && pwd -P)" "/Applications/XR Claw.app" > "$sys/install"
out=$(cd "$sys/server" && HOME="$home2" XRCLAW_SYSTEM_DIR="$sys" PATH="$d/bin:/usr/bin:/bin" CALLS="$d/calls" UNITY_EDITORS_DIR="$d/editors" bash "$sys/server/install-xr-claw-headset.sh" 2>&1); code=$?
assert "installed copy resolves shared CA and OpenClawSsh.txt from machine-wide root" [ $code = 0 ]
assert "... pushes shared CA" cmp -s "$sys/data/tls/caddy/pki/authorities/local/root.crt" "$d/calls.push.xrclaw-ca.crt"
assert "... fetches token from shared OpenClawSsh.txt target" called 'ssh ubuntu@192.0.2.99 cat .openclaw/openclaw.json'

echo "$pass passed, $fail failed"
[ $fail = 0 ]
