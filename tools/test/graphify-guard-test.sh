#!/usr/bin/env bash
# Runs .claude/graphify-guard.sh with a stub graphify: the guard is called for tool calls that mention C# or Python code, not for others.
#   tools/test/graphify-guard-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
printf '#!/bin/sh\necho "guard $*" >> "%s/calls"\ncat > /dev/null\necho "{\\"hook\\": 1}"\n' "$fake" > "$fake/graphify"; chmod +x "$fake/graphify"

pass=0 fail=0
# guard <expect: called|silent> <name> <mode> <json>
guard() {
    local expect=$1 name=$2 mode=$3 json=$4 out
    : > "$fake/calls"
    out=$(printf '%s' "$json" | GRAPHIFY="$fake/graphify" "$repo/.claude/graphify-guard.sh" "$mode")
    local ok=0
    if [ "$expect" = called ]; then grep -q "guard $mode" "$fake/calls" && [ -n "$out" ] && ok=1
    else [ ! -s "$fake/calls" ] && [ -z "$out" ] && ok=1; fi
    if [ $ok = 1 ]; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name (expected $expect)"; fi
}
guard called "reading a C# file"       read   '{"tool_name":"Read","tool_input":{"file_path":"/r/Assets/Scripts/Pipeline.cs"}}'
guard called "reading a Python file"   read   '{"tool_name":"Read","tool_input":{"file_path":"/r/tools/tts/tts_server.py"}}'
guard called "grep over Assets"        search '{"tool_name":"Bash","tool_input":{"command":"grep -rn Pipeline Assets/Scripts"}}'
guard called "grep for a .cs file"     search '{"tool_name":"Grep","tool_input":{"pattern":"class","glob":"*.cs"}}'
guard called "a bare Grep without glob or path" search '{"tool_name":"Grep","tool_input":{"pattern":"Pipeline"}}'
guard silent "reading a doc under Assets"  read   '{"tool_name":"Read","tool_input":{"file_path":"/r/Assets/Notes.md"}}'
guard silent "a commit message that names Assets/" search '{"tool_name":"Bash","tool_input":{"command":"git commit -m \"fix Assets/ thing\""}}'
guard silent "reading a shell script"  read   '{"tool_name":"Read","tool_input":{"file_path":"/r/tools/deploy-headset.sh"}}'
guard silent "reading a doc"           read   '{"tool_name":"Read","tool_input":{"file_path":"/r/docs/agents/headset-deploy.md"}}'
guard silent "a git command"           search '{"tool_name":"Bash","tool_input":{"command":"git log --oneline -3"}}'
guard silent "a glab command"          search '{"tool_name":"Bash","tool_input":{"command":"glab mr view 25"}}'
echo "$pass passed, $fail failed"
[ $fail = 0 ]
