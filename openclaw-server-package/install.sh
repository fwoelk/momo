#!/usr/bin/env bash
# Configures an installed OpenClaw for XR Claw (ADR 0030): a rootless Podman sandbox, the xrclaw plugin and the persona
# core, as a systemd user service that listens on loopback only. It sets up the agent twice (ADR 0026): xrclaw for demo
# builds and xrclaw-dev for the Editor and dev builds, in workspaces of their own.
#
#   ./install.sh
#   ./install.sh --ask-model | --has-model    for the XR Claw Installer, which asks before its long steps (#149)
#   ./install.sh --list-models                for the XR Claw Installer's window: the models of the endpoint, one a line (#447)
#   ./install.sh --show-model                 for the XR Claw Installer's window: the model settings of the config there is (#449)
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
#                         (an OpenAI-compatible endpoint is asked how each model's reasoning turns off, so that off is off: #435)
#   XRCLAW_MODEL_FALLBACKS  models to try when the model fails, as XRCLAW_MODEL, comma separated, from the same endpoint (default: none)
#   XRCLAW_CRON_TZ        the timezone of the nightly compaction at 03:00 (default: the timezone of this server)
# A config that already has other settings keeps them; the script adds the two agents and what else is missing.
# Running it again upgrades the plugin and the persona core and keeps the config, the token, the provider keys and the
# files the agent owns (self/SOUL.md, MEMORY.md, USER.md, memory/); it needs no provider settings then. The tool
# allowlists of the agents follow the plugin (a tool the new plugin brings is added to them), and settings of the
# template that the config lacks are added: the dev agent, the bootstrap limit, the hook that loads self/SOUL.md. With
# XRCLAW_MODEL_URL it sets the model up again with the model variables (the XR Claw Installer's Update and Re-install); without
# XRCLAW_MODEL_API_KEY it keeps the installed key when the endpoint is the installed one.
# One config is not kept: a new one whose agents never answered the probe and that nobody changed since. A run that can
# ask (or has the model variables) sets it aside as openclaw.json.unanswered and sets up the model again. A change by
# hand, in openclaw.json or .env, makes it a config like any other: kept.
set -euo pipefail
# OpenClaw installs its service only when nobody else can write its folders; Ubuntu's umask 002 lets the group.
umask 022
# The key is for this script: what it runs, npm and its packages' scripts among it, does not get it (#149).
export -n XRCLAW_MODEL_API_KEY

OPENCLAW_VERSION=2026.10.10
SANDBOX_IMAGE=openclaw-sandbox:bookworm-slim
PORT=18789
HERE="$(cd "$(dirname "$0")" && pwd)"
INSTALL_OPENCLAW="curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version $OPENCLAW_VERSION --no-prompt --no-onboard"

STEP=Checks DIED= PATCH= MODELS_FILE= REASONING_FILE= OWN_CONFIG= FOR_VM=
STATE="$HOME/.openclaw"
CONFIG="$STATE/openclaw.json"
# Marks a new config until its agents have answered: until then, its endpoint or model may be wrong. After a failed run it
# holds that config's fingerprint.
UNANSWERED="$STATE/xrclaw/first-config-unanswered"
die() { DIED=1; printf '\n*** Installation failed: %s ***\n' "$*" >&2; exit 1; }
step() { STEP=$*; echo "==> $*"; }
# Whatever stops the script says so at the end: die names the cause and the fix; anything else names the step.
on_exit() {
    local status=$?
    [ -z "$PATCH" ] || rm -f "$PATCH"
    [ -z "$MODELS_FILE" ] || rm -f "$MODELS_FILE"
    [ -z "$REASONING_FILE" ] || rm -f "$REASONING_FILE"
    # How the failed run leaves the installer's own config: a later change to it is one by hand.
    [ -z "$OWN_CONFIG" ] || [ ! -e "$UNANSWERED" ] || config_sum > "$UNANSWERED" || true
    { [ "$status" != 0 ] && [ -z "$DIED" ]; } || return 0
    printf '\n*** Installation failed at step "%s" (exit code %s). ***\n' "$STEP" "$status" >&2
    printf 'What to do: the error above names the cause (often too little free disk, no internet access or a proxy). Fix it, then run install.sh again: it keeps what is done and goes on.\n' >&2
}
trap on_exit EXIT

