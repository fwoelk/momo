#!/usr/bin/env bash
# Captures one window of DesktopScene in the headless Editor of this folder (tools/agent-editor.sh start), offline, in the states asked
# for: the before/after screenshots of a window (docs/agents/ui-toolkit.md).
#
#   tools/capture-window.sh <window> <out-dir> <shot>=<C# code> [<shot>=<C# code> ...]
#
# <window> is the name of the window's GameObject (ChatWindow, StatusWindow, SettingsWindow). Offline: the scene is opened without
# saving it, and its OpenClawClient and ServiceCheck are turned off before Play mode, so no session of the gateway hears of the run.
# The camera is placed 1.1 m in front of the window. For each shot, in order, the C# code runs in Play mode (`unity command script
# eval`: statements ending in `return "ok";`, no `using var`; `c` is the ConversationCoordinator, `w` the window's Transform), then the
# game view is written to <out-dir>/<shot>.png. Shots build on each other: the states stay as the code left them.
#
# Environment: CAPTURE_SETTLE (seconds between the code of a shot and its capture, default 4), CAPTURE_TRIES (default 60).
set -uo pipefail
project=$(cd "$(dirname "$0")/.." && pwd)
[ $# -ge 3 ] || { sed -n '2,/^set -/{/^set -/!p;}' "$0"; exit 2; }
window=$1; out=$2; shift 2
for shot in "$@"; do
    [[ $shot == ?*=?* ]] || { echo "A shot is <name>=<C# code>: $shot"; exit 2; }
done
settle=${CAPTURE_SETTLE:-4}; tries=${CAPTURE_TRIES:-60}
mkdir -p "$out"

ev() { unity command script eval --project-path "$project" --result-only --no-banner --code "$1" 2> /dev/null; }
prelude="var c = UnityEngine.Object.FindAnyObjectByType<ConversationCoordinator>(); var w = UnityEngine.GameObject.Find(\"$window\")?.transform;"

ev 'UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/DesktopScene.unity");
foreach (var b in UnityEngine.Object.FindObjectsByType<OpenClawClient>(UnityEngine.FindObjectsSortMode.None)) b.enabled = false;
foreach (var b in UnityEngine.Object.FindObjectsByType<ServiceCheck>(UnityEngine.FindObjectsSortMode.None)) b.enabled = false;
return "offline";' | grep -q offline || { echo "The Editor does not answer: tools/agent-editor.sh start."; exit 1; }
unity command editor.playmode start --project-path "$project" --result-only --no-banner > /dev/null 2>&1

found=
for ((i = 0; i < tries; i++)); do
    ev "$prelude return w != null && c != null ? \"found\" : \"no\";" | grep -q found && { found=1; break; }
    sleep 2
done
stop() { unity command editor.playmode stop --project-path "$project" --result-only --no-banner > /dev/null 2>&1; }
[ -n "$found" ] || { stop; echo "No window named $window in Play mode."; exit 1; }
ev "$prelude var cam = UnityEngine.Camera.main.transform; cam.rotation = UnityEngine.Quaternion.LookRotation(w.forward); cam.position = w.position - w.forward * 1.1f; return \"ok\";" > /dev/null

status=0
for shot in "$@"; do
    name=${shot%%=*}; code=${shot#*=}
    result=$(ev "$prelude $code")
    [[ $result == *ok* ]] || { echo "$name: the code did not return \"ok\": $result"; status=1; continue; }
    sleep "$settle"
    unity command editor focus --project-path "$project" --result-only --no-banner > /dev/null 2>&1
    python3 "$project/tools/capture.py" --project-path "$project" "$out/$name.png" > /dev/null && echo "$out/$name.png" || status=1
done
stop
exit $status
