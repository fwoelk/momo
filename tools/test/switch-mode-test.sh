#!/usr/bin/env bash
# Runs tools/switch-mode.sh (#456) in a package folder against a stub xr-claw-autostart.sh, adb, curl, networksetup and ipconfig,
# without a headset: the order of its steps, what it writes to the headset, and that a failure leaves both sides in the old mode.
#   tools/test/switch-mode-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(cd "$(mktemp -d)" && pwd -P)
trap 'rm -rf "${scratch:?}"' EXIT
unset ADB ANDROID_SERIAL UNITY_EDITOR_DIR XRCLAW_SYSTEM_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_TLS_DIR XRCLAW_HTTPS_PORT XRCLAW_ADMIN_DIALOG

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

stub() { printf '#!/usr/bin/env bash\n%s\n' "$2" > "$d/bin/$1"; chmod +x "$d/bin/$1"; }
# fresh <mode>: a package folder whose job runs in <mode> (wifi | cable), a headset with the XR Claw apps of FAKE_PACKAGES
# (default: a release and dev) in headset/, a token and a local CA.
fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX")
    pkg=$d/pkg
    mkdir -p "$pkg/tools" "$pkg/UserSettings" "$d/bin" "$d/headset" "$d/home/.xrclaw/tls/caddy/pki/authorities/local"
    cp "$repo/tools/switch-mode.sh" "$repo/tools/adb.sh" "$repo/tools/unity-env.sh" "$repo/tools/xrclaw-paths.sh" "$pkg/tools/"
    echo secret-token > "$pkg/UserSettings/OpenClawToken.txt"
    echo FAKECA > "$d/home/.xrclaw/tls/caddy/pki/authorities/local/root.crt"
    echo "$1" > "$d/mode"
    : > "$d/calls"
    # The job: enable records its arguments and sets the mode; status names it.
    cat > "$pkg/xr-claw-autostart.sh" <<'SH'
#!/usr/bin/env bash
echo "autostart $* admin=${XRCLAW_ADMIN_DIALOG:-}" >> "$CASE/calls"
case "$1" in
    enable) [ ! -e "$CASE/enable_fails" ] || exit 1
        case " $* " in *" --wifi "*) echo wifi > "$CASE/mode" ;; *" --cable "*) echo cable > "$CASE/mode" ;; esac ;;
    status) if [ "$(cat "$CASE/mode")" = wifi ]; then echo "Mode: Wi-Fi"; else echo "Mode: cable"; fi ;;
esac
SH
    chmod +x "$pkg/xr-claw-autostart.sh"
    # adb: the headset's files live under headset/; FAKE_PUSH_FAIL names a remote path whose push fails.
    stub adb 'echo "adb $*" >> "$CASE/calls"
case "$1 ${2:-} ${3:-}" in
    devices*) printf "List of devices attached\n%b" "${FAKE_DEVICES-HEAD123\tdevice\n}" ;;
    "shell pm list") for p in ${FAKE_PACKAGES-de.hawkiel.xrclaw.v0_6_0 de.hawkiel.xrclaw.dev}; do echo "package:$p"; done ;;
    pull*) [ -f "$CASE/headset$2" ] && cp "$CASE/headset$2" "$3" ;;
    push*) [ "$3" != "${FAKE_PUSH_FAIL:-}" ] || exit 1; mkdir -p "$CASE/headset$(dirname "$3")"; cp "$2" "$CASE/headset$3" ;;
    "shell rm -f") rm -f "$CASE/headset$4" ;;
