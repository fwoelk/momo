#!/usr/bin/env bash
# Reaches the OpenClaw gateway host over the SSH tunnel of start-xr-claw-services.sh (it reuses its control socket).
#   tools/openclaw-server.sh call <method> [json]   calls an OpenClaw Server method and prints its JSON result,
#                                           e.g. call sessions.describe '{"key":"agent:xrclaw:openai-user:xrclaw"}'
#   tools/openclaw-server.sh config [key ...]       prints the config, or the part under the keys,
#                                           e.g. config agents defaults models ollama/qwen3.8:27b
#   tools/openclaw-server.sh check-agents           exits 1 and names the keys where the xrclaw and xrclaw-dev entries differ,
#                                           apart from name, workspace, agentDir and identity.emoji (ADR 0026); 2 when one is missing
#   tools/openclaw-server.sh patch <file.json5>     backs up the config, checks the patch, applies it and prints the diff
#   tools/openclaw-server.sh docs <pattern>         lists the OpenClaw Server's docs that mention the pattern (ignoring case)
#   tools/openclaw-server.sh ws-spy <probe> [msg]   prints live WebSocket frames on xrclaw-probe-<probe> (optional test msg)
#   tools/openclaw-server.sh ssh <command>          runs a command on the OpenClaw Server, with openclaw on its PATH
# See docs/agents/openclaw-server.md.
set -euo pipefail

source "$(dirname "${BASH_SOURCE[0]}")/openclaw-server-ssh.sh"
SOCKET="${TMPDIR:-/tmp}/xrclaw-openclaw-tunnel.sock"
CONFIG='~/.openclaw/openclaw.json'
DOCS='~/.npm-global/lib/node_modules/openclaw/docs'

if ! ssh -S "$SOCKET" -O check "$OPENCLAW_GATEWAY_SSH" 2>/dev/null; then
    echo "No SSH tunnel to the OpenClaw Server: run ./start-xr-claw-services.sh first." >&2
    exit 2
fi

remote() { ssh -o BatchMode=yes -S "$SOCKET" "$OPENCLAW_GATEWAY_SSH" "export PATH=\$HOME/.npm-global/bin:\$PATH; $1"; }

command="${1:-}"
shift || true
case "$command" in
    call)
        params="${2:-}"
        remote "openclaw gateway call $(printf %q "$1") --json --params $(printf %q "${params:-"{}"}")"
        ;;
    config)
        keys=$(printf '%q ' "$@")
        remote "python3 -c 'import json, sys
c = json.load(open(sys.argv[1]))
for k in sys.argv[2:]:
    c = c[int(k)] if isinstance(c, list) else c[k]
print(json.dumps(c, indent=2))' $CONFIG $keys"
        ;;
    check-agents)
        remote "python3 -c 'import json, sys
entries = json.load(open(sys.argv[1]))[\"agents\"][\"entries\"]
if not {\"xrclaw\", \"xrclaw-dev\"} <= set(entries):
    print(\"agents.entries lacks xrclaw or xrclaw-dev\", file=sys.stderr)
    sys.exit(2)
per_agent = (\"name\", \"workspace\", \"agentDir\")
demo, dev = ({k: v for k, v in entries[a].items() if k not in per_agent} for a in (\"xrclaw\", \"xrclaw-dev\"))
for agent in (demo, dev):
    agent.get(\"identity\", {}).pop(\"emoji\", None)   # tells the two agents apart in the Control UI
def diff(a, b, path):
    if isinstance(a, dict) and isinstance(b, dict):
        return [d for k in sorted(set(a) | set(b)) for d in diff(a.get(k), b.get(k), path + [k])]
    return [] if a == b else [\".\".join(path)]
keys = diff(demo, dev, [])
for k in keys:
    print(\"xrclaw and xrclaw-dev differ in\", k)
sys.exit(1 if keys else 0)' $CONFIG"
        ;;
    patch)
        # Objects merge, but arrays and scalars are replaced whole: an array patch must list all its entries.
        backup="$CONFIG.bak-$(date +%Y%m%d-%H%M%S)"
        remote "cat > /tmp/xrclaw-gateway.patch.json5" < "$1"
        remote "set -e
            cp $CONFIG $backup
            openclaw config patch --file /tmp/xrclaw-gateway.patch.json5 --dry-run
            openclaw config patch --file /tmp/xrclaw-gateway.patch.json5
            echo 'Backup: $backup'
            diff <(python3 -m json.tool $backup) <(python3 -m json.tool $CONFIG) || true"
        ;;
    docs)
        remote "cd $DOCS && grep -rli -- $(printf %q "$1") . | sed 's|^\./||'"
        echo "(in $DOCS on the OpenClaw Server; read one with: tools/openclaw-server.sh ssh 'cat $DOCS/<file>')" >&2
        ;;
    ws-spy)
        node "$(dirname "$0")/openclaw-ws-spy.mjs" "$@"
        ;;
    ssh)
        remote "$*"
        ;;
    *)
        sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'
        exit 1
        ;;
esac
