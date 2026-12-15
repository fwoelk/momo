#!/bin/sh
# Copies the persona core and the skills in agent/ to the workspace of an agent on the OpenClaw Server, overwriting it there, and
# commits it in the workspace's git repo (ADR 0011). The two environments have an agent each (ADR 0026): openclaw/xrclaw
# (demo, from a release tag) and openclaw/xrclaw-dev (development, from the working tree). Deploying to one never
# touches the workspace of the other.
#
#   tools/deploy-agent.sh [--force] [--plugin] [--tag <git-tag>] <openclaw/xrclaw | openclaw/xrclaw-dev>
#
# --tag <git-tag>  deploys agent/ and openclaw-plugin/ as they are in the tag; without it, the working tree.
#                  The demo agent only takes a tag.
# --plugin         also deploys the OpenClaw plugin. Both agents share it, and OpenClaw rejects a second plugin
#                  with the same tool name, so a deploy to xrclaw-dev leaves it alone unless asked. A deploy to xrclaw
#                  always deploys it, from the tag, so xrclaw-dev then runs the tag's plugin too.
# --force          deploys even if the persona core was changed in the workspace: it commits those changes there first, so
#                  they stay in the workspace's history.
#
# A missing workspace is created (git init, the .gitignore of the xrclaw workspace). Creating the agent itself is a
# OpenClaw Server config change (docs/agents/openclaw-server.md).
# Leaves the files the agent owns alone: self/SOUL.md (created if missing), MEMORY.md, USER.md, memory/.
# The skills (agent/skills/<name>/SKILL.md, e.g. lesson, ADR 0028) are copied to <workspace>/skills; a skill removed from agent/ stays in the workspace.
# Stops if the persona core was changed in the workspace since the last deploy.
# The plugin in openclaw-plugin/ (ADR 0014) is copied to the OpenClaw Server, built there against its own OpenClaw,
# and reloaded if it is installed, accepting changed capabilities such as new HTTP routes; installing it is a step of
# its own (openclaw-plugin/README.md).
# Needs the SSH tunnel of start-xr-claw-services.sh: it reuses its control socket.
set -e

usage() {
    echo "usage: $0 [--force] [--plugin] [--tag <git-tag>] <openclaw/xrclaw | openclaw/xrclaw-dev>" >&2
    exit 2
}

FORCE=0
PLUGIN=0
TAG=
while [ $# -gt 0 ]; do
    case "$1" in
        --force) FORCE=1 ;;
        --plugin) PLUGIN=1 ;;
        --tag) [ $# -ge 2 ] || usage; TAG="$2"; shift ;;
        -*) usage ;;
        *) break ;;
    esac
    shift
done
[ $# -eq 1 ] || usage
case "$1" in
    openclaw/xrclaw)
        AGENT=xrclaw
        if [ -z "$TAG" ]; then
            echo "The demo agent (openclaw/xrclaw) is deployed from a release tag: use --tag <git-tag>." >&2
            exit 2
        fi
        PLUGIN=1
        ;;
    openclaw/xrclaw-dev) AGENT=xrclaw-dev ;;
    *) usage ;;
esac

source "$(dirname "${BASH_SOURCE[0]}")/openclaw-server-ssh.sh"
WORKSPACES="$OPENCLAW_HOME/openclaw-workspaces"
WORKSPACE="$WORKSPACES/$AGENT"
PLUGIN_DIR="$OPENCLAW_HOME/openclaw-plugins/xrclaw"
SOCKET="${TMPDIR:-/tmp}/xrclaw-openclaw-tunnel.sock"
FILES="SOUL.md IDENTITY.md AGENTS.md skills"

REPO="$(cd "$(dirname "$0")/.." && pwd)"
if [ -n "$TAG" ]; then
    # The tag ends up in the remote shell command, so it may only hold characters that need no quoting.
    case "$TAG" in *[!A-Za-z0-9._/-]*) echo "Tag $TAG has characters other than letters, digits and ._/-." >&2; exit 1 ;; esac
    git -C "$REPO" rev-parse --verify --quiet "refs/tags/$TAG" >/dev/null || { echo "No git tag $TAG." >&2; exit 1; }
    SRC="$(mktemp -d)"
    trap 'rm -rf "$SRC"' EXIT
    # Through a file, as set -e would miss a failing git archive in a pipe.
    git -C "$REPO" archive -o "$SRC/tag.tar" "$TAG" agent openclaw-plugin
    tar -xf "$SRC/tag.tar" -C "$SRC"
    SOURCE="tag $TAG"
