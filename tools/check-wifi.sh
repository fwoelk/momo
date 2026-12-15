#!/usr/bin/env bash
# Checks, from the laptop and through adb from the headset, whether the headset reaches the XR Claw Server on the
# Wi-Fi network both are on now (setting up a new network for the Wi-Fi mode, #109). Read-only: it changes neither the
# VPN, the routes, the firewall, the XR Claw Server nor the headset; fix commands are only printed.
#
#   tools/check-wifi.sh [--host <xr-claw-server-ip>]
#
#   --host  the XR Claw Server address the headset should reach; default: the address of the laptop's Wi-Fi interface.
#
# Checks in order; the first two stop the script when they fail: 1. exactly one headset on adb (several: ANDROID_SERIAL),
# 2. headset (wlan0) and laptop in the same IPv4 subnet, 3. ping headset -> laptop, 4. ports 8080, 8090, 8100 and 18789
# on the XR Claw Server from the headset (all run). Exit code 1 if any check failed.
# The OpenClaw Server check sends the token the headset holds (pushed by tools/deploy-headset.sh); the token does not leave the
# headset. Environment: ADB (path of adb). See docs/agents/headset-debugging.md, "Checking the Wi-Fi".
set -uo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
. "$(dirname "$0")/unity-env.sh"
ports=(8080 8090 8100 18789)   # whisper, voice analysis server, TTS, gateway tunnel
gateway_port=18789
host=

while [ $# -gt 0 ]; do
    case $1 in
        --host) host=${2:?--host needs an IPv4 address}; shift
                [[ $host =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]] || { echo "--host needs an IPv4 address, got: $host" >&2; exit 2; } ;;
        -h|--help) sed -n '2,14p' "$0"; exit 0 ;;
        *) echo "unknown option: $1" >&2; exit 2 ;;
    esac
    shift
done

failed=0
ok() { echo "✓ $*"; }
bad() { echo "✗ $*"; failed=1; }
stop() { bad "$*"; exit 1; }

ip2int() { local IFS=.; set -- $1; echo $(( ($1 << 24) + ($2 << 16) + ($3 << 8) + $4 )); }
int2ip() { echo "$(( $1 >> 24 & 255 )).$(( $1 >> 16 & 255 )).$(( $1 >> 8 & 255 )).$(( $1 & 255 ))"; }
prefix2mask() { echo $(( (0xffffffff << (32 - $1)) & 0xffffffff )); }
mask2prefix() { local n=0 m=$1; while [ $((m & 0x80000000)) -ne 0 ]; do n=$((n + 1)); m=$(( (m << 1) & 0xffffffff )); done; echo $n; }

package=$(sed -n 's/.*PackageId = "\(.*\)";.*/\1/p' "$repo/Assets/Scripts/Editor/HeadsetBuild.cs")
[ -n "$package" ] || { echo "ERROR: cannot read PackageId from Assets/Scripts/Editor/HeadsetBuild.cs" >&2; exit 1; }
[ -x "$ADB" ] || { echo "ERROR: adb not found at $ADB (set ADB)" >&2; exit 1; }

# 1. adb
serial=${ANDROID_SERIAL:-}
listing=$("$ADB" devices)
devices=$(awk -v s="$serial" 'NR>1 && $2=="device" && (s=="" || $1==s) {print $1}' <<<"$listing")
unauthorized=$(awk -v s="$serial" 'NR>1 && $2=="unauthorized" && (s=="" || $1==s) {print $1}' <<<"$listing")
[ -z "$unauthorized" ] || stop "adb: the headset has not allowed USB debugging; put it on and accept 'Allow USB debugging'"
[ -n "$devices" ] || stop "adb: no headset on adb (USB-C cable in, headset awake?)"
[ "$(echo "$devices" | wc -l)" -le 1 ] || stop "adb: several devices attached, set ANDROID_SERIAL to one of: $(echo $devices)"
adb() { "$ADB" "$@"; }
ok "adb: $(adb shell getprop ro.product.model | tr -d '\r') (API $(adb shell getprop ro.build.version.sdk | tr -d '\r'))"

# 2. same Wi-Fi
cidr=$(adb shell ip -f inet addr show wlan0 2>/dev/null | tr -d '\r' | awk '/inet /{print $2; exit}')
[ -n "$cidr" ] || stop "Wi-Fi: headset is not on Wi-Fi (no address on wlan0)"
h_ip=${cidr%/*}; h_prefix=${cidr#*/}
h_mask=$(prefix2mask "$h_prefix")