case "$*" in "" | --ask-model | --has-model | --list-models | --show-model) ;; *) die "usage: install.sh [--ask-model | --has-model | --list-models | --show-model] (the options are for the XR Claw Installer)." ;; esac
[ "$(id -u)" != 0 ] || die "run it as the user who installed OpenClaw, not as root."
export PATH="$HOME/.npm-global/bin:$PATH"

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
# fetch <url> [key] [JSON body]: the answer of a GET, or with a body of a POST of it; the key in the headers of both
# APIs, on stdin (never in the process list).
fetch() {
    local headers= post=()
    [ -z "${2:-}" ] || headers="Authorization: Bearer $2"$'\n'"x-api-key: $2"$'\n'"anthropic-version: 2023-06-01"$'\n'
    [ -z "${3:-}" ] || { headers+="Content-Type: application/json"; post=(--max-time 60 --data "$3"); }
    printf '%s\n' "$headers" | curl -fsS --max-time 20 ${post[@]+"${post[@]}"} -H @- "$1" 2>&1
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
# For the XR Claw Installer the questions run on the Mac and the agents in a virtual machine: its localhost is not the Mac's.
reachable() {
    [ "$FOR_VM" = 1 ] || return 0
    local host=${MODEL_URL#*://}
    host=${host%%/*}
    # A .local name is found by multicast DNS, which the virtual machine does not do.
    case "$host" in
        localhost | localhost:* | 127.* | 0.0.0.0* | '[::1]'* | *.local | *.local:*)
            echo "install.sh: the virtual machine cannot reach $MODEL_URL: give the IP address of that machine." >&2
            return 1 ;;
    esac
}
# ask_model: the endpoint (MODEL_URL, MODEL_KEY, ENDPOINT) and XRCLAW_MODEL, checked against what the endpoint answers.
ask_model() {
    endpoint_url
    until reachable && detect; do  # a wrong URL or key: detect said why; on a terminal, ask for both again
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
}
# reasoning_off <model>: how an OpenAI-compatible endpoint turns the model's reasoning off (#435). With thinking off,
# OpenClaw sends no reasoning field to such an endpoint, so the endpoint's own default applies, and many reason by
# default. Small requests: as they are, with reasoning_effort "none", with the chat-template flag; for a model neither
# stops, the lowest effort ("minimal" or "low") that reasons least, when that is under three quarters of the unasked
# reasoning (SAIA's Mistral Large 4 takes only low: 0.4-0.7 of it). Prints a JSON line: whether the model reasons as it
# is, and the switch for "off" (null if none was found).
reasoning_off() {
    local model=${1#*/} unasked off=null switch fields effort tokens best
    # reasoning_with <extra request fields>: the reasoning tokens of the model's answer (0 when it does not reason);
    # fails when the endpoint refuses the request, with its error on stdout.
    reasoning_with() {
        local answer
        answer=$(fetch "$MODEL_URL/chat/completions" "${MODEL_KEY:-}" \
            "{\"model\": \"$model\", \"messages\": [{\"role\": \"user\", \"content\": \"Say hello in five words.\"}], \"max_tokens\": 1500$1}") ||
            { printf '%s' "$answer"; return 1; }
        python3 -I -c 'import json, sys
a = json.loads(sys.argv[1]); m = (a.get("choices") or [{}])[0].get("message") or {}
t = ((a.get("usage") or {}).get("completion_tokens_details") or {}).get("reasoning_tokens")
text = m.get("reasoning") or m.get("reasoning_content") or ""
print(t if t is not None and not (t == 0 and text) else len(text) // 4 + bool(text))' "$answer" 2> /dev/null
    }
    if ! unasked=$(reasoning_with ""); then
        echo "Model $model: the endpoint refused a test request, so whether it reasons is not known: $(printf '%s' "$unasked" | tr '\n' ' ' | cut -c1-200)" >&2
        unasked=0
    fi
    # The fields OpenClaw sends for "off" once the model row declares them: a reasoning_effort (reasoningEffortMap), or
    # enable_thinking false (thinkingFormat qwen-chat-template).
    for switch in effort-none chat-template; do
        case $switch in
            effort-none) fields=', "reasoning_effort": "none"' ;;
            chat-template) fields=', "chat_template_kwargs": {"enable_thinking": false}' ;;
        esac
        if [ "$(reasoning_with "$fields")" = 0 ]; then off="\"$switch\""; break; fi
    done
    # Neither stops it: the lowest effort that reasons least, if it is clearly less than unasked (an endpoint may take
    # an effort and ignore it, as SAIA's GLM-5.3 does "minimal").
    if [ "$off" = null ] && [ "$unasked" -gt 0 ]; then
        best=$((unasked * 3 / 4))
        for effort in minimal low; do
            tokens=$(reasoning_with ", \"reasoning_effort\": \"$effort\"") || continue
            [ "$tokens" -lt "$best" ] || continue
            best=$tokens; off="\"effort-$effort\""
        done
    fi
    printf '{"model": "%s", "thinks": %s, "off": %s}\n' "$model" "$([ "$unasked" -gt 0 ] && echo true || echo false)" "$off"
}
# config_sum: a fingerprint of the config and .env, without the stamp (meta) that OpenClaw itself writes.
config_sum() {
    python3 -I -c 'import hashlib, json, os, sys
config = json.load(open(sys.argv[1])); config.pop("meta", None)
env = open(sys.argv[2], "rb").read() if os.path.exists(sys.argv[2]) else b""
print(hashlib.sha256(json.dumps(config, sort_keys=True).encode() + env).hexdigest())' "$CONFIG" "$STATE/.env" 2> /dev/null
}
# config_mode: full (no config yet), add (a config without the agent xrclaw), update (it has it) or exposed.
config_mode() {
    [ -f "$CONFIG" ] || { echo full; return 0; }
    python3 -I - "$CONFIG" << 'PY'
import json, sys
config = json.load(open(sys.argv[1]))
gateway = config.get("gateway", {})
if gateway.get("bind", "loopback") != "loopback" or gateway.get("auth", {}).get("mode", "token") != "token":
    print("exposed")
else:
    print("update" if "xrclaw" in config.get("agents", {}).get("entries", {}) else "add")
PY
}
# never_answered: a new config whose agents never answered the probe and that nobody changed since.
never_answered() {
    [ -e "$UNANSWERED" ] && [ -f "$CONFIG" ] && { [ ! -s "$UNANSWERED" ] || [ "$(cat "$UNANSWERED")" = "$(config_sum)" ]; }
}
# --has-model, for the XR Claw Installer: succeeds when a run would keep the model of the config there is, so it need not be asked.
if [ "$*" = --has-model ]; then
    trap - EXIT
    [ "$(config_mode)" = update ] && ! never_answered
    exit
fi
# installed_model: the model settings of the config there is, as the lines XRCLAW_MODEL_URL=, XRCLAW_MODEL_API_KEY= and XRCLAW_MODEL=
# with the values as they are (the key from .env). Without a config or a model of the agent xrclaw: nothing, and a failure.
installed_model() {
    [ -f "$CONFIG" ] || return 1
    python3 -I - "$CONFIG" "$STATE/.env" << 'PY'
import json, os, sys
config = json.load(open(sys.argv[1]))
env = {}
if os.path.exists(sys.argv[2]):
    env = dict(line.rstrip("\n").split("=", 1) for line in open(sys.argv[2]) if "=" in line)
model = config.get("agents", {}).get("entries", {}).get("xrclaw", {}).get("model", {}).get("primary", "")
if not model:
    sys.exit(1)
prefix = model.split("/", 1)[0]
url = config.get("models", {}).get("providers", {}).get(prefix, {}).get("baseUrl", "")
key = ""
if prefix == "site":
    key = env.get("SITE_API_KEY", "")
elif prefix == "anthropic":
    url, key = url or "https://api.anthropic.com", env.get("ANTHROPIC_API_KEY", "")
print("XRCLAW_MODEL_URL=" + url)
print("XRCLAW_MODEL_API_KEY=" + key)
print("XRCLAW_MODEL=" + model)
PY
}
# --show-model, for the XR Claw Installer: the model settings of the config there is (installed_model). No change.
if [ "$*" = --show-model ]; then
    trap - EXIT
    installed_model
    exit
fi
# --ask-model, for the XR Claw Installer: the questions of the model, nothing else; no check and no change. The answers go to
# file descriptor 3, as assignments that a shell reads: the key is never an argument.
if [ "$*" = --ask-model ]; then
    FOR_VM=1
    MODELS_FILE=$(mktemp)
    trap 'rm -f "$MODELS_FILE"' EXIT
    ask_model
    printf 'XRCLAW_MODEL_URL=%q\nXRCLAW_MODEL_API_KEY=%q\nXRCLAW_MODEL=%q\n' "$MODEL_URL" "${MODEL_KEY:-}" "$XRCLAW_MODEL" >&3
    exit 0
fi

# --list-models, for the XR Claw Installer's window: the models of the endpoint in the environment, as XRCLAW_MODEL takes them, one a
# line; nothing else on stdout. No check and no change. Why an endpoint cannot be used goes to stderr.
if [ "$*" = --list-models ]; then
    FOR_VM=1
    MODELS_FILE=$(mktemp)
    trap 'rm -f "$MODELS_FILE"' EXIT
    { endpoint_url && reachable && detect; } >&2 || exit 1
    printf '%s\n' "$MODELS"
    exit 0
fi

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

# Folders that an earlier run made with the umask of the shell (#411).
for dir in "$STATE" "$HOME/.config" "$HOME/.config/systemd" "$HOME/.config/systemd/user"; do
    [ ! -d "$dir" ] || chmod go-w "$dir"
done
MODE=$(config_mode) || die "cannot read $CONFIG (see above)."
[ "$MODE" != exposed ] ||
    die "$CONFIG does not listen on loopback with token auth only. XR Claw needs gateway.bind loopback and gateway.auth.mode token: change them, then run install.sh again."

if [ -e "$UNANSWERED" ] && [ -f "$CONFIG" ]; then
    if ! never_answered; then
        rm -f "$UNANSWERED"   # changed by hand: kept from now on
    elif [ -t 0 ] || [ -n "$(from_env XRCLAW_MODEL_URL OPENAI_BASE_URL OLLAMA_HOST ANTHROPIC_API_KEY)" ]; then
        echo "The last install got no answer from the agents: the model is set up again (that config is kept as $CONFIG.unanswered)."
        mv "$CONFIG" "$CONFIG.unanswered"
        MODE=full
    else
        OWN_CONFIG=1
    fi
fi

# A config with the agent keeps its model, unless XRCLAW_MODEL_URL is given (the XR Claw Installer's Update or Re-install, #445): then
# the model is set up again with it. Without XRCLAW_MODEL_API_KEY the installed key stays, for the endpoint it belongs to only.
NEW_MODEL=
if [ "$MODE" = update ] && [ -n "${XRCLAW_MODEL_URL:-}" ]; then
    NEW_MODEL=1
    if [ -z "${XRCLAW_MODEL_API_KEY:-}" ]; then
        base() { local u=${1%/}; printf '%s' "${u%/v1}"; }
        was=$(installed_model) || was=
        if [ -n "$was" ] && [ "$(base "$(sed -n 's/^XRCLAW_MODEL_URL=//p' <<< "$was")")" = "$(base "$XRCLAW_MODEL_URL")" ]; then
            XRCLAW_MODEL_API_KEY=$(sed -n 's/^XRCLAW_MODEL_API_KEY=//p' <<< "$was")
        fi
    fi
fi
if [ "$MODE" != update ] || [ -n "$NEW_MODEL" ]; then
    MODELS_FILE=$(mktemp)   # the model list of the endpoint, for what it reports of the model
    # The thinking level of the agents (#390): off unless set.
    XRCLAW_THINKING=${XRCLAW_THINKING:-off}
    case " off minimal low medium high xhigh adaptive max ultra " in
        *" $XRCLAW_THINKING "*) ;;
        *) die "XRCLAW_THINKING=$XRCLAW_THINKING is not a thinking level: use one of off, minimal, low, medium, high, xhigh, adaptive, max, ultra." ;;
    esac
    ask_model
    export ENDPOINT MODEL_URL XRCLAW_MODEL XRCLAW_THINKING XRCLAW_MODEL_FALLBACKS="${XRCLAW_MODEL_FALLBACKS:-}"
    REASONING_FILE=$(mktemp)   # how each model's reasoning is turned off (#435); Ollama and Anthropic need nothing of it
    if [ "$ENDPOINT" = openai-compatible ]; then
        for model in "$XRCLAW_MODEL" $(tr ',' ' ' <<< "$XRCLAW_MODEL_FALLBACKS"); do
            reasoning_off "$model" >> "$REASONING_FILE"
        done
    fi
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