else
    SRC="$REPO"
    SOURCE="working tree"
fi

if ! ssh -S "$SOCKET" -O check "$OPENCLAW_GATEWAY_SSH" 2>/dev/null; then
    echo "No SSH tunnel to the OpenClaw Server: run ./start-xr-claw-services.sh first." >&2
    exit 1
fi

# The OpenClaw Server entries of the two agents differ only in name, workspace, agentDir and emoji (ADR 0026); a tool allowed for one
# agent only is easy to miss, so a deploy warns about any other difference and goes on.
if [ -x "$REPO/tools/openclaw-server.sh" ]; then
    status=0
    "$REPO/tools/openclaw-server.sh" check-agents >&2 || status=$?
    case $status in
        0) ;;
        1) echo "Warning: the OpenClaw Server's agents differ (above); make the entries match with tools/openclaw-server.sh patch." >&2 ;;
        *) echo "Warning: could not compare the OpenClaw Server's agents (tools/openclaw-server.sh check-agents exited $status)." >&2 ;;
    esac
fi

tar -C "$SRC/agent" -cf - $FILES | ssh -S "$SOCKET" "$OPENCLAW_GATEWAY_SSH" "
    set -e
    if [ ! -d '$WORKSPACE/.git' ]; then
        mkdir -p '$WORKSPACE'
        cd '$WORKSPACE'
        git init -q
        # Without it, the files the agent owns would land in the workspace's history.
        cp '$WORKSPACES/xrclaw/.gitignore' .gitignore
        git add .gitignore
        git commit -q -m 'Create the workspace'
    fi
    cd '$WORKSPACE'
    if [ -n \"\$(git status --porcelain -- $FILES)\" ]; then
        if [ $FORCE = 0 ]; then
            git diff -- $FILES
            echo 'The persona core was changed in the workspace (see above). Run with --force to overwrite it.' >&2
            exit 1
        fi
        git add $FILES
        git commit -q -m 'Changes made in the workspace'
        git log --oneline -1
    fi
    tar -xf -
    mkdir -p self
    [ -f self/SOUL.md ] || printf '# self/SOUL.md - What Momo has added to itself\n\n_Momo writes this file. See SOUL.md, \"Growing\"._\n' > self/SOUL.md
    git add $FILES self/SOUL.md
    if git diff --cached --quiet; then
        echo 'Persona core unchanged.'
    else
        git commit -q -m 'Deploy the persona core from the XR Claw repository ($SOURCE)'
        git log --oneline -1
    fi
"

if [ $PLUGIN = 1 ]; then
    tar -C "$SRC/openclaw-plugin" --exclude node_modules --exclude dist -cf - . | ssh -S "$SOCKET" "$OPENCLAW_GATEWAY_SSH" "
        set -e
        export PATH=\"\$HOME/.npm-global/bin:\$PATH\"
        mkdir -p '$PLUGIN_DIR'
        cd '$PLUGIN_DIR'
        tar -xf -
        npm install --omit=peer --legacy-peer-deps --no-audit --no-fund --silent
        # The plugin imports the OpenClaw that loads it.
        ln -sfn \"\$(npm root -g)/openclaw\" node_modules/openclaw
        npm run --silent build
        # definePluginEntry plugins (tools + HTTP routes) are verified via unit tests and openclaw plugins doctor;
        # openclaw plugins build --check only supports defineToolPlugin entries.
        npm test --silent
        if openclaw plugins inspect xrclaw >/dev/null 2>&1; then
            openclaw plugins reload xrclaw --accept-capabilities
            openclaw plugins doctor >/dev/null
        else
            echo 'Plugin xrclaw built, but not installed: see openclaw-plugin/README.md.'
        fi
    "
fi
