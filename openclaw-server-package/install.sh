#!/usr/bin/env bash
# Configures an installed OpenClaw for XR Claw (ADR 0030): a rootless Podman sandbox, the xrclaw plugin and the persona
# core, as a systemd user service that listens on loopback only. It sets up the agent twice (ADR 0026): xrclaw for demo
# builds and xrclaw-dev for the Editor and dev builds, in workspaces of their own.
#
#   ./install.sh
#
# Run it as the user who installed OpenClaw, not as root. OpenClaw and Podman must be there already:
#   curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version 2026.10.10 --no-prompt --no-onboard
# The model endpoint comes from the environment, or is asked for on a terminal; its type (Ollama, the Anthropic API,
# at api.anthropic.com or at a third-party provider, or the OpenAI API) is detected from what it answers, and the model
# is chosen from the list it offers. The script prints which variable it took a value from, never the value.
#   XRCLAW_MODEL_URL      base URL, e.g. https://host/v1, http://host:11434, https://host/anthropic
#                         (else OPENAI_BASE_URL, else OLLAMA_HOST, else https://api.anthropic.com when ANTHROPIC_API_KEY is set)
#   XRCLAW_MODEL_API_KEY  its key (else OPENAI_API_KEY with OPENAI_BASE_URL, ANTHROPIC_API_KEY with api.anthropic.com)
#   XRCLAW_MODEL          <prefix>/<model> as the endpoint lists it: ollama/..., anthropic/... (api.anthropic.com), site/...
#   XRCLAW_THINKING       the thinking level of both agents: off (default), minimal, low, medium, high, xhigh, adaptive, max, ultra
#   XRCLAW_MODEL_FALLBACKS  models to try when the model fails, as XRCLAW_MODEL, comma separated, from the same endpoint (default: none)
#   XRCLAW_CRON_TZ        the timezone of the nightly compaction at 03:00 (default: the timezone of this server)
# A config that already has other settings keeps them; the script adds the two agents and what else is missing.
# Running it again upgrades the plugin and the persona core and keeps the config, the token, the provider keys and the
# files the agent owns (self/SOUL.md, MEMORY.md, USER.md, memory/); it needs no provider settings then. The tool
# allowlists of the agents follow the plugin (a tool the new plugin brings is added to them), and settings of the
# template that the config lacks are added: the dev agent, the bootstrap limit, the hook that loads self/SOUL.md.
set -euo pipefail

OPENCLAW_VERSION=2026.10.10
SANDBOX_IMAGE=openclaw-sandbox:bookworm-slim
PORT=18789
HERE="$(cd "$(dirname "$0")" && pwd)"
INSTALL_OPENCLAW="curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version $OPENCLAW_VERSION --no-prompt --no-onboard"

STEP=Checks DIED= PATCH= MODELS_FILE=
die() { DIED=1; printf '\n*** Installation failed: %s ***\n' "$*" >&2; exit 1; }
step() { STEP=$*; echo "==> $*"; }
# Whatever stops the script says so at the end: die names the cause and the fix; anything else names the step.
on_exit() {
    local status=$?
    [ -z "$PATCH" ] || rm -f "$PATCH"
    [ -z "$MODELS_FILE" ] || rm -f "$MODELS_FILE"
    { [ "$status" != 0 ] && [ -z "$DIED" ]; } || return 0
    printf '\n*** Installation failed at step "%s" (exit code %s). ***\n' "$STEP" "$status" >&2
    printf 'What to do: the error above names the cause (often too little free disk, no internet access or a proxy). Fix it, then run install.sh again: it keeps what is done and goes on.\n' >&2
}
trap on_exit EXIT

[ $# = 0 ] || die "usage: install.sh (it takes no arguments)."
[ "$(id -u)" != 0 ] || die "run it as the user who installed OpenClaw, not as root."
export PATH="$HOME/.npm-global/bin:$PATH"

# Checks first, so a refusal leaves nothing half installed.
[ "$(uname -s)" = Linux ] || die "this installer is for Linux (Ubuntu 24.04 or newer on x86_64)."
os_id=$(. "${XRCLAW_OS_RELEASE:-/etc/os-release}" 2> /dev/null && echo "${ID:-}-${VERSION_ID:-}")
untested=
case "$os_id" in
    ubuntu-24.* | ubuntu-2[5-9].* | ubuntu-[3-9][0-9].*) ;;
    *) untested="not Ubuntu 24.04 or newer (${os_id:-unknown})" ;;
