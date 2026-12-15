#!/bin/sh
# Compacts the session of the XR Claw client with an agent: compact-session.sh <agent>. The cron job that install.sh
# adds for each agent runs it every night (#390). "Already compacted" (nothing new to summarize) and "not found" (the client has not
# talked to the agent yet) are no failures; any other error is, with the exit code of OpenClaw.
set -u
agent=${1:?usage: compact-session.sh <agent>}

out=$(openclaw sessions compact "agent:$agent:openai-user:xrclaw" --agent "$agent" --json 2>&1)
code=$?
printf '%s\n' "$out"
[ "$code" -eq 0 ] && exit 0
case "$out" in
    *"Already compacted"* | *"Session "*" not found"*) exit 0 ;;
esac
exit "$code"
