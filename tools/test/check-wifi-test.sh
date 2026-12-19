#!/usr/bin/env bash
# Runs tools/check-wifi.sh against a fake adb, curl, ifconfig, networksetup and route (PATH), without a headset.
#   tools/test/check-wifi-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT

mkdir -p "$fake/tls/caddy/pki/authorities/local"
printf '%s\n' "-----BEGIN CERTIFICATE-----" "FAKECA" "-----END CERTIFICATE-----" > "$fake/tls/caddy/pki/authorities/local/root.crt"

cat > "$fake/adb" <<'SH'
#!/usr/bin/env bash
case "$*" in
    devices) printf 'List of devices attached\n%s\n' "${FAKE_DEVICES-SER1	device}" ;;
    *getprop*) echo Quest ;;
    *"addr show wlan0"*) [ -z "${FAKE_WLAN-x}" ] || echo "    inet ${FAKE_WLAN-192.168.1.50/24} brd 192.168.1.255 scope global wlan0" ;;
    *dumpsys*) ;;
    *ping*) [ "${FAKE_PING:-ok}" = ok ] ;;
    *xrclaw-ca.crt*) [ "${FAKE_HEADSET_CA:-present}" = present ] ;;
    *OpenClawToken.txt*) echo "headset-secret-token" ;;
    *"nc -w 4 -q 1"*)
        if [ -n "${FAKE_NC_ERR+x}" ]; then
            [ -n "$FAKE_NC_ERR" ] && echo "$FAKE_NC_ERR"
            exit 1
        fi
        exit 0 ;;
esac
SH
cat > "$fake/curl" <<'SH'
#!/usr/bin/env bash
url=""
has_auth=0
while [ $# -gt 0 ]; do
    case "$1" in
        --cacert|-o|-m|-w) shift ;;
        -H)
            if [[ "${2:-}" == @* ]]; then has_auth=1; fi
            shift ;;
        https://*) url=$1 ;;
    esac
    shift
done
if [ -n "${FAKE_CURL_TLS_FAIL:-}" ]; then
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
    *) printf '200' ;;
