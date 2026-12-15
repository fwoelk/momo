#!/usr/bin/env bash
# Waits until the headless Editor of a project answers (`"status": "ready"`), and stops waiting when it never will:
#
#   tools/wait-for-editor.sh [<project-path> [<seconds>]]      (default: the current folder, 300 s)
#
# Exit code 0: ready. 1: the Editor is gone (it quits at a compile error, for example a class name used twice), the
# last lines of its log are shown; or it does not compile; or it does not know a command the tools call, the log line
# is shown. 2: not ready within the seconds. Start the Editor first, as in docs/agents/unity-tests.md.
project=$(cd "${1:-.}" && pwd)
limit=${2:-300}
log="$project/Logs/agent-editor.log"

for ((waited = 0; waited < limit; waited += 2)); do
    if unity command editor status --project-path "$project" --result-only 2>/dev/null | grep -q '"status": "ready"'; then
        echo "ready after $waited s"
        exit 0
    fi
    if ! pgrep -f "projectPath $project( |\$)" > /dev/null; then
        echo "The Editor of $project is gone."
        grep -h ": error CS" "$log" 2>/dev/null | sort -u | head -5 || tail -5 "$log" 2>/dev/null
        exit 1
    fi
    if grep -q ": error CS[0-9]*:" "$log" 2>/dev/null; then
        echo "The Editor of $project does not compile:"
        grep -h ": error CS" "$log" | sort -u | head -5
        exit 1
    fi
    if grep -q "ExecuteCommandByName: No command named" "$log" 2>/dev/null; then
        echo "The Editor of $project does not know a command the tools call (a Pipeline package update renames commands):"
        grep -h "No command named" "$log" | sed 's/ Available:.*//' | sort -u | head -3
        exit 1
    fi
    sleep 2
done
echo "The Editor of $project is not ready after $limit s."
exit 2
