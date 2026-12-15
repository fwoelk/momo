#!/usr/bin/env bash
# Runs tools/deploy-headset.sh --wifi against a fake adb (ADB), without a headset, a build or the network.
#   tools/test/deploy-headset-wifi-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
: > "$fake/apk"

# Logs every call to $FAKE_LOG; copies a pushed xrclaw.json to $FAKE_LOG.json; answers the port checks like check-wifi-test.sh.
cat > "$fake/adb" <<'SH'
#!/usr/bin/env bash
echo "$*" >> "$FAKE_LOG"
case "$*" in
    devices) printf 'List of devices attached\nSER1\tdevice\n' ;;
    *getprop*) echo Quest ;;
    "push "*xrclaw.json*) cp "$2" "$FAKE_LOG.json" ;;
    *"nc -w"*) p=$(sed -E 's/.* nc -w 4 [^ ]+ ([0-9]+).*/\1/' <<<"$*"); v=FAKE_PORT_$p
        echo "${!v-HTTP/1.1 200 OK}" ;;
esac
SH
chmod +x "$fake/adb"
# The APK the deploy always gets is empty; its package id comes from the stub.
printf '#!/bin/sh\necho de.hawkiel.xrclaw.dev\n' > "$fake/aapt2"; chmod +x "$fake/aapt2"

# deploy <args>: the script (or $DEPLOY) against the fake adb, stderr merged into the output.
deploy() { env FAKE_LOG="$fake/log" OPENCLAW_GATEWAY_TOKEN=secret ADB="$fake/adb" AAPT2="$fake/aapt2" "${DEPLOY:-$repo/tools/deploy-headset.sh}" --apk "$fake/apk" --no-launch "$@" 2>&1; }

pass=0 fail=0
# check <name> <expected exit> <expected output regex> <deploy args> [VAR=value ...]
check() {
    local name=$1 code=$2 re=$3 args=$4; shift 4
    : > "$fake/log"; rm -f "$fake/log.json"
    local out; out=$(export "$@"; deploy $args); local got=$?
    if [[ $got =~ ^$code$ ]] && grep -Eq -- "$re" <<<"$out"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name (exit $got)"; echo "$out" | sed 's/^/    /'; fi
}
# assert <name> <command...>: the command succeeds
assert() { local name=$1; shift; if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi; }

check "all four ports answer" 0 ":18789 answers 200" "--wifi 192.168.1.20" FAKE_X=1
assert "serviceHost is pushed" grep -q '"serviceHost": "192.168.1.20"' "$fake/log.json"
assert "no adb reverse" test -z "$(grep reverse "$fake/log")"
assert "the token stays off the command lines" test -z "$(grep secret "$fake/log")"
wifi_output() { deploy --wifi 192.168.1.20; }
no_cable_hint() { ! wifi_output | grep -q 'cable mapping'; }
assert "no cable mapping hint in Wi-Fi mode" no_cable_hint
check "failed port points to check-wifi.sh" 1 "tools/check-wifi.sh --host 192.168.1.20" "--wifi 192.168.1.20" "FAKE_PORT_8100=nc: connect: Connection refused"
check "rejected token" 1 ":8090  401: the token is rejected" "--wifi 192.168.1.20" "FAKE_PORT_8090=HTTP/1.1 401 Unauthorized"
check "OpenClaw Server not 200" 1 "OpenClaw Server answers 404" "--wifi 192.168.1.20" "FAKE_PORT_18789=HTTP/1.1 404 Not Found"
check "whisper takes no token" 0 ":8080  answers 401" "--wifi 192.168.1.20" "FAKE_PORT_8080=HTTP/1.1 401 Unauthorized"
for bad in 192.168.1 192.168.1.256 192.168.1.20.5 localhost 192.168.1.20:8080 ""; do
    : > "$fake/log"
    out=$(deploy --wifi "$bad"); got=$?
    rejected() { [ $got = 2 ] && [ ! -s "$fake/log" ] && grep -q "needs an IPv4 address" <<<"$out"; }
    assert "invalid address '$bad' is rejected before adb is called" rejected