esac
[ "$(uname -m)" = x86_64 ] || untested="${untested:+$untested, }$(uname -m), not x86_64"
[ -z "$untested" ] || echo "Warning: untested system: $untested. The installer is tested on Ubuntu 24.04 or newer on x86_64. Going on." >&2
free_kb=$(df -Pk "$HOME" 2> /dev/null | awk 'NR == 2 {print $4}')
[ "${free_kb:-0}" -ge 3000000 ] ||
    die "only $(( ${free_kb:-0} / 1024 )) MB of free disk in $HOME, the install needs 3 GB. Free disk space, then run install.sh again."
installed=$(openclaw --version 2> /dev/null) || die "OpenClaw is missing. Install it with: $INSTALL_OPENCLAW"
case "$installed" in
    *"OpenClaw $OPENCLAW_VERSION"*) ;;
    *) die "found $installed, but XR Claw needs OpenClaw $OPENCLAW_VERSION. Install it with: $INSTALL_OPENCLAW" ;;
esac
ROOTLESS=$(podman info --format '{{.Host.Security.Rootless}}' 2>&1) || true
[ "$ROOTLESS" = true ] || [ "$(printf '%s\n' "$ROOTLESS" | tail -n 1)" = true ] ||
    die "Podman is missing or not rootless: the sandbox must run rootless. Podman says: $(printf '%s' "$ROOTLESS" | tail -n 3)"
# So the service keeps running after the logout.
loginctl enable-linger "$(id -un)" 2> /dev/null || sudo loginctl enable-linger "$(id -un)"

STATE="$HOME/.openclaw"
CONFIG="$STATE/openclaw.json"
# MODE: full (no config yet), add (a config without the agent xrclaw) or update (it has it).
MODE=full
if [ -f "$CONFIG" ]; then
    MODE=$(python3 -I - "$CONFIG" << 'PY'
import json, sys
config = json.load(open(sys.argv[1]))
gateway = config.get("gateway", {})
if gateway.get("bind", "loopback") != "loopback" or gateway.get("auth", {}).get("mode", "token") != "token":
    print("exposed")
else:
    print("update" if "xrclaw" in config.get("agents", {}).get("entries", {}) else "add")
PY
    ) || die "cannot read $CONFIG (see above)."
    [ "$MODE" != exposed ] ||
        die "$CONFIG does not listen on loopback with token auth only. XR Claw needs gateway.bind loopback and gateway.auth.mode token: change them, then run install.sh again."
fi

