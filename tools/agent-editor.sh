#!/usr/bin/env bash
# The headless Editor of this folder, for test runs and recompiles by an agent in a worktree (docs/agents/unity-tests.md). It never
# touches an Editor that someone else started: it stops only the Editor it started itself, by its process ID.
#
#   tools/agent-editor.sh start       start it and wait until it answers (tools/wait-for-editor.sh)
#   tools/agent-editor.sh recompile   import changed assets (UXML, USS, prefabs), recompile, wait until the reload is over, print the
#                                     compile errors; exit 1 when there are any
#   tools/agent-editor.sh stop        stop it and wait until it is gone
#
# Environment: UNITY (the executable), UNITY_EDITOR_DIR (the Unity version folder).
set -uo pipefail
project=$(cd "$(dirname "$0")/.." && pwd)
. "$(dirname "$0")/unity-env.sh"
UNITY=${UNITY:-$editor/Unity.app/Contents/MacOS/Unity}
poll=${AGENT_EDITOR_POLL:-2}       # seconds between two questions to the Editor
settle=${AGENT_EDITOR_SETTLE:-5}   # seconds the reload of a recompile may take to start

# Editors that hold this project: started by Unity Hub (-projectpath) or by this script (-batchmode -projectPath).
holder() { pgrep -f -- "[-]project[Pp]ath $project( |\$)" | head -1; }
mine() { pgrep -f -- "-batchmode -projectPath $project( |\$)" | head -1; }

case "${1:-}" in
    start)
        if pid=$(holder) && [ -n "$pid" ]; then
            echo "An Editor has this project open already (PID $pid, started by $(ps -o comm= -p "$(ps -o ppid= -p "$pid" | tr -d ' ')" | sed 's|.*/||'))."
            exit 1
        fi
        mkdir -p "$project/Logs"
        nohup "$UNITY" -batchmode -projectPath "$project" -logFile "$project/Logs/agent-editor.log" > /dev/null 2>&1 &
        sleep 2
        exec "$project/tools/wait-for-editor.sh" "$project" ;;
    recompile)
        # A headless Editor does not notice edited files by itself: without the refresh it goes on drawing the old UXML and USS.
        unity command --project-path "$project" script eval --code 'UnityEditor.AssetDatabase.Refresh(); return "ok";' > /dev/null 2>&1 \
            || { echo "The Editor does not answer: tools/agent-editor.sh start (or stop, then start, if it hangs)."; exit 1; }
        unity command --project-path "$project" script recompile > /dev/null 2>&1 || { echo "The Editor does not answer: tools/agent-editor.sh start."; exit 1; }
        sleep "$settle"
        # "idle" and "up_to_date" are finished recompiles too: without changes there is nothing to compile.
        finished() { [[ $1 == *'"status": "completed"'* || $1 == *'"status": "idle"'* || $1 == *'"status": "up_to_date"'* ]]; }
        for ((i = 0; i < 90; i++)); do
            status=$(unity command --project-path "$project" script recompile_status --result-only 2> /dev/null)
            ready=$(unity command --project-path "$project" editor status --result-only 2> /dev/null | grep -c '"status": "ready"')
            finished "$status" && [ "$ready" = 1 ] && break
            sleep "$poll"
        done
        finished "$status" || { echo "The recompile did not finish (last status: ${status:-no answer}). If the Editor hangs: tools/agent-editor.sh stop, then start."; exit 1; }
        if [[ $status == *'"failed": false'* ]]; then echo "Compiled."; exit 0; fi
        printf '%s' "$status" | python3 -c 'import sys,json; [print(e) for e in json.load(sys.stdin).get("errors", [])]'
        exit 1 ;;
    stop)
        pid=$(mine)
        if [ -z "$pid" ]; then
            other=$(holder)
            [ -z "$other" ] && echo "No headless Editor of this folder is running." || echo "The Editor with PID $other was not started by this script; not touching it."
            exit 0
        fi
        kill "$pid"
        for ((i = 0; i < 30; i++)); do
            if ! kill -0 "$pid" 2> /dev/null; then
                # Its asset import workers can outlive it (their parent is launchd then) and would still hold the project: stop them too.
                pkill -f -- "-parentPid $pid( |\$)" 2> /dev/null
                echo "Stopped (PID $pid)."; exit 0
            fi
            sleep 1
        done
        echo "PID $pid is still running after 30 s."; exit 1 ;;
    *) sed -n '2,/^set -/{/^set -/!p;}' "$0"; exit 2 ;;
esac
