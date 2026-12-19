#!/usr/bin/env bash
# Switches the XR Claw Server and the XR Claw client on the headset between cable mode and Wi-Fi mode together (#456); the XR Claw
# Tray runs it, and it runs by hand too. The headset must be plugged in.
#
#   tools/switch-mode.sh wifi | cable
#   tools/switch-mode.sh reverse      # cable mode: map the ports through the cable again, as each plug-in needs
#
# Steps: the headset and (Wi-Fi) this Mac's Wi-Fi address; xr-claw-autostart.sh enable --keep --wifi|--cable, which asks for root
# only when it needs it (XRCLAW_ADMIN_DIALOG=1: in a macOS administrator dialog); Wi-Fi: HTTPS answers on XRCLAW_HTTPS_PORT
# (default 18443) within XRCLAW_SWITCH_WAIT seconds (default 120). Then every XR Claw app on the headset: its xrclaw.json gets the
# address (Wi-Fi) or loses it (cable), the user's settings in it stay; Wi-Fi adds the token and the local CA. Each app is stopped,
# so it reads the new mode at its next start. The apps are the XR Claw clients of a release and dev, as the XR Claw Tray's
# Uninstall from Headset lists them.
# Its last line is "ok" or "failed: <step>: <why>"; it exits 0 or 1. Nothing changes when a check fails; a failure after enable
# enables the old mode again and gives the apps done already their xrclaw.json back, so both sides stay in the same mode; when that
# switch back fails too, the last line says so.
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd -P)
root=$(cd "$here/.." && pwd -P)
XRCLAW_APP_ROOT="$root" . "$here/xrclaw-paths.sh"
https_port=${XRCLAW_HTTPS_PORT:-18443}
wait_seconds=${XRCLAW_SWITCH_WAIT:-120}
work=$(mktemp -d)
trap 'rm -rf "${work:?}"' EXIT

step=
say() { step=$1; echo "== $1"; }
old= done_apps=()
failed() {
    local app data back=
    if [ -n "$old" ]; then
        if ! "$root/xr-claw-autostart.sh" enable --keep "--$old" > /dev/null 2>&1; then back=" The XR Claw Server could not switch back to $old mode."
        elif [ "$old" = cable ]; then reverse
        fi
        for app in ${done_apps[@]+"${done_apps[@]}"}; do
            data=/sdcard/Android/data/$app/files
            if [ -f "$work/$app.orig" ]; then adb push "$work/$app.orig" "$data/xrclaw.json" > /dev/null 2>&1
            else adb shell rm -f "$data/xrclaw.json" > /dev/null 2>&1; fi
        done
    fi
    echo "failed: $step: $*$back"
    exit 1
}
adb() { "$here/adb.sh" "$@"; }
reverse() { local port; for port in 8080 8090 8100 18789; do adb reverse "tcp:$port" "tcp:$port" > /dev/null || return 1; done; }

if [ "${1:-}" = reverse ] && [ $# = 1 ]; then
    reverse || { echo "failed: adb reverse"; exit 1; }
    echo ok; exit 0
fi

[ $# = 1 ] && { [ "$1" = wifi ] || [ "$1" = cable ]; } || { echo "usage: $0 wifi | cable | reverse" >&2; exit 2; }
to=$1

say "Headset"
headsets=$(adb devices 2> /dev/null | grep -c $'\tdevice$')
[ "$headsets" -le 1 ] || failed "several headsets are plugged in; plug in one."
[ "$headsets" = 1 ] || failed "plug in the headset and allow USB debugging in it."
apps=$(adb shell pm list packages de.hawkiel.xrclaw | tr -d '\r' | sed -n 's/^package://p' | grep -E '^de\.hawkiel\.xrclaw\.(dev|v[0-9]+_[0-9]+_[0-9]+)$')

host=
if [ "$to" = wifi ]; then
    say "Wi-Fi address"
    device=$(networksetup -listallhardwareports 2> /dev/null | awk '/Wi-Fi|AirPort/{f=1} f&&/Device:/{print $2; exit}')
    host=$(ipconfig getifaddr "${device:-en0}" 2> /dev/null || true)
    [ -n "$host" ] || failed "Connect this Mac to the headset's Wi-Fi first."
fi

say "XR Claw Server"
mode=$("$root/xr-claw-autostart.sh" status 2> /dev/null | sed -n 's/^Mode: //p')
"$root/xr-claw-autostart.sh" enable --keep "--$to" > /dev/null || failed "enable did not finish."
case "$mode" in Wi-Fi) old=wifi ;; cable) old=cable ;; esac
if [ "$to" = wifi ]; then
    answered=
    for _ in $(seq "$wait_seconds"); do
        if curl -sk -o /dev/null -m 2 "https://127.0.0.1:$https_port"; then answered=1; break; fi
        sleep 1
    done
    [ -n "$answered" ] || failed "HTTPS did not answer on port $https_port within $wait_seconds s."
    # The root and, when Caddy made one, the intermediate certificate, as install-xr-claw-headset.sh copies them.
    authority=$XRCLAW_TLS_DIR/caddy/pki/authorities/local
    [ -s "$authority/root.crt" ] || failed "Caddy made no local CA in $authority."
    cat "$authority/root.crt" "$authority/intermediate.crt" > "$work/ca.crt" 2> /dev/null
else
    reverse || failed "could not map the ports through the cable."
fi

say "XR Claw clients"
for app in $apps; do
    data=/sdcard/Android/data/$app/files
    done_apps+=("$app")
    if adb pull "$data/xrclaw.json" "$work/$app.orig" > /dev/null 2>&1; then cp "$work/$app.orig" "$work/$app.json"
    elif [ "$to" = wifi ]; then echo '{}' > "$work/$app.json"
    fi
    if [ -f "$work/$app.json" ]; then
        # Cable mode: no address and no port. Wi-Fi mode: the address, and the port when it is not the default.
        python3 -I - "$work/$app.json" "$host" "$https_port" 2> /dev/null <<'PY' || failed "xrclaw.json of $app is not valid."
import json, sys
path, host, port = sys.argv[1], sys.argv[2], int(sys.argv[3])
config = json.load(open(path))
config.pop("serviceHost", None)
config.pop("httpsPort", None)
if host:
    config["serviceHost"] = host
    if port != 18443:
        config["httpsPort"] = port
json.dump(config, open(path, "w"), indent=2)
PY
        adb shell mkdir -p "$data" > /dev/null && adb push "$work/$app.json" "$data/xrclaw.json" > /dev/null ||
            failed "could not write xrclaw.json of $app."
    fi
    if [ "$to" = wifi ]; then
        adb push "$XRCLAW_CONFIG_DIR/OpenClawToken.txt" "$data/OpenClawToken.txt" > /dev/null &&
            adb push "$work/ca.crt" "$data/xrclaw-ca.crt" > /dev/null || failed "could not copy the token and the CA to $app."
    fi
    adb shell am force-stop "$app" > /dev/null
done
echo ok