done
# A copy of the script in a scratch repo, so that the tests can put their own UserSettings/xrclaw.json next to it.
scratch="$fake/repo"; mkdir -p "$scratch/tools" "$scratch/Assets/Scripts/Editor" "$scratch/UserSettings" "$scratch/ProjectSettings"
cp "$repo/tools/deploy-headset.sh" "$repo/tools/unity-env.sh" "$scratch/tools/"; cp "$repo/ProjectSettings/ProjectVersion.txt" "$scratch/ProjectSettings/"; cp "$repo/Assets/Scripts/Editor/HeadsetBuild.cs" "$scratch/Assets/Scripts/Editor/"
scratch_deploy() { DEPLOY="$scratch/tools/deploy-headset.sh" deploy "$@"; }
: > "$fake/log"; rm -f "$fake/log.json"
echo '{"logLevel": "Debug"}' > "$scratch/UserSettings/xrclaw.json"
scratch_deploy --wifi 192.168.1.20 > /dev/null
assert "the other keys of xrclaw.json are kept" grep -q '"logLevel": "Debug"' "$fake/log.json"
assert "serviceHost is added to them" grep -q '"serviceHost": "192.168.1.20"' "$fake/log.json"
assert "UserSettings/xrclaw.json itself is untouched" test "$(cat "$scratch/UserSettings/xrclaw.json")" = '{"logLevel": "Debug"}'
: > "$fake/log"; rm -f "$fake/log.json"
out=$(scratch_deploy --wifi 192.168.1.20 --skip); got=$?
skipped() { [ $got = 0 ] && grep -q 'skipped checks' <<<"$out" && ! grep -q 'nc -w' "$fake/log" && grep -q '"serviceHost"' "$fake/log.json" && ! grep -q reverse "$fake/log"; }
assert "--skip with --wifi skips the checks, still pushes serviceHost and maps no ports" skipped
echo '{bad' > "$scratch/UserSettings/xrclaw.json"; : > "$fake/log"; rm -f "$fake/log.json"
out=$(scratch_deploy --wifi 192.168.1.20); got=$?
invalid() { [ $got = 1 ] && grep -q 'xrclaw.json is not a JSON object' <<<"$out" && [ ! -e "$fake/log.json" ]; }
assert "an invalid xrclaw.json stops the Wi-Fi deploy without pushing it" invalid
echo '[1]' > "$scratch/UserSettings/xrclaw.json"; : > "$fake/log"; rm -f "$fake/log.json"
out=$(scratch_deploy --wifi 192.168.1.20); got=$?
assert "a valid JSON that is not an object stops it too" invalid
help_lists_wifi() { local h; h=$("$repo/tools/deploy-headset.sh" --help); grep -q -- '--wifi \[<ip>\]' <<<"$h" && grep -q ANDROID_SERIAL <<<"$h" && ! grep -qv '^#' <<<"$h"; }
assert "--help lists --wifi, reaches the end of the header and prints only comment lines" help_lists_wifi
# --wifi without an address takes the one of the laptop's Wi-Fi interface (fake networksetup and ipconfig).
mkdir "$fake/bin"
printf '#!/bin/sh\nprintf "Hardware Port: Wi-Fi\\nDevice: en9\\n"\n' > "$fake/bin/networksetup"
printf '#!/bin/sh\n[ "$FAKE_IP" ] && echo "$FAKE_IP"\n' > "$fake/bin/ipconfig"
chmod +x "$fake/bin/"*
check "--wifi without an address reads the Wi-Fi interface's" 0 "XR Claw Server address 10.1.2.3" "--wifi --skip" PATH="$fake/bin:$PATH" FAKE_IP=10.1.2.3
assert "the detected address is pushed as serviceHost" grep -q '"serviceHost": "10.1.2.3"' "$fake/log.json"
check "--wifi without an address and without Wi-Fi stops" 2 "pass --wifi <xr-claw-server-ip>" "--wifi" PATH="$fake/bin:$PATH" FAKE_IP=
# The exit code of cable mode depends on the services of the machine that runs this (curl on 127.0.0.1).
check "cable mode" "[01]" "== adb reverse" "" FAKE_X=1
assert "cable mode calls adb reverse" grep -q '^reverse tcp:8080' "$fake/log"
echo "$pass passed, $fail failed"
[ $fail = 0 ]
