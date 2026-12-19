#!/usr/bin/env bash
# Removes the XR Claw app of a release from a Meta Quest headset over USB, with the app's data (#324). A single file, like
# install-xr-claw-headset.sh, which it undoes. It uses the adb of the newest Unity Editor under /Applications/Unity/Hub/Editor,
# else the one on the PATH ($ADB overrides both). Without an argument only releases go; the development app
# (de.hawkiel.xrclaw.dev) goes only when it is named: `dev` (#433).
#
#   bash uninstall-xr-claw-headset.sh [vX.Y.Z|dev]      (without an argument: every installed release)
set -euo pipefail

die() { echo "uninstall-xr-claw-headset.sh: $*" >&2; exit 1; }
[ $# -le 1 ] || die "usage: bash uninstall-xr-claw-headset.sh [vX.Y.Z|dev]"
want=
if [ "${1:-}" = dev ]; then
    want=de.hawkiel.xrclaw.dev
elif [ $# = 1 ]; then
    [[ $1 =~ ^v?[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "'$1' is not a version like v0.5.0, or dev."
    want=de.hawkiel.xrclaw.v$(echo "${1#v}" | tr . _)
fi

newest_unity_adb() {
    ls -d "${UNITY_EDITORS_DIR:-/Applications/Unity/Hub/Editor}"/*/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb 2> /dev/null | sort -V | tail -1 || true
}
if [ -n "${ADB:-}" ]; then :
elif [ -x "$(newest_unity_adb)" ]; then ADB=$(newest_unity_adb)
else ADB=$(command -v adb || true)
fi
[ -x "${ADB:-}" ] || die "adb not found. Install Android's Platform-Tools (https://developer.android.com/tools/releases/platform-tools; with Homebrew: brew install --cask android-platform-tools) or the Android Build Support module of Unity, or set ADB."

listing=$("$ADB" devices)
devices=$(awk 'NR>1 && $2=="device" {print $1}' <<< "$listing")
[ -z "$(awk 'NR>1 && $2=="unauthorized" {print $1}' <<< "$listing")" ] || die "the headset has not allowed USB debugging: put it on and accept 'Allow USB debugging', then run again."
[ -n "$devices" ] || die "no headset on adb: connect the USB-C cable, switch the headset on and turn on USB debugging."
[ -n "${ANDROID_SERIAL:-}" ] || [ "$(wc -l <<< "$devices" | tr -d ' ')" = 1 ] || die "several devices attached: set ANDROID_SERIAL to one of: $(echo $devices)"

packages=$("$ADB" shell pm list packages de.hawkiel.xrclaw | tr -d '\r' | sed -n 's/^package://p')
if [ -n "$want" ]; then installed=$(grep -Fx "$want" <<< "$packages" || true)
else installed=$(grep -E '^de\.hawkiel\.xrclaw\.v[0-9]+_[0-9]+_[0-9]+$' <<< "$packages" || true)
fi
[ -n "$installed" ] || die "${want:-no XR Claw release} is not installed on the headset."
for app in $installed; do
    "$ADB" uninstall "$app" > /dev/null || die "adb uninstall $app failed."
    echo "removed $app"
done