esac
SH
printf '#!/bin/sh\necho "Hardware Port: Wi-Fi"; echo "Device: en0"\n' > "$fake/networksetup"
printf '#!/bin/sh\necho "inet ${FAKE_LAPTOP:-192.168.1.20} netmask 0xffffff00 broadcast 192.168.1.255"\n' > "$fake/ifconfig"
printf '#!/bin/sh\necho "   interface: ${FAKE_ROUTE_IF:-en0}"\n' > "$fake/route"
chmod +x "$fake"/*

pass=0 fail=0
# check <name> <expected exit> <expected output regex> [VAR=value ...]
check() {
    local name=$1 code=$2 re=$3; shift 3
    local out; out=$(env XRCLAW_TLS_DIR="$fake/tls" OPENCLAW_GATEWAY_TOKEN=secret "$@" PATH="$fake:$PATH" ADB="$fake/adb" "$repo/tools/check-wifi.sh" ${ARGS:-} 2>&1); local got=$?
    if [ $got = "$code" ] && grep -Eq -- "$re" <<<"$out"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name (exit $got)"; echo "$out" | sed 's/^/    /'; fi
}

check "all pass" 0 "✓ :18443 /openclaw/v1/models answers 200" FAKE_X=1
check "no headset" 1 "no headset on adb" "FAKE_DEVICES="
check "not on Wi-Fi" 1 "headset is not on Wi-Fi" "FAKE_WLAN="
check "different subnets" 1 "not in the same subnet" FAKE_LAPTOP=10.0.0.5
check "missing local CA" 1 "CA: missing.*start-xr-claw-services.sh --wifi" XRCLAW_TLS_DIR="$fake/no-tls"
check "missing headset CA" 1 "xrclaw-ca.crt missing on headset" FAKE_HEADSET_CA=missing
check "refused hints --wifi" 1 "Connection refused.*--wifi" "FAKE_NC_ERR=nc: connect: Connection refused"
check "timeout with utun route" 1 "Timeout: VPN seems to hide.*route add -net 192.168.1.0/24 -interface en0" "FAKE_NC_ERR=" FAKE_ROUTE_IF=utun4
check "ping alone fails, HTTPS port answers" 1 "no answer from" "FAKE_PING=fail" FAKE_ROUTE_IF=utun4
check "unexpected nc error is no timeout" 1 "TCP check failed: garbage" "FAKE_NC_ERR=garbage"
ARGS="--host nonsense" check "bad --host" 2 "needs an IPv4 address" FAKE_X=1
check "timeout without utun" 1 "Timeout: the network may isolate" "FAKE_NC_ERR=" FAKE_ROUTE_IF=en0
check "TLS verification failure" 1 "TLS verification failed" FAKE_CURL_TLS_FAIL=1
check "OpenClaw Server without valid token" 1 "/openclaw/v1/models.*401" FAKE_OPENCLAW_CODE=401
check "unauthenticated /whisper/ not rejected" 1 "whisper.*without token.*401" FAKE_WHISPER_NOAUTH_CODE=200
check "custom XRCLAW_HTTPS_PORT" 0 "✓ :19443 /openclaw/v1/models answers 200" XRCLAW_HTTPS_PORT=19443
ARGS="--host 192.168.1.77" check "--host override" 0 "laptop 192.168.1.77 in" FAKE_X=1
if ! grep -Eq 'nc ([^"'\'']*-z|[^"'\'']*-q 0)' "$repo/tools/check-wifi.sh"; then
  pass=$((pass + 1))
  echo "ok   check-wifi.sh avoids Quest-unsupported nc -z and nc -q 0"
else
  fail=$((fail + 1))
  echo "FAIL: check-wifi.sh avoids Quest-unsupported nc -z and nc -q 0"
fi
# Machine-wide install fallback: resolves shared local CA and token from $XRCLAW_SYSTEM_DIR when local dev files are absent (#437).
mw_sys="$fake/mw-sys"
mw_home="$fake/mw-home"
mw_repo="$fake/mw-repo"
mkdir -p "$mw_sys/config" "$mw_sys/data/tls/caddy/pki/authorities/local" "$mw_home" "$mw_repo/tools" "$mw_repo/Assets/Scripts/Editor"
cp "$repo/tools/check-wifi.sh" "$repo/tools/unity-env.sh" "$repo/tools/xrclaw-paths.sh" "$mw_repo/tools/"
cp "$repo/Assets/Scripts/Editor/HeadsetBuild.cs" "$mw_repo/Assets/Scripts/Editor/"
printf '%s\n' "-----BEGIN CERTIFICATE-----" "SHAREDCHECKCA" "-----END CERTIFICATE-----" > "$mw_sys/data/tls/caddy/pki/authorities/local/root.crt"
printf 'shared-check-tok\n' > "$mw_sys/config/OpenClawToken.txt"
printf 'v1.0.0\n%s/server\n/Applications/XR Claw.app\n' "$mw_sys" > "$mw_sys/install"
mw_out=$(env -u XRCLAW_TLS_DIR -u OPENCLAW_GATEWAY_TOKEN HOME="$mw_home" XRCLAW_SYSTEM_DIR="$mw_sys" PATH="$fake:$PATH" ADB="$fake/adb" "$mw_repo/tools/check-wifi.sh" 2>&1); mw_rc=$?
if [ "$mw_rc" = 0 ] && grep -q "CA: local CA at .*/data/tls/caddy/pki/authorities/local/root.crt" <<<"$mw_out"; then
  pass=$((pass + 1))
  echo "ok   check-wifi.sh resolves shared local CA and token from machine-wide install"
else
  fail=$((fail + 1))
  echo "FAIL: check-wifi.sh resolves shared local CA and token from machine-wide install (exit $mw_rc)"
  echo "$mw_out" | sed 's/^/    /'
fi
echo "$pass passed, $fail failed"
[ $fail = 0 ]