esac'
    stub curl 'echo "curl $*" >> "$CASE/calls"; [ ! -e "$CASE/https_down" ]'
    stub networksetup 'printf "Hardware Port: Wi-Fi\nDevice: en7\n"'
    stub ipconfig 'case "$2" in en7) echo "${FAKE_IP-192.0.2.55}" ;; esac'
}
# data <app>: its data folder on the headset; put <app> <name> <content>: a file there.
data() { echo "$d/headset/sdcard/Android/data/$1/files"; }
put() { mkdir -p "$(data "$1")"; printf '%s\n' "$3" > "$(data "$1")/$2"; }
run() { out=$(CASE="$d" ADB="$d/bin/adb" HOME="$d/home" PATH="$d/bin:/usr/bin:/bin" XRCLAW_SWITCH_WAIT=2 "$pkg/tools/switch-mode.sh" "$@" 2>&1); code=$?; }
json() { python3 -I -c 'import json,sys; print(json.dumps(json.load(open(sys.argv[1])), sort_keys=True))' "$1"; }
called() { grep -q -- "$1" "$d/calls"; }
# line_of <pattern>: the line number of its first call.
line_of() { grep -n -- "$1" "$d/calls" | head -1 | cut -d: -f1; }
last_line() { [ "$(tail -1 <<< "$out")" = "$1" ]; }

# To Wi-Fi mode: the XR Claw Server first, then every XR Claw app gets the address, the token and the CA.
fresh cable; put de.hawkiel.xrclaw.v0_6_0 xrclaw.json '{"tts": {"voice": "af_heart"}, "speaker": {"match": 0.5}}'
run wifi
assert "to Wi-Fi: it succeeds and says ok" bash -c "[ $code = 0 ] && [ \"\$(tail -1 <<< \"\$1\")\" = ok ]" _ "$out"
assert "... enables the job in Wi-Fi mode, keeping its voiceprints" called '^autostart enable --keep --wifi'
assert "... waits for HTTPS after that" bash -c "[ \$(grep -n 'curl .*https://127.0.0.1:18443' '$d/calls' | head -1 | cut -d: -f1) -gt \$(grep -n 'autostart enable' '$d/calls' | head -1 | cut -d: -f1) ]"
assert "... sets the address in xrclaw.json and keeps the user's settings" [ "$(json "$(data de.hawkiel.xrclaw.v0_6_0)/xrclaw.json")" = '{"serviceHost": "192.0.2.55", "speaker": {"match": 0.5}, "tts": {"voice": "af_heart"}}' ]
assert "... writes one for an app that had none" [ "$(json "$(data de.hawkiel.xrclaw.dev)/xrclaw.json")" = '{"serviceHost": "192.0.2.55"}' ]
assert "... pushes the token to every app" bash -c "[ \"\$(cat '$(data de.hawkiel.xrclaw.v0_6_0)/OpenClawToken.txt')\" = secret-token ] && [ -s '$(data de.hawkiel.xrclaw.dev)/OpenClawToken.txt' ]"
assert "... and the CA" bash -c "[ \"\$(cat '$(data de.hawkiel.xrclaw.dev)/xrclaw-ca.crt')\" = FAKECA ]"
assert "... stops every app, so it reads the new mode at its next start" bash -c "grep -q 'adb shell am force-stop de.hawkiel.xrclaw.v0_6_0' '$d/calls' && grep -q 'adb shell am force-stop de.hawkiel.xrclaw.dev' '$d/calls'"
assert "... never prints the token or puts it on a command line" bash -c "! grep -q secret-token '$d/calls' && ! grep -q secret-token <<< \"\$1\"" _ "$out"

# To cable mode: the address goes, the cable carries the four ports.
fresh wifi; put de.hawkiel.xrclaw.v0_6_0 xrclaw.json '{"serviceHost": "192.0.2.55", "httpsPort": 28443, "tts": {"voice": "af_heart"}}'
run cable
assert "to cable: it succeeds and says ok" bash -c "[ $code = 0 ] && [ \"\$(tail -1 <<< \"\$1\")\" = ok ]" _ "$out"
assert "... enables the job in cable mode" called '^autostart enable --keep --cable'
assert "... needs no HTTPS" bash -c "! grep -q '^curl' '$d/calls'"
assert "... removes the address and the port from xrclaw.json and keeps the rest" [ "$(json "$(data de.hawkiel.xrclaw.v0_6_0)/xrclaw.json")" = '{"tts": {"voice": "af_heart"}}' ]
assert "... pushes no token and no CA" bash -c "! grep -qE 'push .*(OpenClawToken|xrclaw-ca)' '$d/calls'"
assert "... maps the four ports through the cable" bash -c "for p in 8080 8090 8100 18789; do grep -q \"adb reverse tcp:\$p tcp:\$p\" '$d/calls' || exit 1; done"
assert "... and stops every app" called 'adb shell am force-stop de.hawkiel.xrclaw.dev'
fresh wifi; run cable
assert "an app with no xrclaw.json in cable mode gets none" [ ! -e "$(data de.hawkiel.xrclaw.dev)/xrclaw.json" ]

