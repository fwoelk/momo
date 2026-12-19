#!/usr/bin/env bash
# Installs the XR Claw app on a Meta Quest headset over USB, for Wi-Fi mode, from a release (#324). It is a single file that needs no
# clone: it comes with the APK on the release page. It
#   - takes the adb of the newest Unity Editor under /Applications/Unity/Hub/Editor, else the adb on the PATH ($ADB overrides both),
#   - fetches the OpenClaw Server's token over SSH (target: OPENCLAW_SSH, else UserSettings/OpenClawSsh.txt, else it asks) and never prints it,
#   - installs the APK, copies the token, the local CA certificate (xrclaw-ca.crt from XRCLAW_TLS_DIR, default ~/.xrclaw/tls)
#     and the Mac's Wi-Fi address (serviceHost, plus httpsPort if XRCLAW_HTTPS_PORT is non-default) to the app, checks HTTPS on
#     XRCLAW_HTTPS_PORT (default 18443). It does not start the app: started while nobody wears the headset, the headset sets its
#     audio permission to ignore and Momo is silent. Open it in the headset.
# The app ID comes from the APK's name, XRClaw-vX.Y.Z[-rc1].apk. XRCLAW_SERVICE_HOST sets the address instead of the Wi-Fi one.
# Start the XR Claw Server with ./start-xr-claw-services.sh --wifi. For the cable mode and development builds see
# docs/agents/headset-deploy.md and tools/deploy-headset.sh.
#
#   bash install-xr-claw-headset.sh [--wait] [XRClaw-vX.Y.Z.apk]   (without an APK: the one XRClaw-v*.apk in this folder)
# --wait (the XR Claw Installer's headset step, #412): when the headset is not ready, it shows the next missing step and goes on by
# itself once that is done; s and Return skip it (exit code 3), another line looks again at once.
set -euo pipefail

