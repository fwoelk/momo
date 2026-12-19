#!/usr/bin/env bash
# Runs tools/deploy-headset.sh --wifi against a fake adb (ADB), without a headset, a build or the network.
#   tools/test/deploy-headset-wifi-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
: > "$fake/apk"

# Logs every call to $FAKE_LOG; copies pushed xrclaw.json and xrclaw-ca.crt; answers headset nc checks.
cat > "$fake/adb" <<'SH'
#!/usr/bin/env bash
echo "$*" >> "$FAKE_LOG"
case "$*" in
    devices) printf 'List of devices attached\nSER1\tdevice\n' ;;
    *getprop*) echo Quest ;;
    "push "*xrclaw.json*) cp "$2" "$FAKE_LOG.json" ;;
    "push "*xrclaw-ca.crt*) cp "$2" "$FAKE_LOG.ca" ;;
    *"nc -w 4 -q 1"*)
        if [ -n "${FAKE_NC_FAIL:-}" ]; then
            echo "${FAKE_NC_MSG:-nc: connect: Connection refused}"
            exit 1
        fi
        exit 0 ;;
    *"nc -w"*) p=$(sed -E 's/.* nc -w 4 [^ ]+ ([0-9]+).*/\1/' <<<"$*"); v=FAKE_PORT_$p
        echo "${!v-HTTP/1.1 200 OK}" ;;
esac
SH
chmod +x "$fake/adb"
# Fake curl for Wi-Fi HTTPS checks; logs args and returns status codes per path/auth.
mkdir -p "$fake/curlbin"
cat > "$fake/curlbin/curl" <<'SH'
#!/usr/bin/env bash
echo "curl $*" >> "$FAKE_LOG"
url=""
has_auth=0
has_cacert=0
while [ $# -gt 0 ]; do
    case "$1" in
        --cacert) has_cacert=1; shift ;;
        -H)
            if [[ "${2:-}" == @* ]]; then has_auth=1; fi
            shift ;;
        -o|-m|-w) shift ;;
        http://*|https://*) url=$1 ;;
    esac
    shift
