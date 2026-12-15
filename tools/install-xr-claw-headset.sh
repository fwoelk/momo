#!/usr/bin/env bash
# Installs the XR Claw app on a Meta Quest headset over USB, for Wi-Fi mode, from a release (#324). It is a single file that needs no
# clone: it comes with the APK on the release page. It
#   - takes the adb of the newest Unity Editor under /Applications/Unity/Hub/Editor, else the adb on the PATH ($ADB overrides both),
#   - fetches the OpenClaw Server's token over SSH (target: OPENCLAW_GATEWAY_SSH, else GW_USER, GW_HOST and optional GW_PORT, else
#     UserSettings/OpenClawGatewaySsh.txt, else it asks) and never prints it,
#   - installs the APK, copies the token and the Mac's Wi-Fi address (serviceHost) to the app and starts it.
# The app ID comes from the APK's name, XRClaw-vX.Y.Z[-rc1].apk. XRCLAW_SERVICE_HOST sets the address instead of the Wi-Fi one.
# Start the XR Claw Server with ./start-xr-claw-services.sh --wifi. For the cable mode and development builds see
# docs/agents/headset-deploy.md and tools/deploy-headset.sh.
#
#   bash install-xr-claw-headset.sh [XRClaw-vX.Y.Z.apk]      (without an argument: the one XRClaw-v*.apk in this folder)
set -euo pipefail

die() { echo "install-xr-claw-headset.sh: $*" >&2; exit 1; }
step() { echo "== $*"; }
[ $# -le 1 ] || die "usage: bash install-xr-claw-headset.sh [XRClaw-vX.Y.Z.apk]"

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
listing=$("$ADB" devices)
devices=$(awk 'NR>1 && $2=="device" {print $1}' <<< "$listing")
[ -z "$(awk 'NR>1 && $2=="unauthorized" {print $1}' <<< "$listing")" ] || die "the headset has not allowed USB debugging: put it on and accept 'Allow USB debugging', then run again."
[ -n "$devices" ] || die "no headset on adb: connect the USB-C cable, switch the headset on, turn on developer mode and USB debugging (https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/), and close Meta Quest Link."
[ -n "${ANDROID_SERIAL:-}" ] || [ "$(wc -l <<< "$devices" | tr -d ' ')" = 1 ] || die "several devices attached: set ANDROID_SERIAL to one of: $(echo $devices)"

step "Mac's Wi-Fi address"
host=${XRCLAW_SERVICE_HOST:-}
if [ -z "$host" ]; then
    wifi=$(networksetup -listallhardwareports 2> /dev/null | awk '/Wi-Fi|AirPort/{f=1} f&&/Device:/{print $2; exit}')
    host=$(ipconfig getifaddr "${wifi:-en0}" 2> /dev/null || true)
fi
[[ $host =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "no Wi-Fi address of this Mac: connect it to the network of the headset, or set XRCLAW_SERVICE_HOST=<address>."
echo "$host"

step "OpenClaw Server token"
target=${OPENCLAW_GATEWAY_SSH:-}
if [ -z "$target" ] && [ -n "${GW_USER:-}" ] && [ -n "${GW_HOST:-}" ]; then target=$GW_USER@$GW_HOST${GW_PORT:+:$GW_PORT}; fi
[ -n "$target" ] || target=$(head -n 1 UserSettings/OpenClawGatewaySsh.txt 2> /dev/null || true)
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
printf '{"serviceHost": "%s"}\n' "$host" > "$work/xrclaw.json"
echo "read from $target"

step "Install"
data=/sdcard/Android/data/$app/files
# -g grants the permissions of the manifest, the microphone among them.
"$ADB" install -r -g "$apk" > /dev/null || die "adb install failed."
"$ADB" shell mkdir -p "$data"
"$ADB" push "$work/OpenClawToken.txt" "$data/OpenClawToken.txt" > /dev/null
"$ADB" push "$work/xrclaw.json" "$data/xrclaw.json" > /dev/null
# monkey can hang, so it gets 20 s.
"$ADB" shell monkey -p "$app" -c android.intent.category.LAUNCHER 1 > /dev/null 2>&1 & monkey=$!
for _ in $(seq 20); do kill -0 $monkey 2> /dev/null || break; sleep 1; done
if kill -0 $monkey 2> /dev/null; then kill $monkey; echo "The app did not start by itself: open Library > Unknown Sources > XR Claw in the headset."; else echo "Started."; fi

echo
echo "Done. Start the XR Claw Server in Wi-Fi mode (./start-xr-claw-services.sh --wifi), unplug the cable and put on the headset: Momo greets you."