# The model endpoint, for agents that are new: base URL and API key from the environment, else asked for on a terminal;
# its type detected from what it answers; the model from its list.
ask() {  # ask <variable> <prompt> [silent]
    local name=$1 prompt=$2
    [ -n "${!name:-}" ] && return 0
    [ -t 0 ] || die "$name is not set (and there is no terminal to ask on). See the top of install.sh."
    if [ "${3:-}" = silent ]; then read -r -s -p "$prompt: " "$name"; echo; else read -r -p "$prompt: " "$name"; fi
}
# choose <variable> <title> <option...>: a numbered list on the terminal, asked again until a number of the list is given.
choose() {
    local name=$1 title=$2 i reply; shift 2
    [ -n "${!name:-}" ] && return 0
    [ -t 0 ] || die "$name is not set (and there is no terminal to ask on). See the top of install.sh."
    echo "$title:"
    for i in $(seq $#); do echo "  $i) ${!i}"; done
    while :; do
        read -r -p "Number (1-$#): " reply
        if [[ "$reply" =~ ^[0-9]+$ ]] && [ "$reply" -ge 1 ] && [ "$reply" -le $# ]; then
            printf -v "$name" '%s' "${!reply}"; export "${name?}"; return 0
        fi
        echo "install.sh: $reply is not a number from 1 to $#." >&2
    done
}
# from_env <variable...>: the name of the first variable that is set, so the value comes from there; empty if none is.
from_env() { local v; for v in "$@"; do [ -z "${!v:-}" ] || { echo "$v"; return 0; }; done; }
# endpoint_url: MODEL_URL (and URL_FROM, the variable it came from) from the environment, else asked for.
endpoint_url() {
    URL_FROM=$(from_env XRCLAW_MODEL_URL OPENAI_BASE_URL OLLAMA_HOST)
    if [ -n "$URL_FROM" ]; then
        MODEL_URL=${!URL_FROM}; echo "Base URL: from $URL_FROM"
    elif [ -n "${ANTHROPIC_API_KEY:-}" ]; then
        URL_FROM=ANTHROPIC_API_KEY MODEL_URL=https://api.anthropic.com; echo "Base URL: $MODEL_URL (as ANTHROPIC_API_KEY is set)"
    else
        [ -t 0 ] || die "no model endpoint: set XRCLAW_MODEL_URL (and XRCLAW_MODEL_API_KEY), or OPENAI_BASE_URL, OLLAMA_HOST or ANTHROPIC_API_KEY. See the top of install.sh."
        MODEL_URL=; ask MODEL_URL "Base URL of the model endpoint (or set XRCLAW_MODEL_URL), e.g. https://host/v1, http://host:11434"
    fi
    case "$MODEL_URL" in http://* | https://*) ;; *) MODEL_URL="http://$MODEL_URL" ;; esac   # OLLAMA_HOST may lack one
    MODEL_URL=${MODEL_URL%/}
}
# endpoint_key: MODEL_KEY from XRCLAW_MODEL_API_KEY, else from the key variable that goes with the URL's variable, else asked.
endpoint_key() {
    local key_from
    case "$URL_FROM" in
        OPENAI_BASE_URL) key_from=$(from_env XRCLAW_MODEL_API_KEY OPENAI_API_KEY) ;;
        ANTHROPIC_API_KEY) key_from=$(from_env XRCLAW_MODEL_API_KEY ANTHROPIC_API_KEY) ;;
        *) key_from=$(from_env XRCLAW_MODEL_API_KEY) ;;
    esac
    if [ -n "$key_from" ]; then
        MODEL_KEY=${!key_from}; echo "API key: from $key_from"
    elif [ ! -t 0 ]; then
        MODEL_KEY=   # no terminal and no key variable: an endpoint that needs none
    else
        MODEL_KEY=; ask MODEL_KEY "API key (or set XRCLAW_MODEL_API_KEY; empty if the endpoint needs none)" silent
    fi
}
# fetch <url> [key]: the answer of a GET, the key in the headers of both APIs, on stdin (never in the process list).
fetch() {
    local headers=
    [ -z "${2:-}" ] || headers="Authorization: Bearer $2"$'\n'"x-api-key: $2"$'\n'"anthropic-version: 2023-06-01"
    printf '%s\n' "$headers" | curl -fsS --max-time 20 -H @- "$1" 2>&1
}
# detect: the endpoint's type from what it answers: Ollama's /api/tags, else a model list of the Anthropic API (its
# entries have "type": "model") or of the OpenAI API. Sets ENDPOINT (ollama | anthropic | anthropic-compatible |
# openai-compatible), MODEL_PREFIX, MODEL_URL (the base OpenClaw needs) and MODELS (sorted, with the prefix).
detect() {
    local body url base kind error
    base=${MODEL_URL%/v1}
    if body=$(fetch "$base/api/tags") && MODELS=$(model_ids ollama "$body"); then
        ENDPOINT=ollama MODEL_PREFIX=ollama MODEL_URL=$base; return 0
    fi
    endpoint_key
    for url in $([ "$base" = "$MODEL_URL" ] && echo "$MODEL_URL/v1/models") "$MODEL_URL/models"; do
        if body=$(fetch "$url" "$MODEL_KEY") && kind=$(python3 -I -c 'import json,sys
d = json.loads(sys.argv[1]).get("data") or []
print("anthropic" if d and d[0].get("type") == "model" else "openai")' "$body" 2> /dev/null); then
            if [ "$kind" = anthropic ]; then
                MODEL_URL=${url%/models}; MODEL_URL=${MODEL_URL%/v1}
                case "$MODEL_URL" in https://api.anthropic.com) ENDPOINT=anthropic MODEL_PREFIX=anthropic ;;
                    *) ENDPOINT=anthropic-compatible MODEL_PREFIX=site ;; esac
            else
                ENDPOINT=openai-compatible MODEL_PREFIX=site MODEL_URL=${url%/models}
            fi
            MODELS=$(model_ids "$MODEL_PREFIX" "$body") && { printf '%s' "$body" > "$MODELS_FILE"; return 0; }
            error="the answer holds no models"
        else
            error=$body
        fi
    done
    echo "install.sh: cannot use $MODEL_URL: $(printf '%s' "$error" | tr '\n' ' ' | cut -c1-300)" >&2
    return 1
}
model_ids() {  # model_ids <prefix> <answer>: the model ids of an answer, sorted, with the prefix; fails without any
    python3 -I -c 'import json, sys
d = json.loads(sys.argv[2])
ids = sorted(sys.argv[1] + "/" + i for i in (m.get("id") or m.get("name") for m in d.get("data", d.get("models", []))) if i)
assert ids
print("\n".join(ids))' "$1" "$2" 2> /dev/null
}
if [ "$MODE" != update ]; then
    MODELS_FILE=$(mktemp)   # the model list of the endpoint, for what it reports of the model
    # The thinking level of the agents (#390): off unless set.
    XRCLAW_THINKING=${XRCLAW_THINKING:-off}
    case " off minimal low medium high xhigh adaptive max ultra " in
        *" $XRCLAW_THINKING "*) ;;
        *) die "XRCLAW_THINKING=$XRCLAW_THINKING is not a thinking level: use one of off, minimal, low, medium, high, xhigh, adaptive, max, ultra." ;;
    esac
    endpoint_url
    until detect; do  # a wrong URL or key: detect said why; on a terminal, ask for both again
        [ -t 0 ] || die "the model endpoint cannot be used (see above). Check XRCLAW_MODEL_URL and XRCLAW_MODEL_API_KEY, then run install.sh again."
        unset XRCLAW_MODEL_URL OPENAI_BASE_URL OLLAMA_HOST ANTHROPIC_API_KEY XRCLAW_MODEL_API_KEY OPENAI_API_KEY
        endpoint_url
    done
    echo "Endpoint type: $ENDPOINT (detected)"
    if [ -n "${XRCLAW_MODEL:-}" ]; then
        [ "${XRCLAW_MODEL%%/*}" = "$MODEL_PREFIX" ] ||
            die "XRCLAW_MODEL=$XRCLAW_MODEL does not fit the endpoint ($ENDPOINT): use $MODEL_PREFIX/<model>, e.g. $(head -n 1 <<< "$MODELS")."
    else
        [ -t 0 ] || die "XRCLAW_MODEL is not set (and there is no terminal to ask on). The endpoint offers: $(tr '\n' ' ' <<< "$MODELS")"
        model_list=(); while IFS= read -r m; do model_list+=("$m"); done <<< "$MODELS"
        choose XRCLAW_MODEL "Model" "${model_list[@]}"
    fi
    # Fallback models, from the models of the same endpoint.
    for fallback in $(tr ',' ' ' <<< "${XRCLAW_MODEL_FALLBACKS:-}"); do
        grep -qxF -- "$fallback" <<< "$MODELS" ||
            die "XRCLAW_MODEL_FALLBACKS has $fallback, which the endpoint does not list. It offers: $(tr '\n' ' ' <<< "$MODELS")"
    done
    export ENDPOINT MODEL_URL XRCLAW_MODEL XRCLAW_THINKING XRCLAW_MODEL_FALLBACKS="${XRCLAW_MODEL_FALLBACKS:-}"