# Checks before anything changes.
unchanged() { [ $code = 1 ] && ! called '^autostart enable' && ! called 'adb push' && ! called 'adb reverse'; }
fresh cable; FAKE_DEVICES='' run wifi
assert "no headset: refused, nothing changed" unchanged
assert "... it says to plug it in" bash -c "grep -q '^failed: Headset: .*plug' <<< \"\$(tail -1 <<< \"\$1\")\"" _ "$out"
fresh cable; FAKE_DEVICES='HEAD123\tunauthorized\n' run wifi
assert "a headset that does not allow USB debugging: refused, nothing changed" unchanged
fresh cable; FAKE_DEVICES='A\tdevice\nB\tdevice\n' run wifi
assert "two headsets: refused, nothing changed" unchanged
fresh cable; FAKE_IP='' run wifi
assert "no Wi-Fi address: refused, nothing changed" unchanged
assert "... it says to join the headset's Wi-Fi" bash -c "grep -q \"^failed: Wi-Fi address: Connect this Mac to the headset's Wi-Fi first\" <<< \"\$(tail -1 <<< \"\$1\")\"" _ "$out"
fresh wifi; FAKE_IP='' run cable
assert "cable mode needs no Wi-Fi address" [ $code = 0 ]

# Failures: the XR Claw Server and the headset end in the old mode together.
fresh cable; touch "$d/enable_fails"; run wifi
assert "enable fails (e.g. the password dialog cancelled): failed, the headset untouched" bash -c "[ $code = 1 ] && ! grep -q 'adb push' '$d/calls' && [ \$(grep -c '^autostart enable' '$d/calls') = 1 ]"
assert "... naming the step" bash -c "grep -q '^failed: XR Claw Server: ' <<< \"\$(tail -1 <<< \"\$1\")\"" _ "$out"
fresh cable; touch "$d/https_down"; run wifi
assert "HTTPS does not answer: the job goes back to cable mode" bash -c "[ $code = 1 ] && grep -q '^autostart enable --keep --cable' '$d/calls' && [ \"\$(cat '$d/mode')\" = cable ]"
assert "... the headset untouched" bash -c "! grep -q 'adb push' '$d/calls'"
assert "... naming the step" bash -c "grep -q '^failed: XR Claw Server: .*HTTPS' <<< \"\$(tail -1 <<< \"\$1\")\"" _ "$out"
fresh cable; put de.hawkiel.xrclaw.v0_6_0 xrclaw.json '{"tts": {"voice": "af_heart"}}'
FAKE_PUSH_FAIL=/sdcard/Android/data/de.hawkiel.xrclaw.dev/files/xrclaw.json run wifi
assert "a push fails (the cable pulled): the job goes back to cable mode" bash -c "[ $code = 1 ] && [ \"\$(cat '$d/mode')\" = cable ]"
assert "... the apps done already get their xrclaw.json back" [ "$(json "$(data de.hawkiel.xrclaw.v0_6_0)/xrclaw.json")" = '{"tts": {"voice": "af_heart"}}' ]
assert "... naming the step" bash -c "grep -q '^failed: XR Claw clients: ' <<< \"\$(tail -1 <<< \"\$1\")\"" _ "$out"
fresh wifi; put de.hawkiel.xrclaw.dev xrclaw.json '{"serviceHost": "192.0.2.55"}'; put de.hawkiel.xrclaw.v0_6_0 xrclaw.json '{"serviceHost": "192.0.2.55"}'
FAKE_PACKAGES='de.hawkiel.xrclaw.dev de.hawkiel.xrclaw.v0_6_0' FAKE_PUSH_FAIL=/sdcard/Android/data/de.hawkiel.xrclaw.v0_6_0/files/xrclaw.json run cable
assert "the same to cable mode: back to Wi-Fi mode, the address back" bash -c "[ $code = 1 ] && [ \"\$(cat '$d/mode')\" = wifi ] && grep -q 192.0.2.55 '$(data de.hawkiel.xrclaw.dev)/xrclaw.json'"
fresh cable; FAKE_PUSH_FAIL=/sdcard/Android/data/de.hawkiel.xrclaw.dev/files/OpenClawToken.txt run wifi
assert "an app that had no xrclaw.json has none again" [ ! -e "$(data de.hawkiel.xrclaw.dev)/xrclaw.json" ]
fresh cable; put de.hawkiel.xrclaw.dev xrclaw.json '{"tts": '; run wifi
assert "an xrclaw.json that is not valid JSON: failed, the job goes back to cable mode" bash -c "[ $code = 1 ] && [ \"\$(cat '$d/mode')\" = cable ]"
assert "... the file as it was" [ "$(cat "$(data de.hawkiel.xrclaw.dev)/xrclaw.json")" = '{"tts": ' ]
assert "... naming the app" last_line "failed: XR Claw clients: xrclaw.json of de.hawkiel.xrclaw.dev is not valid."

