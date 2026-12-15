#!/usr/bin/env bash
# Runs PlayMode tests in a headless Editor (about 2 minutes for all, ~40 s for one class), then prints the counts
# and every test that failed:
#
#   tools/test-headless.sh [--filter <pattern>] [<project-path>]      (default project: the current folder)
#
# Exit code 0: all passed. 6: a test failed. Another code: the run did not finish, for example because another Editor has
# the project open (Unity refuses); the output says why. Starts and ends its own Editor; for a headless Editor that stays
# open, see tools/agent-editor.sh.
#
# Before the run it probes the gateway (127.0.0.1:18789) and the TTS server (127.0.0.1:8100), the defaults of the
# components that some tests create without pointing them at a fake. When one does not answer, the last line says so: the
# tests that need them (AgentVoice, ConversationCoordinator, Qwen) may time out. The line changes no exit code.
# After the run it shuts down the dotnet build servers (MSBuild nodes, compiler server) that the run left idle. That stops
# every build server of this user, also one that a parallel run in another worktree uses: set
# XRCLAW_KEEP_BUILD_SERVERS=1 to leave them.
filter=""
if [ "${1:-}" = "--filter" ]; then
    filter="${2:?usage: tools/test-headless.sh [--filter <pattern>] [<project-path>]}"
    shift 2
fi
project=$(cd "${1:-.}" && pwd)
# An Editor that holds the project makes Unity refuse the run: name it, and who started it (Unity Hub's Editor included).
holder=$(pgrep -f -- "[-]project[Pp]ath $project( |\$)" | head -1)
if [ -n "$holder" ]; then
    echo "An Editor has this project open (PID $holder, started by $(ps -o comm= -p "$(ps -o ppid= -p "$holder" | tr -d ' ')" | sed 's|.*/||')). Close it, or run the tests through it (docs/agents/unity-tests.md)."
    exit 6
fi
# The ports are those of tools/check-wifi.sh and tools/deploy-headset.sh (no shared file holds them): name:port pairs.
unreachable=()
for service in "OpenClaw Server tunnel:18789" "TTS server:8100"; do
    name=${service%:*} port=${service##*:}
    curl -s -o /dev/null --max-time 2 "http://127.0.0.1:$port/" || unreachable+=("$name")
done
# Runs on every exit after this point (also Ctrl-C and kill), keeps the exit code.
shut_down_and_report() {
    [ -n "${XRCLAW_KEEP_BUILD_SERVERS:-}" ] || ! command -v dotnet > /dev/null || dotnet build-server shutdown > /dev/null 2>&1 || true
    if [ "${#unreachable[@]}" -gt 0 ]; then
        joined=""
        for name in "${unreachable[@]}"; do joined="${joined:+$joined, }$name"; done
        echo "unreachable: $joined; tests that need them may time out"
    fi
}
trap shut_down_and_report EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
report="$project/Temp/test-results.xml"
mkdir -p "$project/Temp"
rm -f "$report"

filter_args=()
[ -n "$filter" ] && filter_args=(--filter "$filter")

status=0 summary=0
unity test "$project" --mode PlayMode "${filter_args[@]}" --report-format junit --output "$report" --non-interactive || status=$?
if [ ! -f "$report" ]; then
    echo "The run left no report (unity test exit code $status)."
    exit "$((status == 0 ? 1 : status))"
fi
python3 "$(dirname "${BASH_SOURCE[0]}")/test-summary.py" "$report" || summary=$?
[ "$status" -eq 0 ] || exit "$status"
exit "$summary"