fi

step "Sandbox image $SANDBOX_IMAGE"
if ! podman image inspect "$SANDBOX_IMAGE" > /dev/null 2>&1; then
    podman build -t "$SANDBOX_IMAGE" - << 'DOCKERFILE'
FROM debian:bookworm-slim
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
  bash ca-certificates curl git jq python3 ripgrep \
  && rm -rf /var/lib/apt/lists/*
RUN useradd --create-home --shell /bin/bash sandbox
USER sandbox
WORKDIR /home/sandbox
CMD ["sleep", "infinity"]
DOCKERFILE
fi

step "Plugin xrclaw"
PLUGIN_DIR="$HOME/openclaw-plugins/xrclaw"
mkdir -p "$PLUGIN_DIR"
(cd "$HERE/openclaw-plugin" && tar --exclude node_modules --exclude dist -cf - .) | tar -xf - -C "$PLUGIN_DIR"
(
    cd "$PLUGIN_DIR"
    npm install --omit=peer --legacy-peer-deps --no-audit --no-fund --loglevel=error
    mkdir -p node_modules
    # The plugin imports the OpenClaw that loads it: in ~/.npm-global, else in the system's npm folder.
    OPENCLAW_DIR="$(npm root -g --prefix "$HOME/.npm-global")/openclaw"
    [ -d "$OPENCLAW_DIR" ] || OPENCLAW_DIR="$(npm root -g)/openclaw"
    ln -sfn "$OPENCLAW_DIR" node_modules/openclaw
    npm run --silent build
    npm test --silent
)

[ "$MODE" != full ] || { step "Baseline config"; openclaw setup --baseline --skip-bootstrap > /dev/null; }
# The web search provider of the template (parallel-free) is an official external plugin.
openclaw plugins inspect parallel > /dev/null 2>&1 || openclaw plugins install @openclaw/parallel-plugin
if openclaw plugins inspect xrclaw > /dev/null 2>&1; then
    openclaw plugins reload xrclaw --accept-capabilities
else
    openclaw plugins install --link --force --accept-capabilities "$PLUGIN_DIR"
fi

# render_patch full|add|tools <file>: the config patch. "full" is the template with the settings filled in, for a new
# config; "add" is what of it an existing config lacks; "tools" is for a config that has the agent: the tool allowlists
# from the plugin manifest and the template settings it lacks. Nothing is written when the config has all of it.
render_patch() {
    python3 -I - "$HERE/openclaw.template.json" "$HERE/openclaw-plugin/openclaw.plugin.json" "$2" "${TOKEN:-}" "$HOME" "$1" "$CONFIG" "$MODELS_FILE" << 'PY'
import json, os, sys
template, manifest, out, token, home, mode, config_path, models_file = sys.argv[1:9]
plugin_tools = json.load(open(manifest))["contracts"]["tools"]
# No skill_workshop: OpenClaw gives it to no sandboxed run, and the agents run sandboxed (sandbox.mode all).
lists = {"__TOOLS__": ["group:web", "group:runtime"] + plugin_tools, "__SANDBOX_TOOLS__": ["group:web"] + plugin_tools}
def dev_agent(demo):
    # The dev agent (ADR 0026): the demo agent xrclaw in its own workspace and agent folder.
    dev = json.loads(json.dumps(demo))
    dev.update(name="xrclaw-dev", workspace=home + "/openclaw-workspaces/xrclaw-dev", agentDir=home + "/.openclaw/agents/xrclaw-dev")
    return dev
if mode == "tools":
    # An existing config keeps everything but the tool allowlists, which follow the plugin, and gains the dev agent
    # when it has none. No patch when nothing differs.
    live = json.load(open(config_path))["agents"]["entries"]
    patch = {} if "xrclaw-dev" in live else {"xrclaw-dev": dev_agent(live["xrclaw"])}
    for agent in ("xrclaw", "xrclaw-dev"):
        tools = (patch.get(agent) or live[agent]).setdefault("tools", {})
        if tools.get("alsoAllow") == lists["__TOOLS__"] and tools.get("sandbox", {}).get("tools", {}).get("alsoAllow") == lists["__SANDBOX_TOOLS__"]:
            continue
        target = patch[agent]["tools"] if agent in patch else patch.setdefault(agent, {}).setdefault("tools", {})
        target["alsoAllow"] = lists["__TOOLS__"]
        target.setdefault("sandbox", {}).setdefault("tools", {})["alsoAllow"] = lists["__SANDBOX_TOOLS__"]
    out_patch = {"agents": {"entries": patch}} if patch else {}
    # Settings of the template that a config from an earlier package lacks: the bootstrap limit (a higher one stays)
    # and the hook that loads self/SOUL.md.
    whole = json.load(open(config_path)); t = json.load(open(template))
    wanted = t["agents"]["defaults"]["bootstrapMaxChars"]
    if whole.get("agents", {}).get("defaults", {}).get("bootstrapMaxChars", 0) < wanted:
        out_patch.setdefault("agents", {})["defaults"] = {"bootstrapMaxChars": wanted}
    if "bootstrap-extra-files" not in whole.get("hooks", {}).get("internal", {}).get("entries", {}):
        out_patch["hooks"] = t["hooks"]
    if out_patch:
        json.dump(out_patch, open(out, "w"))
    sys.exit(0)
values = {"__GATEWAY_TOKEN__": token, "__HOME__": home, "__SANDBOX_BACKEND__": "podman", "__MODEL__": os.environ["XRCLAW_MODEL"], "__THINKING__": os.environ["XRCLAW_THINKING"]}
def fill(node):
    if isinstance(node, dict):
        return {k: fill(v) for k, v in node.items()}
    if isinstance(node, list):
        return [fill(v) for v in node]
    if isinstance(node, str):
        if node in lists:
            return lists[node]
        for placeholder, value in values.items():
            node = node.replace(placeholder, value)
    return node
config = fill(json.load(open(template)))
fallbacks = [m for m in os.environ.get("XRCLAW_MODEL_FALLBACKS", "").split(",") if m]
if fallbacks:
    config["agents"]["entries"]["xrclaw"]["model"]["fallbacks"] = fallbacks
config["agents"]["entries"]["xrclaw-dev"] = dev_agent(config["agents"]["entries"]["xrclaw"])
endpoint = os.environ["ENDPOINT"]
if endpoint == "ollama":
    config["models"] = {"providers": {"ollama": {"baseUrl": os.environ["MODEL_URL"]}}}
elif endpoint in ("openai-compatible", "anthropic-compatible"):
    model_id = os.environ["XRCLAW_MODEL"].split("/", 1)[1]
    # What the endpoint's list reports of the model (#390); what it does not report stays out, so OpenClaw's defaults apply.
    listed = next((m for m in json.load(open(models_file)).get("data", []) if (m.get("id") or m.get("name")) == model_id), {})
    caps = listed.get("capabilities") or {}
    entry = {"id": model_id, "name": model_id}
    if "thinking" in caps:
        entry["reasoning"] = bool(caps["thinking"].get("supported"))
    if "image_input" in caps:
        entry["input"] = ["text", "image"] if caps["image_input"].get("supported") else ["text"]
    if listed.get("max_input_tokens") or listed.get("context_length"):
        entry["contextWindow"] = listed.get("max_input_tokens") or listed.get("context_length")
    if listed.get("max_tokens"):
        entry["maxTokens"] = listed["max_tokens"]
    unreported = [k for k in ("reasoning", "input", "contextWindow", "maxTokens") if k not in entry]
    if unreported:
        print("Model %s: %s not reported by the endpoint, so OpenClaw's defaults apply." % (model_id, ", ".join(unreported)))
    if entry.get("reasoning"):
        # A model that thinks: the thinking level as its own parameter, as on our OpenClaw Server.
        config["agents"]["defaults"]["models"] = {os.environ["XRCLAW_MODEL"]: {"params": {"thinking": os.environ["XRCLAW_THINKING"]}}}
    config["models"] = {"mode": "merge", "providers": {"site": {
        "baseUrl": os.environ["MODEL_URL"], "api": "openai-completions" if endpoint == "openai-compatible" else "anthropic-messages",
        "apiKey": "${SITE_API_KEY}", "models": [entry]}}}
if mode == "add":
    # Only what the config lacks: what is there stays.
    def missing(live, wanted):
        patch = {}
        for key, value in wanted.items():
            if key not in live:
                patch[key] = value
            elif isinstance(value, dict) and isinstance(live[key], dict):
                inner = missing(live[key], value)
                if inner:
                    patch[key] = inner
        return patch
    config = missing(json.load(open(config_path)), config)
json.dump(config, open(out, "w"), indent=2)
PY
}

# live_token: the token the config has, empty when it has none.
live_token() { python3 -I -c 'import json,sys; print(json.load(open(sys.argv[1])).get("gateway", {}).get("auth", {}).get("token", ""))' "$CONFIG"; }
# save_key <variable>: MODEL_KEY into ~/.openclaw/.env, keeping its other lines.
save_key() {
    local env="$STATE/.env" rest=
    [ ! -f "$env" ] || rest=$(grep -v "^$1=" "$env" || true)
    printf '%s%s=%s\n' "${rest:+$rest$'\n'}" "$1" "$MODEL_KEY" > "$env"
    chmod 600 "$env"
}

if [ "$MODE" != update ]; then
    step "Config and provider settings"
    umask 077
    TOKEN=
    [ "$MODE" = full ] || TOKEN=$(live_token)
    [ -n "$TOKEN" ] || TOKEN=$(od -An -tx1 -N24 /dev/urandom | tr -d ' \n')
    PATCH=$(mktemp)
    render_patch "$MODE" "$PATCH"
    case "$ENDPOINT" in
        anthropic) save_key ANTHROPIC_API_KEY ;;
        openai-compatible | anthropic-compatible) save_key SITE_API_KEY ;;
    esac
    openclaw config patch --file "$PATCH" --dry-run
    openclaw config patch --file "$PATCH"
    chmod 600 "$CONFIG"
    openclaw config validate
else
    step "Config exists: kept, but for the tool allowlists, which follow the plugin, and settings it lacks"
    TOKEN=$(live_token)
    [ -n "$TOKEN" ] || die "$CONFIG has no gateway.auth.token. Set one, then run install.sh again."
    PATCH=$(mktemp)
    render_patch tools "$PATCH"
    if [ -s "$PATCH" ]; then
        openclaw config patch --file "$PATCH" --dry-run
        openclaw config patch --file "$PATCH"
        openclaw config validate
    fi
fi

step "Persona core (agents xrclaw and xrclaw-dev)"
FILES="SOUL.md IDENTITY.md AGENTS.md skills"
for AGENT in xrclaw xrclaw-dev; do
    WORKSPACE="$HOME/openclaw-workspaces/$AGENT"
    GIT=(git -C "$WORKSPACE" -c user.name=XRClaw -c user.email=xrclaw@localhost)
    if [ ! -d "$WORKSPACE/.git" ]; then
        mkdir -p "$WORKSPACE"
        "${GIT[@]}" init -q
        cp "$HERE/workspace.gitignore" "$WORKSPACE/.gitignore"
        "${GIT[@]}" add .gitignore
        "${GIT[@]}" commit -q -m 'Create the workspace'
    fi
    # Changes made in the workspace stay in its history before the persona core is restored.
    if [ -n "$("${GIT[@]}" status --porcelain -- $FILES)" ]; then
        "${GIT[@]}" add -A -- $FILES
        "${GIT[@]}" commit -q -m 'Changes made in the workspace'
    fi
    rm -rf -- "${WORKSPACE:?}/skills"   # the package's skills, without ones it no longer has
    for f in $FILES; do cp -R "$HERE/agent/$f" "$WORKSPACE/"; done
    mkdir -p "$WORKSPACE/self"
    [ -f "$WORKSPACE/self/SOUL.md" ] || printf '# self/SOUL.md - What Momo has added to itself\n\n_Momo writes this file. See SOUL.md, "Growing"._\n' > "$WORKSPACE/self/SOUL.md"
    "${GIT[@]}" add -A -- $FILES self/SOUL.md
    "${GIT[@]}" diff --cached --quiet || "${GIT[@]}" commit -q -m 'Install the persona core from the OpenClaw Server package'
done

step "OpenClaw service"
openclaw gateway install --force --port "$PORT" --token "$TOKEN"

step "Probe"
# probe <agent>: a chat request until the agent answers; after the last try, fail with the gateway's last error.
probe() {
    local agent=$1 tries=${XRCLAW_PROBE_RETRIES:-30} last_error="no answer" try reply ok
    for try in $(seq "$tries"); do
        printf '\r  waiting for the agent %s: try %s of %s ' "$agent" "$try" "$tries"
        # The token goes in a header on stdin, not on curl's command line.
        reply=$(printf 'Authorization: Bearer %s\n' "$TOKEN" | curl -sS --fail-with-body --max-time 120 -X POST "http://127.0.0.1:$PORT/v1/chat/completions" \
            -H @- -H 'Content-Type: application/json' \
            -d '{"model":"openclaw/'"$agent"'","user":"xrclaw-install-check","messages":[{"role":"user","content":"Say hi in one short sentence."}]}' 2>&1) && ok=1 || ok=
        if [ -n "$ok" ] && python3 -I -c 'import json,sys; assert json.load(sys.stdin)["choices"][0]["message"]["content"].strip()' <<< "$reply" 2> /dev/null; then
            echo "- answers."
            return 0
        fi
        # The gateway's own error message when the answer has one (curl's message when there was no answer), one line.
        last_error=$(python3 -I -c 'import json,sys; print(json.loads(sys.argv[1])["error"]["message"])' "$reply" 2> /dev/null || echo "$reply")
        last_error=$(printf '%s' "$last_error" | tr '\n' ' ' | cut -c1-400)
        sleep "${XRCLAW_PROBE_INTERVAL:-2}"
    done
    echo
    die "the probe failed: the agent $agent did not answer on 127.0.0.1:$PORT after $tries tries.
The last error of the OpenClaw Server: $last_error
What to do: fix what that error names (a missing package, the model's URL or key in ~/.openclaw/.env and
~/.openclaw/openclaw.json). More in the gateway log: as the user $(id -un), journalctl --user -u openclaw-gateway -n 50.
Then run install.sh again."
}
probe xrclaw
probe xrclaw-dev

# The nightly compaction of the session of the XR Claw client with each agent (#390). The declaration key makes a
# re-run replace the job, not add a second. Needs the running OpenClaw Server.
step "Nightly compaction of the sessions"
mkdir -p "$STATE/xrclaw"
cp "$HERE/compact-session.sh" "$STATE/xrclaw/compact-session.sh"
chmod 755 "$STATE/xrclaw/compact-session.sh"
for AGENT in xrclaw xrclaw-dev; do
    openclaw cron add --name "$AGENT-session-nightly-compact" --declaration-key "xrclaw-compact-$AGENT" --agent "$AGENT" \
        --description "Compact the session of the XR Claw client with $AGENT every night at 03:00" \
        --cron "0 3 * * *" ${XRCLAW_CRON_TZ:+--tz "$XRCLAW_CRON_TZ"} --exact --session isolated --no-deliver \
        --command-argv "[\"sh\", \"$STATE/xrclaw/compact-session.sh\", \"$AGENT\"]" \
        --command-env "HOME=$HOME" --command-env "PATH=$PATH" > /dev/null
done
openclaw cron list

echo
echo "*** Installation successful: the agents xrclaw (demo) and xrclaw-dev (dev) answer on 127.0.0.1:$PORT. ***"
# The SSH target as the laptop reaches this server: OPENCLAW_GATEWAY_SSH when the installer was given it, else user@name.
TARGET=${OPENCLAW_GATEWAY_SSH:-$(id -un)@$(hostname -f 2> /dev/null || hostname)}
DEST=$TARGET; [[ "$TARGET" =~ :[0-9]+$ ]] && DEST="ssh://$TARGET"
READ_TOKEN="python3 -c 'import json,sys; print(json.load(sys.stdin)[\"gateway\"][\"auth\"][\"token\"], end=\"\")'"
cat << EOF

To test the SSH tunnel, run this on the laptop. It answers with the list of the agents:
  ssh -f -o ExitOnForwardFailure=yes -L 18790:127.0.0.1:$PORT $DEST sleep 10
  ssh $DEST cat .openclaw/openclaw.json | $READ_TOKEN | sed 's/^/Authorization: Bearer /' | curl -fsS -H @- http://127.0.0.1:18790/v1/models

The XR Claw Server's installer (install-xr-claw-server.sh) fetches the token itself. To write it by hand, in the folder of the XR Claw Server on the laptop:
  mkdir -p UserSettings
  ssh $DEST cat .openclaw/openclaw.json | $READ_TOKEN > UserSettings/OpenClawToken.txt

If the laptop reaches this server by another name or port, use that in place of $TARGET.
EOF
