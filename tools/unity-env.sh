# Sourced by the tools: sets $editor to the Unity version folder of ProjectSettings/ProjectVersion.txt, so an Editor upgrade
# changes one file, and $ADB and $AAPT2 to the adb and aapt2 of its Android SDK. UNITY_EDITOR_DIR, ADB and AAPT2 override
# them; without that Editor's SDK, $ADB is the adb of another installed Unity, on the PATH or in the Android SDK. $AAPT2 is empty when the SDK has no build-tools; a tool that needs it says so.
if [ -z "${UNITY_EDITOR_DIR:-}" ]; then
    version=$(sed -n 's/^m_EditorVersion: //p' "$(dirname "${BASH_SOURCE[0]}")/../ProjectSettings/ProjectVersion.txt" 2> /dev/null)
fi
editor=${UNITY_EDITOR_DIR:-${version:+/Applications/Unity/Hub/Editor/$version}}
sdk=$editor/PlaybackEngines/AndroidPlayer/SDK
# Without that Editor's Android SDK (e.g. the XR Claw Server package): the adb of the highest Unity in the Hub, else any
# adb installed on this Mac. An explicit UNITY_EDITOR_DIR is taken as it is.
if [ -z "${ADB:-}${UNITY_EDITOR_DIR:-}" ] && [ ! -x "$sdk/platform-tools/adb" ]; then
    ADB=$(ls -d "${UNITY_HUB_DIR:-/Applications/Unity/Hub/Editor}"/*/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb 2> /dev/null | sort -V | tail -1 || true)
    [ -n "$ADB" ] || ADB=$(command -v adb || ls "${ANDROID_HOME:-$HOME/Library/Android/sdk}/platform-tools/adb" 2> /dev/null || true)
fi
[ -n "$editor${ADB:-}" ] || { echo "Cannot read the Unity version from ProjectSettings/ProjectVersion.txt: set UNITY_EDITOR_DIR." >&2; exit 1; }
ADB=${ADB:-$sdk/platform-tools/adb}
# The highest build-tools version, not the first alphabetically: 9.0.0 sorts after 36.0.0 as a string.
aapt2_default=$(ls -d "$sdk"/build-tools/*/aapt2 2> /dev/null | sort -V | tail -1 || true)
AAPT2=${AAPT2:-$aapt2_default}