done
if [ -n "${FAKE_CURL_TLS_FAIL:-}" ] && [[ "$url" == https://* ]]; then
    echo "curl: (60) SSL certificate problem: unable to get local issuer certificate" >&2
    printf '000'
    exit 60
fi
case "$url" in
    https://*/openclaw/v1/models) printf '%s' "${FAKE_OPENCLAW_CODE:-200}" ;;
    https://*/whisper/)
        if [ $has_auth = 1 ]; then printf '%s' "${FAKE_WHISPER_AUTH_CODE:-200}"
        else printf '%s' "${FAKE_WHISPER_NOAUTH_CODE:-401}"; fi ;;
    https://*/voice/) printf '%s' "${FAKE_VOICE_CODE:-404}" ;;
    https://*/tts/) printf '%s' "${FAKE_TTS_CODE:-501}" ;;
    http://127.0.0.1:*) printf '200' ;;
    *) printf '200' ;;
esac
SH
chmod +x "$fake/curlbin/curl"
# Fake local CA certificate in the Caddy PKI path under $fake/tls.
mkdir -p "$fake/tls/caddy/pki/authorities/local"
printf '%s\n' "-----BEGIN CERTIFICATE-----" "FAKECA" "-----END CERTIFICATE-----" > "$fake/tls/caddy/pki/authorities/local/root.crt"
# The APK the deploy always gets is empty; its package id comes from the stub.
printf '#!/bin/sh\necho de.hawkiel.xrclaw.dev\n' > "$fake/aapt2"; chmod +x "$fake/aapt2"

# deploy <args>: the script (or $DEPLOY) against the fake adb and curl, stderr merged into the output.
deploy() { env FAKE_LOG="$fake/log" OPENCLAW_GATEWAY_TOKEN=secret XRCLAW_TLS_DIR="${XRCLAW_TLS_DIR:-$fake/tls}" ADB="$fake/adb" AAPT2="$fake/aapt2" PATH="$fake/curlbin:$PATH" "${DEPLOY:-$repo/tools/deploy-headset.sh}" --apk "$fake/apk" --no-launch "$@" 2>&1; }

pass=0 fail=0
# check <name> <expected exit> <expected output regex> <deploy args> [VAR=value ...]
check() {
    local name=$1 code=$2 re=$3 args=$4; shift 4
    : > "$fake/log"; rm -f "$fake/log.json" "$fake/log.ca"
    local out; out=$(export "$@"; deploy $args); local got=$?
    if [[ $got =~ ^$code$ ]] && grep -Eq -- "$re" <<<"$out"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name (exit $got)"; echo "$out" | sed 's/^/    /'; fi
}
# assert <name> <command...>: the command succeeds
assert() { local name=$1; shift; if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi; }

check "all four HTTPS routes and headset TCP answer" 0 "/openclaw/v1/models.*200" "--wifi 192.168.1.20" FAKE_X=1
assert "serviceHost is pushed" grep -q '"serviceHost": "192.168.1.20"' "$fake/log.json"
assert "default httpsPort is omitted from xrclaw.json" bash -c '! grep -q "httpsPort" "$1"' _ "$fake/log.json"
assert "xrclaw-ca.crt is pushed to headset" test -s "$fake/log.ca"
assert "pushed CA matches local CA" cmp -s "$fake/tls/caddy/pki/authorities/local/root.crt" "$fake/log.ca"
assert "curl verifies with --cacert" grep -q -- '--cacert .*root.crt' "$fake/log"
# When Caddy's intermediate.crt sits beside root.crt, xrclaw-ca.crt bundles both (3-level chain for Unity CertificateHandler).
printf '%s\n' "-----BEGIN CERTIFICATE-----" "FAKEINTERMEDIATE" "-----END CERTIFICATE-----" > "$fake/tls/caddy/pki/authorities/local/intermediate.crt"
cat "$fake/tls/caddy/pki/authorities/local/root.crt" "$fake/tls/caddy/pki/authorities/local/intermediate.crt" > "$fake/expected-bundle.crt"
check "bundles root.crt and intermediate.crt when intermediate.crt is present" 0 "/openclaw/v1/models.*200" "--wifi 192.168.1.20" FAKE_X=1
assert "pushed CA bundle contains root.crt + intermediate.crt" cmp -s "$fake/expected-bundle.crt" "$fake/log.ca"
rm -f "$fake/tls/caddy/pki/authorities/local/intermediate.crt"
assert "headset TCP reachability checked with nc" grep -q 'nc -w 4 -q 1 192.168.1.20 18443 </dev/null' "$fake/log"
assert "no adb reverse" test -z "$(grep reverse "$fake/log")"
assert "the token stays off the command lines" test -z "$(grep secret "$fake/log")"
wifi_output() { deploy --wifi 192.168.1.20; }
no_cable_hint() { ! wifi_output | grep -q 'cable mapping'; }
assert "no cable mapping hint in Wi-Fi mode" no_cable_hint
check "missing local CA fails with actionable message" 1 "start-xr-claw-services.sh --wifi" "--wifi 192.168.1.20" XRCLAW_TLS_DIR="$fake/missing-tls"
check "custom XRCLAW_HTTPS_PORT writes httpsPort and checks that port" 0 "19443" "--wifi 192.168.1.20" XRCLAW_HTTPS_PORT=19443
assert "httpsPort is written to xrclaw.json" grep -q '"httpsPort": 19443' "$fake/log.json"
assert "nc checks custom port" grep -q 'nc -w 4 -q 1 192.168.1.20 19443 </dev/null' "$fake/log"
check "TLS verification failure fails clearly" 1 "TLS" "--wifi 192.168.1.20" FAKE_CURL_TLS_FAIL=1
check "failed headset TCP points to check-wifi.sh" 1 "tools/check-wifi.sh --host 192.168.1.20" "--wifi 192.168.1.20" FAKE_NC_FAIL=1
check "rejected token on /voice/" 1 "/voice/.*401" "--wifi 192.168.1.20" FAKE_VOICE_CODE=401
check "rejected token on /whisper/" 1 "/whisper/.*401" "--wifi 192.168.1.20" FAKE_WHISPER_AUTH_CODE=401
check "unauthenticated /whisper/ not rejected fails" 1 "whisper.*without token.*401" "--wifi 192.168.1.20" FAKE_WHISPER_NOAUTH_CODE=200
check "OpenClaw Server not 200" 1 "OpenClaw Server answers 404" "--wifi 192.168.1.20" FAKE_OPENCLAW_CODE=404
for bad in 192.168.1 192.168.1.256 192.168.1.20.5 localhost 192.168.1.20:8080 ""; do
    : > "$fake/log"
    out=$(deploy --wifi "$bad"); got=$?
    rejected() { [ $got = 2 ] && [ ! -s "$fake/log" ] && grep -q "needs an IPv4 address" <<<"$out"; }
    assert "invalid address '$bad' is rejected before adb is called" rejected
done
# A copy of the script in a scratch repo, so that the tests can put their own UserSettings/xrclaw.json next to it.
scratch="$fake/repo"; mkdir -p "$scratch/tools" "$scratch/Assets/Scripts/Editor" "$scratch/UserSettings" "$scratch/ProjectSettings"
cp "$repo/tools/deploy-headset.sh" "$repo/tools/unity-env.sh" "$repo/tools/xrclaw-paths.sh" "$scratch/tools/"; cp "$repo/ProjectSettings/ProjectVersion.txt" "$scratch/ProjectSettings/"; cp "$repo/Assets/Scripts/Editor/HeadsetBuild.cs" "$scratch/Assets/Scripts/Editor/"
scratch_deploy() { DEPLOY="$scratch/tools/deploy-headset.sh" deploy "$@"; }
: > "$fake/log"; rm -f "$fake/log.json"
echo '{"logLevel": "Debug"}' > "$scratch/UserSettings/xrclaw.json"
scratch_deploy --wifi 192.168.1.20 > /dev/null
assert "the other keys of xrclaw.json are kept" grep -q '"logLevel": "Debug"' "$fake/log.json"
assert "serviceHost is added to them" grep -q '"serviceHost": "192.168.1.20"' "$fake/log.json"
assert "UserSettings/xrclaw.json itself is untouched" test "$(cat "$scratch/UserSettings/xrclaw.json")" = '{"logLevel": "Debug"}'
: > "$fake/log"; rm -f "$fake/log.json" "$fake/log.ca"
out=$(scratch_deploy --wifi 192.168.1.20 --skip); got=$?
skipped() { [ $got = 0 ] && grep -q 'skipped checks' <<<"$out" && ! grep -q 'nc -w 4 -q 1' "$fake/log" && ! grep -q 'curl ' "$fake/log" && grep -q '"serviceHost"' "$fake/log.json" && test -s "$fake/log.ca" && ! grep -q reverse "$fake/log"; }
assert "--skip with --wifi skips the checks, still pushes serviceHost and xrclaw-ca.crt, and maps no ports" skipped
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
# Cable mode needs no CA and maps the four loopback ports with adb reverse.
check "cable mode" "[01]" "== adb reverse" "" XRCLAW_TLS_DIR="$fake/missing-tls"
assert "cable mode calls adb reverse" grep -q '^reverse tcp:8080' "$fake/log"
assert "cable mode does not push xrclaw-ca.crt" test ! -e "$fake/log.ca"
# Guard against Quest Toybox nc flags (-z and -q 0 are rejected on Quest OS).
assert "deploy-headset.sh avoids Quest-unsupported nc -z and nc -q 0" bash -c "! grep -Eq 'nc ([^\"'\'']*-z|[^\"'\'']*-q 0)' '$repo/tools/deploy-headset.sh'"
# Warn when OPENCLAW_GATEWAY_TOKEN overrides a different UserSettings/OpenClawToken.txt (without printing either token).
token_override_warns() {
    local r="$fake/override-repo" o
    mkdir -p "$r/tools" "$r/UserSettings" "$r/ProjectSettings" "$r/Assets/Scripts/Editor"
    cp "$repo/tools/deploy-headset.sh" "$repo/tools/unity-env.sh" "$repo/tools/xrclaw-paths.sh" "$r/tools/"
    cp "$repo/ProjectSettings/ProjectVersion.txt" "$r/ProjectSettings/"
    cp "$repo/Assets/Scripts/Editor/HeadsetBuild.cs" "$r/Assets/Scripts/Editor/"
    printf 'file-secret-tok\n' > "$r/UserSettings/OpenClawToken.txt"
    o=$(ADB="$fake/adb" FAKE_LOG="$fake/override.log" OPENCLAW_GATEWAY_TOKEN="env-secret-tok" XRCLAW_TLS_DIR="$fake/tls" "$r/tools/deploy-headset.sh" --no-build --no-install --wifi 192.168.1.20 --skip 2>&1) || true
    grep -q 'WARNING: OPENCLAW_GATEWAY_TOKEN.*overrides a different UserSettings/OpenClawToken.txt' <<<"$o" &&
        ! grep -q 'file-secret-tok' <<<"$o" && ! grep -q 'env-secret-tok' <<<"$o"
}
assert "OPENCLAW_GATEWAY_TOKEN overriding a different token file warns without leaking tokens" token_override_warns
# Machine-wide install fallback: when local UserSettings/OpenClawToken.txt and ~/.xrclaw/tls are absent, resolve from $XRCLAW_SYSTEM_DIR (#437).
machine_wide_fallback() {
    local r="$fake/mw-repo" sys="$fake/mw-sys" home2="$fake/mw-home2" o rc
    mkdir -p "$r/tools" "$r/ProjectSettings" "$r/Assets/Scripts/Editor" "$sys/config" "$sys/data/tls/caddy/pki/authorities/local" "$home2"
    cp "$repo/tools/deploy-headset.sh" "$repo/tools/unity-env.sh" "$repo/tools/xrclaw-paths.sh" "$r/tools/"
    cp "$repo/ProjectSettings/ProjectVersion.txt" "$r/ProjectSettings/"
    cp "$repo/Assets/Scripts/Editor/HeadsetBuild.cs" "$r/Assets/Scripts/Editor/"
    printf 'shared-deploy-tok\n' > "$sys/config/OpenClawToken.txt"
    printf '%s\n' "-----BEGIN CERTIFICATE-----" "SHAREDDEPLOYCA" "-----END CERTIFICATE-----" > "$sys/data/tls/caddy/pki/authorities/local/root.crt"
    printf 'v1.0.0\n%s/server\n/Applications/XR Claw.app\n' "$sys" > "$sys/install"
    rm -f "$fake/mw.log.ca" "$fake/mw.log.tok"
    o=$(env -u OPENCLAW_GATEWAY_TOKEN -u XRCLAW_TLS_DIR HOME="$home2" XRCLAW_SYSTEM_DIR="$sys" ADB="$fake/adb" FAKE_LOG="$fake/mw.log" "$r/tools/deploy-headset.sh" --no-build --no-install --wifi 192.168.1.20 --skip 2>&1); rc=$?
    [ "$rc" = 0 ] && cmp -s "$sys/data/tls/caddy/pki/authorities/local/root.crt" "$fake/mw.log.ca"
}
assert "deploy-headset.sh resolves shared token and local CA from machine-wide install when local dev files are absent" machine_wide_fallback
echo "$pass passed, $fail failed"
[ $fail = 0 ]
