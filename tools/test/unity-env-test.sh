#!/usr/bin/env bash
# Sources tools/unity-env.sh in a scratch repo: the Editor folder, adb and aapt2 come from ProjectVersion.txt, the
# overrides win, without the Unity SDK an installed adb is used, and a missing version file with no adb stops with a message.
#   tools/test/unity-env-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d); trap 'rm -rf "$scratch"' EXIT
mkdir -p "$scratch/tools" "$scratch/ProjectSettings"
cp "$repo/tools/unity-env.sh" "$scratch/tools/"
printf 'm_EditorVersion: 6000.9.9f1\nm_EditorVersionWithRevision: 6000.9.9f1 (abc)\n' > "$scratch/ProjectSettings/ProjectVersion.txt"
# An Editor folder with two build-tools versions: the highest wins, not the first alphabetically.
for v in 34.0.0 36.0.0; do
    mkdir -p "$scratch/ed/PlaybackEngines/AndroidPlayer/SDK/build-tools/$v"
    : > "$scratch/ed/PlaybackEngines/AndroidPlayer/SDK/build-tools/$v/aapt2"
done

pass=0 fail=0
# check <name> <expected exit> <expected output regex> [VAR=value ...]: prints $editor, $ADB and $AAPT2 after sourcing
check() {
    local name=$1 code=$2 re=$3; shift 3
    local out; out=$(env -u UNITY_EDITOR_DIR -u ADB -u AAPT2 -u ANDROID_HOME UNITY_HUB_DIR="$scratch/hub" HOME="$scratch/home" PATH=/usr/bin:/bin "$@" bash -c '. "$0/tools/unity-env.sh" && echo "$editor $ADB $AAPT2"' "$scratch" 2>&1); local got=$?
    if [ $got = "$code" ] && grep -Eq -- "$re" <<<"$out"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name (exit $got)"; echo "$out" | sed 's/^/    /'; fi
}

check "the Editor folder is the version of ProjectVersion.txt" 0 "^/Applications/Unity/Hub/Editor/6000.9.9f1 " X=1
check "adb is in the Android SDK of that Editor" 0 " /Applications/Unity/Hub/Editor/6000.9.9f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb( |$)" X=1
check "UNITY_EDITOR_DIR overrides the version" 0 "^/x /x/PlaybackEngines/" UNITY_EDITOR_DIR=/x
check "ADB overrides adb" 0 " /my/adb( |$)" ADB=/my/adb
check "aapt2 is the one of the highest build-tools version" 0 "ed/PlaybackEngines/AndroidPlayer/SDK/build-tools/36.0.0/aapt2$" UNITY_EDITOR_DIR="$scratch/ed"
check "AAPT2 overrides aapt2" 0 " /my/aapt2$" UNITY_EDITOR_DIR="$scratch/ed" AAPT2=/my/aapt2
check "an Editor folder without build-tools leaves AAPT2 empty" 0 "adb $" UNITY_EDITOR_DIR=/x
# An adb of the Mac, for a machine without the Unity Android SDK.
mkdir -p "$scratch/bin" "$scratch/android/platform-tools"
printf '#!/bin/sh\n' > "$scratch/bin/adb"; cp "$scratch/bin/adb" "$scratch/android/platform-tools/adb"
chmod +x "$scratch/bin/adb" "$scratch/android/platform-tools/adb"
check "without the Unity SDK, adb on the PATH is used" 0 " $scratch/bin/adb( |$)" PATH="$scratch/bin:/usr/bin:/bin"
check "without the Unity SDK, adb of the Android SDK is used" 0 " $scratch/android/platform-tools/adb( |$)" ANDROID_HOME="$scratch/android"
# The adb of another Unity version in the Hub comes before any other adb: a second adb version restarts the adb server.
for v in 6000.1.0f1 6000.10.0f1; do
    mkdir -p "$scratch/hub/$v/PlaybackEngines/AndroidPlayer/SDK/platform-tools"
    cp "$scratch/bin/adb" "$scratch/hub/$v/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
done
check "without the SDK of the project's Editor, the adb of the highest installed Unity is used" 0 " $scratch/hub/6000.10.0f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb( |$)" PATH="$scratch/bin:/usr/bin:/bin"
check "an explicit UNITY_EDITOR_DIR is not replaced by another adb" 0 " /x/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb( |$)" UNITY_EDITOR_DIR=/x
rm -rf "$scratch/hub"
rm "$scratch/ProjectSettings/ProjectVersion.txt"
check "a missing ProjectVersion.txt is fine when adb is installed" 0 " $scratch/bin/adb( |$)" PATH="$scratch/bin:/usr/bin:/bin"
check "a missing ProjectVersion.txt stops with a message" 1 "Cannot read the Unity version.*set UNITY_EDITOR_DIR" X=1
check "UNITY_EDITOR_DIR needs no ProjectVersion.txt" 0 "^/x " UNITY_EDITOR_DIR=/x

echo "$pass passed, $fail failed"
[ $fail = 0 ]