fresh cable; echo FAKEINT > "$d/home/.xrclaw/tls/caddy/pki/authorities/local/intermediate.crt"; XRCLAW_HTTPS_PORT=28443 run wifi
assert "the CA goes with Caddy's intermediate, as install-xr-claw-headset.sh pushes it" [ "$(cat "$(data de.hawkiel.xrclaw.dev)/xrclaw-ca.crt")" = "$(printf 'FAKECA\nFAKEINT')" ]
assert "a port that is not the default goes into xrclaw.json" [ "$(json "$(data de.hawkiel.xrclaw.dev)/xrclaw.json")" = '{"httpsPort": 28443, "serviceHost": "192.0.2.55"}' ]
assert "... and is the one waited for" called 'curl .*https://127.0.0.1:28443'

fresh cable; rm "$d/home/.xrclaw/tls/caddy/pki/authorities/local/root.crt"; run wifi
assert "no local CA after the start: back to cable mode, the headset untouched" bash -c "[ $code = 1 ] && [ \"\$(cat '$d/mode')\" = cable ] && ! grep -q 'adb push' '$d/calls'"

fresh cable; touch "$d/https_down"
cat >> "$pkg/xr-claw-autostart.sh" <<'SH'
[ "$1 $3" != "enable --cable" ] || exit 1
SH
run wifi
assert "a switch back that fails too says so" bash -c "[ $code = 1 ] && grep -q 'could not switch back to cable mode' <<< \"\$(tail -1 <<< \"\$1\")\"" _ "$out"
fresh cable; touch "$d/https_down"; run wifi
assert "a switch back to cable mode maps the ports again" bash -c "[ \$(grep -c 'adb reverse tcp:' '$d/calls') = 4 ]"
fresh cable; FAKE_PACKAGES='de.hawkiel.xrclaw de.hawkiel.xrclaw.v0_6_0 de.hawkiel.xrclaw.dev de.hawkiel.xrclawextra' run wifi
assert "only the XR Claw clients of a release and dev, as Uninstall from Headset lists them" bash -c "[ $code = 0 ] && [ \$(grep -c 'am force-stop' '$d/calls') = 2 ] && ! grep -qE 'force-stop de.hawkiel.xrclaw(extra)?$' '$d/calls'"

# reverse: what the XR Claw Tray runs when the headset appears in cable mode.
fresh cable; run reverse
assert "reverse maps the four ports and changes nothing else" bash -c "[ $code = 0 ] && [ \$(grep -c 'adb reverse tcp:' '$d/calls') = 4 ] && ! grep -qE '^autostart|push|force-stop' '$d/calls'"

echo "$pass passed, $fail failed"
[ $fail = 0 ]
