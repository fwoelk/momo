#!/usr/bin/env bash
# Runs tools/check-wifi.sh against a fake adb, ifconfig, networksetup and route (PATH), without a headset.
#   tools/test/check-wifi-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT

cat > "$fake/adb" <<'SH'
#!/usr/bin/env bash
case "$*" in
    devices) printf 'List of devices attached\n%s\n' "${FAKE_DEVICES-SER1	device}" ;;
    *getprop*) echo Quest ;;
    *"addr show wlan0"*) [ -z "${FAKE_WLAN-x}" ] || echo "    inet ${FAKE_WLAN-192.168.1.50/24} brd 192.168.1.255 scope global wlan0" ;;
    *dumpsys*) ;;
    *ping*) [ "${FAKE_PING:-ok}" = ok ] ;;
    *"nc -w"*) p=$(sed -E 's/.* nc -w 4 [^ ]+ ([0-9]+).*/\1/' <<<"$*"); v=FAKE_PORT_$p
        echo "${!v-HTTP/1.1 200 OK}" ;;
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
    local out; out=$(env "$@" PATH="$fake:$PATH" ADB="$fake/adb" "$repo/tools/check-wifi.sh" ${ARGS:-} 2>&1); local got=$?
    if [ $got = "$code" ] && grep -Eq -- "$re" <<<"$out"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name (exit $got)"; echo "$out" | sed 's/^/    /'; fi
}

check "all pass" 0 "✓ :18789 answers 200" FAKE_X=1
check "no headset" 1 "no headset on adb" "FAKE_DEVICES="
check "not on Wi-Fi" 1 "headset is not on Wi-Fi" "FAKE_WLAN="
check "different subnets" 1 "not in the same subnet" FAKE_LAPTOP=10.0.0.5
check "refused hints --wifi" 1 "Connection refused.*--wifi" "FAKE_PORT_8080=nc: connect: Connection refused"
check "timeout with utun route" 1 "Timeout: VPN seems to hide.*route add -net 192.168.1.0/24 -interface en0" "FAKE_PORT_8100=" FAKE_ROUTE_IF=utun4
check "ping alone fails, ports answer" 1 "no answer from" "FAKE_PING=fail" FAKE_ROUTE_IF=utun4
check "non-HTTP reply is no timeout" 1 "unexpected reply: garbage" "FAKE_PORT_8100=garbage"
ARGS="--host nonsense" check "bad --host" 2 "needs an IPv4 address" FAKE_X=1
check "timeout without utun" 1 "Timeout: the network may isolate" "FAKE_PORT_8100=" FAKE_ROUTE_IF=en0
check "OpenClaw Server without token" 1 "OpenClaw Server answers 401" "FAKE_PORT_18789=HTTP/1.1 401 Unauthorized"
ARGS="--host 192.168.1.77" check "--host override" 0 "laptop 192.168.1.77 in" FAKE_X=1
echo "$pass passed, $fail failed"
[ $fail = 0 ]
