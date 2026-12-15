#!/usr/bin/env bash
# Runs tools/deploy-agent.sh against a scratch git repo with a stub ssh that records what it is sent.
#   tools/test/deploy-agent-test.sh
set -euo pipefail
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT

pass=0 fail=0

assert() {
    local name=$1; shift
    if "$@"; then
        pass=$((pass+1))
        echo "ok   $name"
    else
        fail=$((fail+1))
        echo "FAIL: $name"
    fi
}

# A scratch repo: the persona says "v1" at the tag v1, "working tree" after it.
mkdir -p "$scratch/repo/tools" "$scratch/repo/agent" "$scratch/repo/openclaw-plugin" "$scratch/bin"
cp "$repo/tools/deploy-agent.sh" "$repo/tools/openclaw-server-ssh.sh" "$scratch/repo/tools/"; export OPENCLAW_GATEWAY_SSH=test@gateway.example
for f in SOUL.md IDENTITY.md AGENTS.md; do echo "v1" > "$scratch/repo/agent/$f"; done
echo "plugin v1" > "$scratch/repo/openclaw-plugin/package.json"
git -C "$scratch/repo" init -q -b main
git -C "$scratch/repo" config user.email "test@example.com"
git -C "$scratch/repo" config user.name "Test"
git -C "$scratch/repo" add -A
git -C "$scratch/repo" commit -q -m "v1"
git -C "$scratch/repo" tag v1
# A stub of tools/openclaw-server.sh: check-agents exits with $CHECK_AGENTS (0 when unset).
printf '#!/bin/sh\nexit "${CHECK_AGENTS:-0}"\n' > "$scratch/repo/tools/openclaw-server.sh"
chmod +x "$scratch/repo/tools/openclaw-server.sh"
echo "working tree" > "$scratch/repo/agent/SOUL.md"
echo "plugin working tree" > "$scratch/repo/openclaw-plugin/package.json"

# Stub ssh: succeeds for the tunnel check, logs the command, keeps what it gets on stdin.
cat > "$scratch/bin/ssh" <<'STUB'
#!/bin/sh
case "$*" in *"-O check"*) exit 0 ;; esac
echo "$*" >> "$STUB_LOG"
n=$(ls "$STUB_STDIN" | wc -l | tr -d ' ')
cat > "$STUB_STDIN/$((n + 1))"
STUB
chmod +x "$scratch/bin/ssh"

# deploy <args...>: runs the script, leaves its output in $out, the ssh log in $scratch/log and the stdin of the
# ssh calls in $scratch/stdin/<n>; returns the script's exit status.
deploy() {
    rm -rf "$scratch/stdin" "$scratch/log"; mkdir "$scratch/stdin"; : > "$scratch/log"
    STUB_LOG="$scratch/log" STUB_STDIN="$scratch/stdin" PATH="$scratch/bin:$PATH" \
        "$scratch/repo/tools/deploy-agent.sh" "$@" > "$scratch/out" 2>&1
}
persona() { tar -xOf "$scratch/stdin/1" "$1"; }
uses() { grep -qF -- "$1" "$scratch/log"; }

# refused <args...>: the script fails and sends nothing to the gateway.
refused() { ! deploy "$@" && [ ! -s "$scratch/log" ]; }
assert "no agent: usage error" refused
assert "unknown agent: refused" refused openclaw/other
assert "working tree to demo: refused" refused openclaw/xrclaw
assert "unknown tag: refused" refused --tag v9 openclaw/xrclaw-dev
git -C "$scratch/repo" tag "v1';x" v1
assert "tag with a quote: refused" refused --tag "v1';x" openclaw/xrclaw-dev

deploy openclaw/xrclaw-dev
assert "dev from the working tree: persona is the working tree" [ "$(persona SOUL.md)" = "working tree" ]
assert "dev: workspace is xrclaw-dev" uses "cd '/home/test/openclaw-workspaces/xrclaw-dev'"
assert "dev: xrclaw workspace untouched" bash -c "! grep -qF \"cd '/home/test/openclaw-workspaces/xrclaw'\" '$scratch/log'"
assert "dev: plugin not deployed" [ ! -e "$scratch/stdin/2" ]

deploy --plugin openclaw/xrclaw-dev
assert "dev --plugin: plugin deployed from the working tree" [ "$(tar -xOf "$scratch/stdin/2" ./package.json)" = "plugin working tree" ]
assert "dev --plugin: reloads with --accept-capabilities" uses "openclaw plugins reload xrclaw --accept-capabilities"

deploy --tag v1 openclaw/xrclaw-dev
assert "dev --tag: persona is the tag, not the working tree" [ "$(persona SOUL.md)" = "v1" ]
assert "dev --tag: plugin not deployed" [ ! -e "$scratch/stdin/2" ]

deploy --tag v1 openclaw/xrclaw
assert "demo --tag: persona is the tag" [ "$(persona SOUL.md)" = "v1" ]
assert "demo --tag: workspace is xrclaw" uses "cd '/home/test/openclaw-workspaces/xrclaw'"
assert "demo --tag: xrclaw-dev workspace untouched" bash -c "! grep -qF 'openclaw-workspaces/xrclaw-dev' '$scratch/log'"
assert "demo --tag: plugin deployed from the tag" [ "$(tar -xOf "$scratch/stdin/2" ./package.json)" = "plugin v1" ]

CHECK_AGENTS=1 deploy openclaw/xrclaw-dev
assert "agents that differ: warns" grep -q "agents differ" "$scratch/out"
assert "... and still deploys" [ "$(persona SOUL.md)" = "working tree" ]
CHECK_AGENTS=2 deploy openclaw/xrclaw-dev
assert "check-agents fails: says it could not compare" grep -q "could not compare" "$scratch/out"
deploy openclaw/xrclaw-dev
assert "agents that match: no warning" bash -c "! grep -qi 'agents' '$scratch/out'"

# The gateway is the one named by OPENCLAW_GATEWAY_SSH, never a host of the script's own (#324, ADR 0030).
deploy openclaw/xrclaw-dev
assert "ssh goes to the configured gateway" uses "test@gateway.example"
assert "no host of our own in the ssh calls" bash -c "! grep -q '159\\.195' '$scratch/log'"
refused_without_a_target() { ( unset OPENCLAW_GATEWAY_SSH; refused openclaw/xrclaw-dev ) && grep -q OPENCLAW_GATEWAY_SSH "$scratch/out"; }
assert "no gateway target: refused, names the setting, sends nothing" refused_without_a_target

echo "$pass passed, $fail failed"
[ $fail = 0 ]
