#!/usr/bin/env bash
# Runs tools/openclaw-server.sh against a stub ssh that records its arguments: the tunnel check and the remote command go to the
# gateway named by OPENCLAW_GATEWAY_SSH (#324, ADR 0030); without it the script stops and names the setting.
#   tools/test/openclaw-server-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
mkdir -p "$fake/bin" "$fake/repo/tools"
cp "$repo/tools/openclaw-server.sh" "$repo/tools/openclaw-server-ssh.sh" "$fake/repo/tools/"
printf '#!/bin/sh\necho "$*" >> "%s/ssh.args"\nexit 0\n' "$fake" > "$fake/bin/ssh"
chmod +x "$fake/bin/ssh"
export OPENCLAW_GATEWAY_SSH="test@gateway.example"

pass=0 fail=0
assert() { local name=$1; shift; if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi; }

targets_the_configured_gateway() {
    : > "$fake/ssh.args"
    PATH="$fake/bin:$PATH" "$fake/repo/tools/openclaw-server.sh" ssh true > /dev/null 2>&1 &&
        grep -q 'test@gateway.example' "$fake/ssh.args" && ! grep -q '159\.195' "$fake/ssh.args"
}
stops_without_a_target() {
    : > "$fake/ssh.args"
    ( unset OPENCLAW_GATEWAY_SSH; PATH="$fake/bin:$PATH" "$fake/repo/tools/openclaw-server.sh" ssh true > "$fake/out" 2>&1 )
    [ $? = 1 ] && grep -q OPENCLAW_GATEWAY_SSH "$fake/out" && [ ! -s "$fake/ssh.args" ]
}
assert "ssh goes to the configured gateway" targets_the_configured_gateway
assert "no gateway target: stops, names the setting, runs no ssh" stops_without_a_target

echo "$pass passed, $fail failed"; [ "$fail" = 0 ]
