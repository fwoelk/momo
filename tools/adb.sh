#!/usr/bin/env bash
# Runs adb from the Unity Android SDK; adb is not on the PATH, and the path is long.
#   tools/adb.sh devices
# Environment: ADB (the executable), UNITY_EDITOR_DIR (the Unity version folder).
. "$(dirname "$0")/unity-env.sh"
exec "$ADB" "$@"
