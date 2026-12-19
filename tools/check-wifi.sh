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
# 2. headset (wlan0) and laptop in the same IPv4 subnet, 3. ping headset -> laptop, 4. local CA certificate on the laptop
# and xrclaw-ca.crt on the headset, 5. TCP reachability from the headset to <host>:<XRCLAW_HTTPS_PORT> (default 18443),
# and 6. HTTPS + TLS trust (--cacert) + Bearer auth on all four Caddy prefixes (/openclaw/v1/models, /whisper/, /voice/, /tts/).
# Exit code 1 if any check failed. Environment: ADB, XRCLAW_HTTPS_PORT (default 18443), XRCLAW_TLS_DIR (default ~/.xrclaw/tls),
# XRCLAW_CA_FILE. See docs/agents/headset-debugging.md, "Checking the Wi-Fi".
set -uo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
_explicit_tls_dir=${XRCLAW_TLS_DIR:-}
if [ -f "$(dirname "$0")/xrclaw-paths.sh" ]; then
    XRCLAW_APP_ROOT="$repo" . "$(dirname "$0")/xrclaw-paths.sh"
fi
. "$(dirname "$0")/unity-env.sh"
https_port=${XRCLAW_HTTPS_PORT:-18443}
tls_dir=$(xrclaw_resolve_tls_dir "$_explicit_tls_dir")
ca_file=${XRCLAW_CA_FILE:-$tls_dir/caddy/pki/authorities/local/root.crt}
host=

while [ $# -gt 0 ]; do
    case $1 in
        --host) host=${2:?--host needs an IPv4 address}; shift
                [[ $host =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]] || { echo "--host needs an IPv4 address, got: $host" >&2; exit 2; } ;;
        -h|--help) sed -n '2,/^set -/{/^set -/!p;}' "$0"; exit 0 ;;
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

# 4. local CA on laptop and xrclaw-ca.crt on headset
data=/sdcard/Android/data/$package/files
tokenfile=$data/OpenClawToken.txt
headset_ca=$data/xrclaw-ca.crt
ca_ok=0
if [ -s "$ca_file" ]; then
    ok "CA: local CA at $ca_file"
    ca_ok=1
else
    bad "CA: missing at $ca_file (start ./start-xr-claw-services.sh --wifi first)"
fi
if adb shell "[ -s '$headset_ca' ]" >/dev/null 2>&1; then
    ok "CA: xrclaw-ca.crt present on headset"
else
    bad "CA: xrclaw-ca.crt missing on headset (run tools/deploy-headset.sh --wifi or install-xr-claw-headset.sh)"
fi

# 5. headset TCP reachability to Caddy HTTPS port
nc_out=$(adb shell "nc -w 4 -q 1 $host $https_port </dev/null 2>&1" | tr -d '\r') && nc_rc=0 || nc_rc=$?
if [ "$nc_rc" = 0 ]; then
    ok ":$https_port headset reaches $host:$https_port (TCP)"
    answered=1
elif grep -qi 'refused' <<<"$nc_out"; then
    bad ":$https_port Connection refused: Caddy is not running (start ./start-xr-claw-services.sh --wifi) or the Mac firewall blocks caddy"
elif [ -z "$nc_out" ]; then
    bad ":$https_port no answer from headset (timeout)"; timeouts=1
else
    bad ":$https_port headset TCP check failed: $nc_out"
fi

# 6. HTTPS + TLS trust + Bearer auth on all four prefixes (from laptop with --cacert)
hdr=$(mktemp); trap 'rm -f "$hdr"' EXIT
token_val=${OPENCLAW_GATEWAY_TOKEN:-}
local_token_file=$(xrclaw_resolve_token_file "$repo/UserSettings/OpenClawToken.txt")
if [ -n "$token_val" ] && [ -s "$local_token_file" ]; then
    if [ "$(tr -d '[:space:]' < "$local_token_file")" != "$(printf %s "$token_val" | tr -d '[:space:]')" ]; then
        echo "WARNING: OPENCLAW_GATEWAY_TOKEN in your environment overrides a different $local_token_file (unset it to use the file)." >&2
    fi
fi
if [ -z "$token_val" ] && [ -s "$local_token_file" ]; then
    token_val=$(tr -d '[:space:]' < "$local_token_file")
elif [ -z "$token_val" ]; then
    token_val=$(adb shell "cat '$tokenfile' 2>/dev/null" | tr -d '[:space:]')
fi
[ -n "$token_val" ] && printf 'Authorization: Bearer %s\n' "$token_val" > "$hdr"
if [ "$ca_ok" = 1 ]; then
    for prefix in /openclaw/v1/models /whisper/ /voice/ /tts/; do
        curl_rc=0
        if [ -s "$hdr" ]; then
            code=$(curl -s -o /dev/null -m 5 -w '%{http_code}' --cacert "$ca_file" -H @"$hdr" "https://$host:$https_port$prefix") || curl_rc=$?
        else
            code=$(curl -s -o /dev/null -m 5 -w '%{http_code}' --cacert "$ca_file" "https://$host:$https_port$prefix") || curl_rc=$?
        fi
        if [ "$curl_rc" = 60 ]; then
            bad ":$https_port $prefix TLS verification failed (certificate does not chain to $ca_file)"
        elif [ -z "$code" ] || [ "$code" = 000 ]; then
            bad ":$https_port $prefix no answer (Caddy not listening on $host:$https_port?)"
        elif [ "$code" = 401 ]; then
            bad ":$https_port $prefix answers 401: token rejected (run tools/deploy-headset.sh --wifi)"
        elif [ "$prefix" = /openclaw/v1/models ] && [ "$code" != 200 ]; then
            bad ":$https_port $prefix OpenClaw Server answers $code, expected 200"
        else
            ok ":$https_port $prefix answers $code"
        fi
    done
    unauth_rc=0
    unauth=$(curl -s -o /dev/null -m 5 -w '%{http_code}' --cacert "$ca_file" "https://$host:$https_port/whisper/") || unauth_rc=$?
    if [ "$unauth_rc" = 60 ]; then
        bad ":$https_port /whisper/ (no auth) TLS verification failed"
    elif [ "$unauth" = 401 ]; then
        ok ":$https_port /whisper/ rejected without token (401)"
    else
        bad ":$https_port whisper without token answers ${unauth:-000}, expected 401"
    fi
fi

# A failed ping alone is no sign of a network fault when a port answered (the Mac may drop ping).
if [ $timeouts = 1 ] || { [ $pingfailed = 1 ] && [ $answered = 0 ]; }; then
    echo
    echo "Timeout: $(timeout_hint)"
fi
exit $failed