iface=$(networksetup -listallhardwareports 2>/dev/null | awk '/Hardware Port: Wi-Fi/{f=1; next} f && /Device:/{print $2; exit}')
l_ip= l_mask=
if [ -n "$iface" ]; then
    read -r l_ip l_hexmask < <(ifconfig "$iface" inet 2>/dev/null | awk '/inet /{print $2, $4; exit}')
    [ -z "$l_ip" ] || l_mask=$((l_hexmask))
fi
[ -n "$host" ] || host=$l_ip
[ -n "$host" ] || stop "Wi-Fi: laptop is not on Wi-Fi (no address on ${iface:-a Wi-Fi interface}); pass --host <ip>"
[ -n "$l_mask" ] || l_mask=$h_mask   # --host without a Wi-Fi address on the laptop: compare in the headset's subnet

net=$(( $(ip2int "$h_ip") & h_mask ))
if [ "$h_mask" -ne "$l_mask" ] || [ $(( $(ip2int "$host") & l_mask )) -ne "$net" ]; then
    echo "  headset $h_ip/$h_prefix"
    echo "  laptop  $host/$(mask2prefix "$l_mask")"
    stop "Wi-Fi: headset and laptop are not in the same subnet; put both on the same network"
fi
subnet="$(int2ip "$net")/$h_prefix"
h_ssid=$(adb shell dumpsys wifi 2>/dev/null | tr -d '\r' | grep -o -m1 'SSID: "[^"]*"' | head -n 1 | sed 's/SSID: //')
l_ssid=$(networksetup -getairportnetwork "$iface" 2>/dev/null | sed -n 's/^Current Wi-Fi Network: //p')
if [ -n "$h_ssid" ] && [ "$h_ssid" = "\"$l_ssid\"" ]; then ssid=", SSID $h_ssid"; else ssid=; fi
ok "Wi-Fi: headset $h_ip and laptop $host in $subnet$ssid"

timeouts=0 pingfailed=0 answered=0
timeout_hint() {
    local out
    out=$(route -n get "$h_ip" 2>/dev/null | awk '/interface:/{print $2}')
    case $out in
        utun*) echo "VPN seems to hide the headset's subnet. Turn it off, or run \`sudo route add -net $subnet -interface ${iface:-en0}\`" ;;
        *) echo "the network may isolate its clients (client isolation / AP isolation)" ;;
    esac
}

# 3. ping
if adb shell ping -c 2 -W 2 "$host" >/dev/null 2>&1; then ok "ping: headset reaches $host"
else bad "ping: no answer from $host (timeout, or the Mac drops ping)"; pingfailed=1; fi

# 4. ports. A raw request from the headset (toybox nc closes at once when stdin ends, hence the sleep; the gateway answers
# only HTTP/1.1 with a Host header). The gateway gets the token from the headset's own file.
tokenfile=/sdcard/Android/data/$package/files/OpenClawToken.txt
for port in "${ports[@]}"; do
    path=/; send=0
    [ "$port" != $gateway_port ] || { path=/v1/models; send=1; }
    reply=$(adb shell "t=; [ $send = 1 ] && t=\$(cat '$tokenfile' 2>/dev/null); (printf 'GET $path HTTP/1.1\r\nHost: $host\r\nConnection: close\r\n'; [ -n \"\$t\" ] && printf 'Authorization: Bearer %s\r\n' \"\$t\"; printf '\r\n'; sleep 2) | nc -w 4 $host $port 2>&1 | head -n 1" | tr -d '\r')
    status=$(sed -n 's|^HTTP/[0-9.]* \([0-9]*\).*|\1|p' <<<"$reply")
    if grep -qi 'refused' <<<"$reply"; then
        bad ":$port Connection refused: the service is still bound to 127.0.0.1 (start it with --wifi, #115), or the Mac firewall blocks it"
    elif [ -z "$reply" ]; then
        bad ":$port no answer (timeout)"; timeouts=1
    elif [ -z "$status" ]; then
        bad ":$port unexpected reply: $reply"
    elif [ "$port" = $gateway_port ] && [ "$status" = 401 ]; then
        bad ":$port OpenClaw Server answers 401: no valid token on the headset (tools/deploy-headset.sh pushes it)"
    elif [ "$port" = $gateway_port ] && [ "$status" != 200 ]; then
        bad ":$port OpenClaw Server answers $status to GET /v1/models, expected 200"
    else
        ok ":$port answers $status"; answered=1
    fi
done

# A failed ping alone is no sign of a network fault when a port answered (the Mac may drop ping).
if [ $timeouts = 1 ] || { [ $pingfailed = 1 ] && [ $answered = 0 ]; }; then
    echo
    echo "Timeout: $(timeout_hint)"
fi
exit $failed