die() { echo "install-xr-claw-headset.sh: $*" >&2; exit 1; }
step() { echo "== $*"; }
# In the XR Claw Installer (XRCLAW_STEP is its step's number, #450) it also prints the installer's step lines: waiting <what is missing>,
# then the parts.
step_line() { [ -z "${XRCLAW_STEP:-}" ] || echo "@@ step $XRCLAW_STEP $*"; }
wait=
[ "${1:-}" != --wait ] || { wait=1; shift; }
[ $# -le 1 ] || die "usage: bash install-xr-claw-headset.sh [--wait] [XRClaw-vX.Y.Z.apk]"

step "adb"
newest_unity_adb() {
    ls -d "${UNITY_EDITORS_DIR:-/Applications/Unity/Hub/Editor}"/*/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb 2> /dev/null | sort -V | tail -1 || true
}
if [ -n "${ADB:-}" ]; then :
elif [ -x "$(newest_unity_adb)" ]; then ADB=$(newest_unity_adb)
else ADB=$(command -v adb || true)
fi
[ -x "${ADB:-}" ] || die "adb not found. Install Android's Platform-Tools (https://developer.android.com/tools/releases/platform-tools; with Homebrew: brew install --cask android-platform-tools) or the Android Build Support module of Unity, or set ADB."
echo "$ADB"

step "APK"
apk=${1:-}
if [ -z "$apk" ]; then
    set -- XRClaw-v*.apk
    [ -e "$1" ] || die "no XRClaw-v*.apk in this folder: download the APK from the release page, or name it as an argument."
    [ $# = 1 ] || die "several APKs here ($*): name the one to install as an argument."
    apk=$1
fi
[ -f "$apk" ] || die "no such file: $apk"
version=$(basename "$apk" | sed -n 's/^XRClaw-\(v[0-9]*\.[0-9]*\.[0-9]*\)\(-.*\)\{0,1\}\.apk$/\1/p')
[ -n "$version" ] || die "the name of $apk is not XRClaw-vX.Y.Z[-rc1].apk: the app ID is read from it. Development builds: tools/deploy-headset.sh."
app=de.hawkiel.xrclaw.$(echo "$version" | tr . _)
echo "$apk ($app)"

step "Headset"
developer_mode=https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/
# A Meta device (USB vendor 0x2833) is on USB. Without developer mode adb does not list it.
headset_on_usb() { grep -q '"idVendor" = 10291$' <<< "$(ioreg -p IOUSB -l -w0 2> /dev/null)"; }
if [ -n "$wait" ]; then
    echo "Waiting for the headset. To skip this step, type s and press Return."
    shown=
    while :; do
        states=$("$ADB" devices < /dev/null | awk 'NR>1 && NF>1 {print $2}')
        missing=
        if grep -qx unauthorized <<< "$states"; then missing="Put on the headset and choose Allow at 'Allow USB debugging': $developer_mode"
        elif grep -qx device <<< "$states"; then break
        elif grep -qxE 'offline|authorizing|connecting' <<< "$states"; then :
        elif headset_on_usb; then missing="Turn on developer mode for the headset: $developer_mode"
        else missing="Connect the headset to this Mac with a USB-C cable and switch it on."
        fi
        [ -z "$missing" ] || [ "$missing" = "$shown" ] || { echo "$missing"; step_line "waiting $missing"; shown=$missing; }
        # It looks every 2 s: read waits 2 s for a line (status > 128 when none came); at the end of input it fails at once.
        if read -r -t 2 answer; then
            [[ $answer != [sS]* ]] || { echo "Skipped. Later, in this folder: bash install-xr-claw-headset.sh --wait"; exit 3; }
            shown=   # any other line: look again now, and say again what is missing
        elif [ $? -le 128 ]; then
            sleep 2
        fi
    done
fi
listing=$("$ADB" devices)
devices=$(awk 'NR>1 && $2=="device" {print $1}' <<< "$listing")
[ -z "$(awk 'NR>1 && $2=="unauthorized" {print $1}' <<< "$listing")" ] || die "the headset has not allowed USB debugging: put it on and accept 'Allow USB debugging', then run again."
[ -n "$devices" ] || die "no headset on adb: connect the USB-C cable, switch the headset on, turn on developer mode and USB debugging ($developer_mode), and close Meta Quest Link."
[ -n "${ANDROID_SERIAL:-}" ] || [ "$(wc -l <<< "$devices" | tr -d ' ')" = 1 ] || die "several devices attached: set ANDROID_SERIAL to one of: $(echo $devices)"
step_line "part Install the app"

step "Mac's Wi-Fi address"
host=${XRCLAW_SERVICE_HOST:-}
if [ -z "$host" ]; then
    wifi=$(networksetup -listallhardwareports 2> /dev/null | awk '/Wi-Fi|AirPort/{f=1} f&&/Device:/{print $2; exit}')
    host=$(ipconfig getifaddr "${wifi:-en0}" 2> /dev/null || true)
fi
[[ $host =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "no Wi-Fi address of this Mac: connect it to the network of the headset, or set XRCLAW_SERVICE_HOST=<address>."
echo "$host"

https_port=${XRCLAW_HTTPS_PORT:-18443}
if ! [[ $https_port =~ ^[0-9]+$ ]] || [ "$https_port" -lt 1 ] || [ "$https_port" -gt 65535 ]; then
    die "XRCLAW_HTTPS_PORT must be a port between 1 and 65535, got: '$https_port'."
fi

step "Local CA certificate"
_script_dir=$(cd "$(dirname "$0")" && pwd -P)
_explicit_tls_dir=${XRCLAW_TLS_DIR:-}
if [ -f "$_script_dir/tools/xrclaw-paths.sh" ]; then
    XRCLAW_APP_ROOT="$_script_dir" . "$_script_dir/tools/xrclaw-paths.sh"
elif [ -f "$_script_dir/xrclaw-paths.sh" ]; then
    XRCLAW_APP_ROOT="$(cd "$_script_dir/.." && pwd -P)" . "$_script_dir/xrclaw-paths.sh"
fi
_sys_dir="${XRCLAW_SYSTEM_DIR:-/Library/Application Support/XRClaw}"
if command -v xrclaw_resolve_tls_dir > /dev/null 2>&1; then
    tls_dir=$(xrclaw_resolve_tls_dir "$_explicit_tls_dir")
else
    tls_dir=${_explicit_tls_dir:-$HOME/.xrclaw/tls}
fi
ca_file=${XRCLAW_CA_FILE:-$tls_dir/caddy/pki/authorities/local/root.crt}
[ -s "$ca_file" ] || die "local CA certificate not found at $ca_file. Start the XR Claw Server in Wi-Fi mode (./start-xr-claw-services.sh --wifi) first so Caddy creates it."
echo "$ca_file"

step "OpenClaw Server token"
target=${OPENCLAW_SSH:-}
if [ -z "$target" ] && [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    target=$(head -n 1 "$XRCLAW_CONFIG_DIR/OpenClawSsh.txt" 2> /dev/null || true)
fi
[ -n "$target" ] || target=$(head -n 1 UserSettings/OpenClawSsh.txt 2> /dev/null || true)
if [ -z "$target" ] && [ -f "$_sys_dir/install" ]; then
    target=$(head -n 1 "$_sys_dir/config/OpenClawSsh.txt" 2> /dev/null || true)
fi
[ -n "$target" ] || read -r -p "SSH target of the OpenClaw Server (user@host or user@host:port): " target || true
target=${target#ssh://}
[[ $target =~ ^([^@:/]+@[^@:/]+)(:([0-9]+))?$ ]] || die "the SSH target '$target' is not of the form user@host[:port]."
dest=${BASH_REMATCH[1]}
[ -z "${BASH_REMATCH[3]}" ] || dest="ssh://$dest:${BASH_REMATCH[3]}"
work=$(mktemp -d)
trap 'rm -rf "${work:?}"' EXIT
ssh "$dest" cat .openclaw/openclaw.json |
    python3 -I -c 'import json,sys; print(json.load(sys.stdin)["gateway"]["auth"]["token"], end="")' > "$work/OpenClawToken.txt" ||
    die "cannot read the token from $target. Does 'ssh $dest true' work, and has the OpenClaw Server's install script run?"
[ -s "$work/OpenClawToken.txt" ] || die "the OpenClaw Server's token is empty."
if [ "$https_port" = 18443 ]; then
    printf '{"serviceHost": "%s"}\n' "$host" > "$work/xrclaw.json"
else
    printf '{"serviceHost": "%s", "httpsPort": %s}\n' "$host" "$https_port" > "$work/xrclaw.json"
fi
echo "read from $target"

step "Install"
data=/sdcard/Android/data/$app/files
# -g grants the permissions of the manifest, the microphone among them.
# -r replaces this version only: the app ID carries the version, so other XR Claw versions on the headset stay.
"$ADB" install -r -g "$apk" > /dev/null || die "adb install failed."
step_line "part Token and settings for this Mac"
"$ADB" shell mkdir -p "$data"
"$ADB" push "$work/OpenClawToken.txt" "$data/OpenClawToken.txt" > /dev/null
"$ADB" push "$work/xrclaw.json" "$data/xrclaw.json" > /dev/null
intermediate_ca="$(dirname "$ca_file")/intermediate.crt"
ca_push_file="$ca_file"
if [ -s "$intermediate_ca" ]; then
    cat "$ca_file" "$intermediate_ca" > "$work/xrclaw-ca.crt"
    ca_push_file="$work/xrclaw-ca.crt"
fi
"$ADB" push "$ca_push_file" "$data/xrclaw-ca.crt" > /dev/null

step "XR Claw Server (HTTPS on $host:$https_port)"
printf 'Authorization: Bearer %s\n' "$(cat "$work/OpenClawToken.txt")" > "$work/hdr"
curl_rc=0
https_code=$(curl -s -o /dev/null -m 3 -w '%{http_code}' --cacert "$ca_file" -H @"$work/hdr" "https://$host:$https_port/openclaw/v1/models") || curl_rc=$?
if [ "$curl_rc" = 60 ]; then
    echo "WARNING: TLS verification failed for https://$host:$https_port (certificate does not chain to $ca_file)." >&2
elif [ "$https_code" = 200 ]; then
    echo "https://$host:$https_port/openclaw/v1/models answers 200"
elif [ "$https_code" = 401 ]; then
    echo "WARNING: https://$host:$https_port/openclaw/v1/models answered 401 (token rejected)." >&2
else
    echo "WARNING: https://$host:$https_port/openclaw/v1/models did not answer 200 (got ${https_code:-000}). Start the XR Claw Server in Wi-Fi mode (./start-xr-claw-services.sh --wifi)." >&2
fi

echo
echo "Done. Start the XR Claw Server in Wi-Fi mode (./start-xr-claw-services.sh --wifi), unplug the cable, put on the headset and open Library > Unknown Sources > XR Claw: Momo greets you."