[ "$MODE" != full ] || { step "Baseline config"; mkdir -p "$STATE/xrclaw"; : > "$UNANSWERED"; OWN_CONFIG=1; openclaw setup --baseline --skip-bootstrap > /dev/null; }
# The web search provider of the template (parallel-free) is an official external plugin.
openclaw plugins inspect parallel > /dev/null 2>&1 || openclaw plugins install @openclaw/parallel-plugin
# Reload needs the gateway (#411): after a run that stopped before its service was installed, the plugin is linked again.
openclaw plugins inspect xrclaw > /dev/null 2>&1 && openclaw plugins reload xrclaw --accept-capabilities > /dev/null 2>&1 ||
    openclaw plugins install --link --force --accept-capabilities "$PLUGIN_DIR"

# render_patch full|add|tools <file>: the config patch. "full" is the template with the settings filled in, for a new
# config; "add" is what of it an existing config lacks; "tools" is for a config that has the agent: the tool allowlists
# from the plugin manifest and the template settings it lacks. Nothing is written when the config has all of it.
render_patch() {
    python3 -I - "$HERE/openclaw.template.json" "$HERE/openclaw-plugin/openclaw.plugin.json" "$2" "${TOKEN:-}" "$HOME" "$1" "$CONFIG" "$MODELS_FILE" "$REASONING_FILE" << 'PY'
import json, os, sys
template, manifest, out, token, home, mode, config_path, models_file, reasoning_file = sys.argv[1:10]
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
    # A model row for the model and each fallback, with what the endpoint's list reports of it (#390); what it does not
    # report stays out, so OpenClaw's defaults apply.
    listed_models = json.load(open(models_file)).get("data", [])
    reasoning = {r["model"]: r for r in map(json.loads, open(reasoning_file)) if r}
    entries, thinking_models = [], {}
    for ref in [os.environ["XRCLAW_MODEL"]] + fallbacks:
        model_id = ref.split("/", 1)[1]
        listed = next((m for m in listed_models if (m.get("id") or m.get("name")) == model_id), {})
        caps = listed.get("capabilities") or {}
        entry = {"id": model_id, "name": model_id}
        if "thinking" in caps:
            entry["reasoning"] = bool(caps["thinking"].get("supported"))
        if "image_input" in caps:
            entry["input"] = ["text", "image"] if caps["image_input"].get("supported") else ["text"]
        # SAIA names the inputs and outputs instead (#418): "image" is an input of it, "thought" an output of a model that thinks.
        if isinstance(listed.get("output"), list):
            entry["reasoning"] = "thought" in listed["output"]
        if isinstance(listed.get("input"), list):
            entry["input"] = ["text", "image"] if "image" in listed["input"] else ["text"]
        if listed.get("max_input_tokens") or listed.get("context_length"):
            entry["contextWindow"] = listed.get("max_input_tokens") or listed.get("context_length")
        if listed.get("max_tokens"):
            entry["maxTokens"] = listed["max_tokens"]
        # Reasoning off for real (#435): the switch the endpoint took, declared so that OpenClaw sends it for "off" and
        # the other levels still work. A model that reasons unasked is a model that thinks, whatever its list says.
        probed = reasoning.get(model_id)
        if probed and probed["thinks"]:
            entry["reasoning"] = True
        if entry.get("reasoning") and probed:
            off = probed["off"] or ""
            if off.startswith("effort-"):
                # The effort for "off": none when the endpoint takes it, else the lowest that reasons less.
                lowest = off[len("effort-"):]
                entry["compat"] = {"supportedReasoningEfforts": [lowest] + [e for e in ("low", "medium", "high") if e != lowest],
                                   "reasoningEffortMap": {"off": lowest}}
                if lowest != "none":
                    print("Model %s: its reasoning cannot be turned off, so thinking off sends its lowest effort, %s." % (model_id, lowest))
            elif off == "chat-template":
                entry["compat"] = {"thinkingFormat": "qwen-chat-template"}
            else:
                print("Model %s: the endpoint took no field that turns its reasoning off or lowers it, so it may reason with thinking off." % model_id)
        unreported = [k for k in ("reasoning", "input", "contextWindow", "maxTokens") if k not in entry]
        if unreported:
            print("Model %s: %s not reported by the endpoint, so OpenClaw's defaults apply." % (model_id, ", ".join(unreported)))
        if entry.get("reasoning"):
            # A model that thinks: the thinking level as its own parameter, as on our OpenClaw Server.
            thinking_models[ref] = {"params": {"thinking": os.environ["XRCLAW_THINKING"]}}
        entries.append(entry)
    if thinking_models:
        config["agents"]["defaults"]["models"] = thinking_models
    config["models"] = {"mode": "merge", "providers": {"site": {
        "baseUrl": os.environ["MODEL_URL"], "api": "openai-completions" if endpoint == "openai-compatible" else "anthropic-messages",
        "apiKey": "${SITE_API_KEY}", "models": entries}}}
if mode == "model":
    # Only the model: of both agents, the endpoint's provider and the thinking level of its models. The rest of the config stays.
    entries = config["agents"]["entries"]
    patch = {"agents": {"entries": {a: {"model": entries[a]["model"]} for a in ("xrclaw", "xrclaw-dev")}}, "models": config.get("models", {})}
    # OpenClaw refuses to drop entries of a model list: on the same endpoint the entries there stay beside the new ones; another
    # endpoint's list is replaced, named in <out>.replace for --replace-path.
    base = lambda u: (u or "").rstrip("/").removesuffix("/v1")
    live = json.load(open(config_path)).get("models", {}).get("providers", {})
    for name, provider in patch["models"].get("providers", {}).items():
        was = live.get(name, {})
        if not isinstance(provider.get("models"), list) or not isinstance(was.get("models"), list):
            continue
        if base(was.get("baseUrl")) == base(provider.get("baseUrl")):
            ids = {m["id"] for m in provider["models"]}
            provider["models"] = [m for m in was["models"] if m.get("id") not in ids] + provider["models"]
        else:
            open(out + ".replace", "a").write("models.providers.%s.models\n" % name)
    if "models" in config["agents"]["defaults"]:
        patch["agents"]["defaults"] = {"models": config["agents"]["defaults"]["models"]}
    config = patch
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
    if [ -n "$NEW_MODEL" ]; then
        step "Model $XRCLAW_MODEL"
        umask 077
        rm -f "$PATCH.replace"
        render_patch model "$PATCH"
        case "$ENDPOINT" in
            anthropic) save_key ANTHROPIC_API_KEY ;;
            openai-compatible | anthropic-compatible) save_key SITE_API_KEY ;;
        esac
        replace=()
        [ ! -f "$PATCH.replace" ] || while IFS= read -r path; do replace+=(--replace-path "$path"); done < "$PATCH.replace"
        openclaw config patch --file "$PATCH" ${replace[@]+"${replace[@]}"} --dry-run
        openclaw config patch --file "$PATCH" ${replace[@]+"${replace[@]}"}
        rm -f "$PATCH.replace"
        chmod 600 "$CONFIG"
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
Then run install.sh again: it keeps what you changed in those two files. A new setup whose files are unchanged it
sets up again, asking for the model endpoint and model."
}
probe xrclaw
probe xrclaw-dev
rm -f "$UNANSWERED"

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
# The SSH target as the laptop reaches this server: OPENCLAW_SSH when the installer was given it, else user@name.
TARGET=${OPENCLAW_SSH:-$(id -un)@$(hostname -f 2> /dev/null || hostname)}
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
