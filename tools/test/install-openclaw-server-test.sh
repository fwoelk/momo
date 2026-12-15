#!/usr/bin/env bash
# Runs openclaw-server-package/install.sh in a scratch HOME against stub npm, openclaw, podman, curl, id,
# loginctl and systemctl (PATH), with the real template, plugin manifest and persona core. It checks what the
# script decides and writes; a real install is the acceptance test on an Ubuntu 24.04 VM with OpenClaw (#324, ADR 0030).
#   tools/test/install-openclaw-server-test.sh
set -uo pipefail
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
state="$fake/state"; home="$fake/home"; pkg="$fake/pkg"
mkdir -p "$fake/bin" "$state" "$pkg"

# The package as the tarball lays it out (tools/build-openclaw-server-package.sh).
cp -R "$repo/openclaw-server-package/." "$pkg/"
cp -R "$repo/agent" "$pkg/agent"
mkdir "$pkg/openclaw-plugin"; cp "$repo/openclaw-plugin/openclaw.plugin.json" "$repo/openclaw-plugin/package.json" "$pkg/openclaw-plugin/"

stub() { printf '#!/bin/sh\necho "%s $*" >> "%s/calls"\n%s\n' "$1" "$state" "$2" > "$fake/bin/$1"; chmod +x "$fake/bin/$1"; }
stub npm 'all="$*"; case "$all" in
  "root -g") echo "${FAKE_SYSTEM_ROOT:-/usr/lib/node_modules}" ;;
  "root -g --prefix $HOME/.npm-global") echo "$HOME/.npm-global/lib/node_modules" ;;
  "install "*) [ -z "$FAKE_NPM_FAIL" ] || { echo "npm error ENOSPC: no space left on device" >&2; exit 228; } ;;
esac'
stub openclaw 'all="$*"; case "$all" in
  "--version") v=${FAKE_OPENCLAW_VERSION-2026.10.10}; [ -n "$v" ] || exit 127; echo "OpenClaw $v (stub)" ;;
  "setup --baseline"*) mkdir -p "$HOME/.openclaw"; [ -e "$HOME/.openclaw/openclaw.json" ] || echo "{}" > "$HOME/.openclaw/openclaw.json" ;;
  "config patch"*--dry-run*) ;;
  "config patch"*) f=${all#*--file }; f=${f%% *}; cp "$f" "'"$state"'/patch.json"
    python3 -I -c "
import json, sys
def merge(a, b):
    for k, v in b.items():
        a[k] = merge(a[k], v) if isinstance(v, dict) and isinstance(a.get(k), dict) else v
    return a
live = json.load(open(sys.argv[1])); json.dump(merge(live, json.load(open(sys.argv[2]))), open(sys.argv[1], \"w\"))" "$HOME/.openclaw/openclaw.json" "$f" ;;
  "plugins inspect xrclaw"*) [ -e "'"$state"'/plugin_xrclaw" ] ;;
  "plugins inspect parallel"*) [ -e "'"$state"'/plugin_parallel-plugin" ] ;;
  "plugins install"*) touch "'"$state"'/plugin_$(basename "${all##* }")" ;;
esac'
stub podman 'case "$1" in
  info) [ -z "${FAKE_PODMAN_ERROR:-}" ] || { echo "$FAKE_PODMAN_ERROR" >&2; exit 125; }; echo "${FAKE_ROOTLESS:-true}" ;;
  image) [ -e "'"$state"'/image" ] ;;
  build) cat > /dev/null; touch "'"$state"'/image" ;;
esac'
# curl: an unreachable host fails; a model list keeps the headers read from stdin; anything else is the probe.
stub curl 'all="$*"; case "$all" in
  *bad.example*) echo "curl: (6) Could not resolve host: bad.example" >&2; exit 6 ;;
  *ollama.test*/api/tags*) echo "{\"models\":[{\"name\":\"qwen3.8:27b\"},{\"name\":\"llama4:8b\"}]}" ;;
  */api/tags*) echo "curl: (22) The requested URL returned error: 404" >&2; exit 22 ;;
  *api.anthropic.com/v1/models* | *proxy.example/anthropic/v1/models*) cat > "'"$state"'/curl_headers"
    echo "{\"data\":[{\"type\":\"model\",\"id\":\"model-b\"},{\"type\":\"model\",\"id\":\"model-a\"}],\"has_more\":false}" ;;
  *caps.example/anthropic/v1/models*) cat > /dev/null
    echo "{\"data\":[{\"type\":\"model\",\"id\":\"model-a\",\"max_input_tokens\":200000,\"max_tokens\":64000,\"capabilities\":{\"thinking\":{\"supported\":true},\"image_input\":{\"supported\":true}}},{\"type\":\"model\",\"id\":\"model-b\",\"capabilities\":{\"thinking\":{\"supported\":false},\"image_input\":{\"supported\":false}}}]}" ;;
  *caps.example/v1/models*) cat > /dev/null
    echo "{\"object\":\"list\",\"data\":[{\"object\":\"model\",\"id\":\"model-a\",\"context_length\":128000},{\"object\":\"model\",\"id\":\"model-b\"}]}" ;;
  *proxy.example*) echo "curl: (22) The requested URL returned error: 404" >&2; exit 22 ;;
  */models*) cat > "'"$state"'/curl_headers"; echo "{\"object\":\"list\",\"data\":[{\"object\":\"model\",\"id\":\"model-b\"},{\"object\":\"model\",\"id\":\"model-a\"}]}" ;;
  *) [ "${FAKE_PROBE:-ok}" = ok ] && echo "{\"choices\":[{\"message\":{\"content\":\"Hi!\"}}]}" ||
       { echo "{\"error\":{\"message\":\"SandboxProvisioningError: the sandbox cannot start\"}}"; exit 22; } ;;
esac'
stub uname 'case "$1" in -s) echo Linux ;; -m) echo "${FAKE_ARCH:-x86_64}" ;; esac'
stub id 'case "$*" in "-u") echo "${FAKE_UID:-1000}" ;; "-un") echo ubuntu ;; esac'
stub df 'printf "Filesystem 1024-blocks Used Available Capacity Mounted on\n/dev/x 60000000 1000 %s 1%% /\n" "${FAKE_FREE_KB:-50000000}"'
stub loginctl ':'
stub systemctl ':'

printf 'ID=ubuntu\nVERSION_ID="24.04"\n' > "$fake/os-release"
pass=0 fail=0
assert() { local name=$1; shift; if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi; }

# The model variables, empty: the installer reads them, and the machine that runs the test may have them set.
no_model_env="XRCLAW_MODEL_URL= XRCLAW_MODEL_API_KEY= OPENAI_BASE_URL= OPENAI_API_KEY= OLLAMA_HOST="
# install <env VAR=value ...> -- <args>: a fresh HOME (unless KEEP_HOME=1), no terminal; output in $fake/out.
install_gateway() {
    local envs=()
    while [ "${1:-}" != "--" ] && [ $# -gt 0 ]; do envs+=("$1"); shift; done
    shift
    if [ -z "${KEEP_HOME:-}" ]; then rm -rf "$home" "$state"; mkdir -p "$home" "$state"; fi
    : > "$state/calls"
    env HOME="$home" PATH="$fake/bin:$PATH" XRCLAW_PROBE_RETRIES=1 XRCLAW_PROBE_INTERVAL=0 \
        XRCLAW_OS_RELEASE="$fake/os-release" \
        XRCLAW_MODEL=anthropic/claude-haiku-5-5 ANTHROPIC_API_KEY=key-for-test $no_model_env \
        ${envs[@]+"${envs[@]}"} "$pkg/install.sh" "$@" > "$fake/out" 2>&1 < /dev/null
}
called() { grep -q -- "$1" "$state/calls"; }
# pj <dotted.path>: the value at that path of the patch the script applied (strings bare, the rest as JSON).
cat > "$fake/pj" <<'PY'
#!/usr/bin/env python3
import json, sys
node = json.load(open(sys.argv[1]))
for key in sys.argv[2].split("."):
    node = node[int(key)] if isinstance(node, list) else node[key]
print(node if isinstance(node, str) else json.dumps(node))
PY
chmod +x "$fake/pj"
patched() { "$fake/pj" "$state/patch.json" "$1"; }
mode() { stat -f %Lp "$1" 2>/dev/null || stat -c %a "$1"; }

# A fresh install with the Anthropic preset. OpenClaw is in the system's npm folder, as its installer leaves it with sudo.
mkdir -p "$fake/system/openclaw"
install_gateway FAKE_SYSTEM_ROOT="$fake/system" --
assert "a fresh install succeeds and reports the probe" bash -c "grep -q 'Installation successful' '$fake/out'"
assert "OpenClaw is checked, not installed" bash -c "grep -qx 'openclaw --version' '$state/calls' && ! grep -q 'install -g' '$state/calls'"
assert "lingering is turned on for the user who runs it" bash -c "grep -qx 'loginctl enable-linger ubuntu' '$state/calls'"
assert "the sandbox image is built once" bash -c "[ \$(grep -c '^podman build' '$state/calls') = 1 ]"
assert "the config patch is dry-run first, then applied" bash -c "grep -n 'config patch' '$state/calls' | head -2 | grep -q dry-run"
token=$(patched gateway.auth.token 2>/dev/null)
assert "the gateway token is random, 48 hex characters" bash -c "[[ '$token' =~ ^[0-9a-f]{48}\$ ]]"
assert "the token is not printed" bash -c "! grep -q '$token' '$fake/out'"
assert "the gateway stays on loopback" [ "$(patched gateway.bind)" = loopback ]
assert "the agent takes the chosen model" [ "$(patched agents.entries.xrclaw.model.primary)" = anthropic/claude-haiku-5-5 ]
assert "the sandbox backend is podman" [ "$(patched agents.entries.xrclaw.sandbox.backend)" = podman ]
assert "no placeholder is left in the patch" bash -c "! grep -q '__[A-Z_]*__' '$state/patch.json'"
assert "elevated exec is off" [ "$(patched tools.elevated.enabled)" = false ]
manifest_tools=$(python3 -I -c 'import json,sys;print(json.dumps(json.load(open(sys.argv[1]))["contracts"]["tools"]))' "$pkg/openclaw-plugin/openclaw.plugin.json")
assert "the sandbox allowlist is the web group and the plugin's tools" \
    [ "$(patched agents.entries.xrclaw.tools.sandbox.tools.alsoAllow)" = "$(python3 -I -c 'import json,sys;print(json.dumps(["group:web"]+json.loads(sys.argv[1])))' "$manifest_tools")" ]
assert "the main allowlist has the web and runtime groups and the plugin's tools (no skill_workshop: a sandboxed agent never gets it)" \
    [ "$(patched agents.entries.xrclaw.tools.alsoAllow)" = "$(python3 -I -c 'import json,sys;print(json.dumps(["group:web","group:runtime"]+json.loads(sys.argv[1])))' "$manifest_tools")" ]
assert "a bootstrap file may be 40000 characters, more than AGENTS.md has (the default 20000 cut it off)" \
    bash -c "[ '$(patched agents.defaults.bootstrapMaxChars)' = 40000 ] && [ \$(wc -c < '$pkg/agent/AGENTS.md') -lt 40000 ]"
assert "self/SOUL.md is loaded into the context by the hook bootstrap-extra-files" \
    [ "$(patched hooks.internal.enabled) $(patched hooks.internal.entries.bootstrap-extra-files.enabled) $(patched hooks.internal.entries.bootstrap-extra-files.paths)" = 'true true ["self/SOUL.md"]' ]
assert "the provider key goes to ~/.openclaw/.env with mode 600" bash -c "grep -qx 'ANTHROPIC_API_KEY=key-for-test' '$home/.openclaw/.env' && [ \$(stat -f %Lp '$home/.openclaw/.env' 2>/dev/null || stat -c %a '$home/.openclaw/.env') = 600 ]"
assert "the config file has mode 600" bash -c "[ \$(stat -f %Lp '$home/.openclaw/openclaw.json' 2>/dev/null || stat -c %a '$home/.openclaw/openclaw.json') = 600 ]"
assert "the plugin imports the installed OpenClaw, here the system's" \
    [ "$(readlink "$home/openclaw-plugins/xrclaw/node_modules/openclaw")" = "$fake/system/openclaw" ]
assert "the plugin is built, tested and linked" bash -c "grep -q 'npm run --silent build' '$state/calls' && grep -q 'npm test' '$state/calls' && grep -q 'plugins install --link --force --accept-capabilities' '$state/calls'"
assert "the web search plugin is installed from the OpenClaw registry, before the config patch" bash -c "
    grep -n 'plugins install @openclaw/parallel-plugin' '$state/calls' | head -1 | cut -d: -f1 > '$fake/n1'; grep -n 'config patch' '$state/calls' | head -1 | cut -d: -f1 > '$fake/n2'
    [ -s '$fake/n1' ] && [ \$(cat '$fake/n1') -lt \$(cat '$fake/n2') ]"
ws="$home/openclaw-workspaces/xrclaw"
assert "the persona core is in the workspace, committed, with self/SOUL.md" bash -c "diff -q '$pkg/agent/SOUL.md' '$ws/SOUL.md' && [ -f '$ws/self/SOUL.md' ] && [ -z \"\$(git -C '$ws' status --porcelain)\" ]"
# The dev agent (ADR 0026): the same agent in its own workspace and agent folder, for the Editor and dev builds.
assert "the dev agent xrclaw-dev has its own name, workspace and agent folder" \
    [ "$(patched agents.entries.xrclaw-dev.name) $(patched agents.entries.xrclaw-dev.workspace) $(patched agents.entries.xrclaw-dev.agentDir)" = "xrclaw-dev $home/openclaw-workspaces/xrclaw-dev $home/.openclaw/agents/xrclaw-dev" ]
assert "... and is otherwise the demo agent: model, tools, sandbox" bash -c "
    python3 -I -c 'import json,sys;e=json.load(open(sys.argv[1]))[\"agents\"][\"entries\"];strip=lambda a:{k:v for k,v in a.items() if k not in (\"name\",\"workspace\",\"agentDir\")};sys.exit(strip(e[\"xrclaw\"])!=strip(e[\"xrclaw-dev\"]))' '$state/patch.json'"
wsdev="$home/openclaw-workspaces/xrclaw-dev"
assert "... with the persona core in its workspace, committed" bash -c "diff -q '$pkg/agent/SOUL.md' '$wsdev/SOUL.md' && [ -f '$wsdev/self/SOUL.md' ] && [ -z \"\$(git -C '$wsdev' status --porcelain)\" ]"
assert "the persona's skills are installed in both workspaces" bash -c "diff -rq '$pkg/agent/skills' '$ws/skills' && diff -rq '$pkg/agent/skills' '$wsdev/skills' && git -C '$ws' ls-files --error-unmatch skills > /dev/null"
assert "the probe asks both agents" bash -c "grep -q 'openclaw/xrclaw\"' '$state/calls' && grep -q 'openclaw/xrclaw-dev\"' '$state/calls'"
assert "the gateway service is installed with the token" bash -c "grep -q 'gateway install.*--token $token' '$state/calls'"
assert "memory is not tracked in the workspace" bash -c "mkdir -p '$ws/memory' && echo x > '$ws/memory/n.md' && [ -z \"\$(git -C '$ws' status --porcelain)\" ]"

# A re-run keeps the config, the token and the files the agent owns, and takes the persona core from the package.
echo "remembers" > "$ws/MEMORY.md"; echo "mine" > "$ws/self/SOUL.md"; echo "changed in the workspace" > "$ws/SOUL.md"
cp "$state/patch.json" "$fake/patch.first"
KEEP_HOME=1 install_gateway XRCLAW_MODEL= ANTHROPIC_API_KEY= --
assert "a re-run needs no provider settings and succeeds" bash -c "grep -q 'Installation successful' '$fake/out'"
assert "a re-run does not patch the config again" bash -c "! grep -q 'config patch' '$state/calls'"
assert "a re-run does not install OpenClaw or rebuild the image" bash -c "! grep -q 'install -g' '$state/calls' && ! grep -q '^podman build' '$state/calls'"
assert "a re-run does not reinstall the web search plugin" bash -c "! grep -q 'plugins install @openclaw/parallel-plugin' '$state/calls'"
assert "a re-run keeps MEMORY.md and self/SOUL.md" bash -c "[ \"\$(cat '$ws/MEMORY.md')\" = remembers ] && [ \"\$(cat '$ws/self/SOUL.md')\" = mine ]"
assert "a re-run restores the persona core and keeps the workspace edit in history" bash -c "diff -q '$pkg/agent/SOUL.md' '$ws/SOUL.md' && git -C '$ws' log --format=%s | grep -q 'Changes made in the workspace'"
assert "a re-run does not print the token again" bash -c "! grep -q '$token' '$fake/out'"

# A config from before the bootstrap settings: a re-run adds them, and keeps a limit set higher.
python3 -I -c 'import json,sys;p=sys.argv[1];d=json.load(open(p));del d["hooks"];del d["agents"]["defaults"]["bootstrapMaxChars"];json.dump(d,open(p,"w"))' "$home/.openclaw/openclaw.json"
KEEP_HOME=1 install_gateway XRCLAW_MODEL= ANTHROPIC_API_KEY= --
assert "a re-run adds the bootstrap limit and the self/SOUL.md hook to a config without them" bash -c "
    [ \"\$(python3 -I -c 'import json,sys;d=json.load(open(sys.argv[1]));print(d[\"agents\"][\"defaults\"][\"bootstrapMaxChars\"],d[\"hooks\"][\"internal\"][\"entries\"][\"bootstrap-extra-files\"][\"paths\"])' '$home/.openclaw/openclaw.json')\" = \"40000 ['self/SOUL.md']\" ]"
python3 -I -c 'import json,sys;p=sys.argv[1];d=json.load(open(p));d["agents"]["defaults"]["bootstrapMaxChars"]=90000;json.dump(d,open(p,"w"))' "$home/.openclaw/openclaw.json"
KEEP_HOME=1 install_gateway XRCLAW_MODEL= ANTHROPIC_API_KEY= --
assert "... and keeps a bootstrap limit that is set higher" bash -c "grep -q '\"bootstrapMaxChars\": 90000' '$home/.openclaw/openclaw.json'"

# A config from before the dev agent: a re-run adds it, with the model the demo agent has there.
python3 -I -c 'import json,sys;p=sys.argv[1];d=json.load(open(p));del d["agents"]["entries"]["xrclaw-dev"];d["agents"]["entries"]["xrclaw"]["model"]["primary"]="site/kept-model";json.dump(d,open(p,"w"))' "$home/.openclaw/openclaw.json"
KEEP_HOME=1 install_gateway XRCLAW_MODEL= ANTHROPIC_API_KEY= --
assert "a re-run adds a missing dev agent, with the model of the existing demo agent" bash -c "
    [ \"\$(python3 -I -c 'import json,sys;a=json.load(open(sys.argv[1]))[\"agents\"][\"entries\"][\"xrclaw-dev\"];print(a[\"workspace\"],a[\"model\"][\"primary\"])' '$home/.openclaw/openclaw.json')\" = '$home/openclaw-workspaces/xrclaw-dev site/kept-model' ]"

# A plugin that gained a tool: a re-run puts it into the allowlists of the existing config, and nothing else.
cp "$pkg/openclaw-plugin/openclaw.plugin.json" "$fake/manifest.bak"
python3 -I -c 'import json,sys;p=sys.argv[1];m=json.load(open(p));m["contracts"]["tools"].append("new_tool");json.dump(m,open(p,"w"))' "$pkg/openclaw-plugin/openclaw.plugin.json"
KEEP_HOME=1 install_gateway XRCLAW_MODEL= ANTHROPIC_API_KEY= --
assert "a plugin tool that is new reaches both allowlists of both agents on a re-run" bash -c "
    grep -q new_tool <(python3 -I -c 'import json,sys;t=json.load(open(sys.argv[1]))[\"agents\"][\"entries\"][\"xrclaw-dev\"][\"tools\"];print(t[\"alsoAllow\"],t[\"sandbox\"][\"tools\"][\"alsoAllow\"])' '$home/.openclaw/openclaw.json') &&
    [ \$(python3 -I -c 'import json,sys;print(str(json.load(open(sys.argv[1]))).count(\"new_tool\"))' '$home/.openclaw/openclaw.json') = 4 ]"
assert "... and that patch holds nothing but the allowlists" bash -c "[ \"\$(python3 -I -c 'import json,sys;d=json.load(open(sys.argv[1]));e=d[\"agents\"][\"entries\"];print(sorted(d), sorted(e), sorted(e[\"xrclaw\"]), sorted(e[\"xrclaw-dev\"][\"tools\"]))' '$state/patch.json')\" = \"['agents'] ['xrclaw', 'xrclaw-dev'] ['tools'] ['alsoAllow', 'sandbox']\" ]"
assert "... and the token of the config stays" bash -c "grep -q '$token' '$home/.openclaw/openclaw.json'"
cp "$fake/manifest.bak" "$pkg/openclaw-plugin/openclaw.plugin.json"

# What the script checks before it changes anything.
refused() { local why=$1; shift; ! install_gateway "$@" && grep -qi -- "$why" "$fake/out" && ! called 'config patch' && ! called '^podman build'; }
assert "a missing OpenClaw is refused, with the command that installs it" refused "install.sh | bash -s -- --version 2026.10.10" FAKE_OPENCLAW_VERSION= --
assert "another OpenClaw version is refused, naming both" refused "2026.9.1.*2026.10.10\|2026.10.10.*2026.9.1" FAKE_OPENCLAW_VERSION=2026.9.1 --
assert "Podman that is not rootless is refused" refused "rootless" FAKE_ROOTLESS=false --
assert "... and when Podman fails, its own error is in the message" refused "cannot chdir to /root: Permission denied" FAKE_PODMAN_ERROR="cannot chdir to /root: Permission denied" --
assert "root is refused: it runs as the user who has OpenClaw" refused "not as root" FAKE_UID=0 --
assert "a thinking level OpenClaw does not know is refused, naming the levels" refused "off, minimal, low" XRCLAW_THINKING=loud --
assert "it takes no arguments" refused "usage" -- --sandbox docker

# A config of another use, without our agents: they are added, and what is there stays.
rm -rf "$home" "$state"; mkdir -p "$home/.openclaw" "$state"
echo '{"agents":{"defaults":{"thinkingDefault":"high"},"entries":{"mine":{"name":"mine"}}},"gateway":{"port":18789,"auth":{"mode":"token","token":"theirtoken"}}}' > "$home/.openclaw/openclaw.json"
echo 'OTHER_KEY=1' > "$home/.openclaw/.env"
KEEP_HOME=1 install_gateway --; add_status=$?
live() { "$fake/pj" "$home/.openclaw/openclaw.json" "$1"; }
assert "a config without our agents gets both" bash -c "[ $add_status = 0 ] && grep -q 'Installation successful' '$fake/out' && [ '$(live agents.entries.xrclaw.name) $(live agents.entries.xrclaw-dev.name)' = 'xrclaw xrclaw-dev' ]"
assert "... and the gateway settings it lacks" [ "$(live gateway.bind) $(live gateway.http.endpoints.chatCompletions.enabled)" = "loopback true" ]
assert "... and keeps its own agent, settings and token" [ "$(live agents.entries.mine.name) $(live agents.defaults.thinkingDefault) $(live gateway.auth.token)" = "mine high theirtoken" ]
assert "... which the service gets" bash -c "grep -q 'gateway install.*--token theirtoken' '$state/calls'"
assert "... and keeps the other keys in .env" bash -c "grep -qx 'OTHER_KEY=1' '$home/.openclaw/.env' && grep -qx 'ANTHROPIC_API_KEY=key-for-test' '$home/.openclaw/.env'"
rm -rf "$home" "$state"; mkdir -p "$home/.openclaw" "$state"
echo '{"gateway":{"bind":"lan"}}' > "$home/.openclaw/openclaw.json"
lan_refused() { ! KEEP_HOME=1 install_gateway -- && grep -q loopback "$fake/out" && ! called 'config patch'; }
assert "a config that listens beyond loopback is refused" lan_refused

assert "without a terminal, a missing endpoint is refused and names the variables" refused "XRCLAW_MODEL_URL" ANTHROPIC_API_KEY= --
assert "without a terminal, a missing model is refused and names the variable" refused "XRCLAW_MODEL" XRCLAW_MODEL= --
assert "an endpoint that is none of the three is refused with the reason" refused "Could not resolve host" ANTHROPIC_API_KEY= XRCLAW_MODEL_URL=https://bad.example/v1 XRCLAW_MODEL_API_KEY=k0 XRCLAW_MODEL=site/x --
assert "a model that does not fit the detected endpoint is refused" refused "does not fit" ANTHROPIC_API_KEY= XRCLAW_MODEL_URL=http://ollama.test:11434 XRCLAW_MODEL=anthropic/x --

# On a terminal: the base URL and the API key (each from a variable when one is set), then the type of the endpoint,
# detected, then the model from a numbered list of the models the endpoint lists (sorted).
# install_on_tty <typed lines> [VAR=value ...]: no model settings preset.
install_on_tty() {
    local typed=$1; shift
    rm -rf "$home" "$state"; mkdir -p "$home" "$state"; : > "$state/calls"
    printf "$typed" | env HOME="$home" PATH="$fake/bin:$PATH" XRCLAW_PROBE_RETRIES=1 XRCLAW_PROBE_INTERVAL=0 \
        XRCLAW_OS_RELEASE="$fake/os-release" \
        XRCLAW_MODEL= ANTHROPIC_API_KEY= $no_model_env "$@" \
        python3 -I -c 'import pty,signal,sys; signal.alarm(60); sys.exit(pty.spawn(sys.argv[1:]) >> 8)' "$pkg/install.sh" > "$fake/out" 2>&1
}
install_on_tty 'https://llm.example.org/v1/\nk1\n0\n2\n'; tty_status=$?
assert "the questions name the variables that would answer them" bash -c "grep -q 'Base URL of the model endpoint (or set XRCLAW_MODEL_URL)' '$fake/out' && grep -q 'API key (or set XRCLAW_MODEL_API_KEY' '$fake/out'"
assert "the endpoint type is detected: OpenAI-compatible" bash -c "grep -q 'Endpoint type: openai-compatible' '$fake/out'"
assert "a number outside the list is named and asked for again" bash -c "grep -q '0 is not a number from 1 to 2' '$fake/out'"
assert "the models come from the base URL, as a numbered list" bash -c "grep -q 'curl.*https://llm.example.org/v1/models' '$state/calls' && grep -q '2) site/model-b' '$fake/out'"
assert "... and the chosen number is the model" bash -c "[ $tty_status = 0 ] && grep -q 'Installation successful' '$fake/out' && [ \"\$('$fake/pj' '$state/patch.json' agents.entries.xrclaw.model.primary)\" = site/model-b ]"
assert "... with the key in a header on stdin, never on the command line" bash -c "grep -qx 'Authorization: Bearer k1' '$state/curl_headers' && ! grep -q k1 '$state/calls'"
assert "... and the base URL without its trailing slash" [ "$("$fake/pj" "$state/patch.json" models.providers.site.baseUrl)" = https://llm.example.org/v1 ]
install_on_tty 'https://bad.example/v1\nk0\nhttps://llm.example.org/v1\nk1\n1\n'; tty_status=$?
assert "an endpoint that cannot be used is named with the reason, and URL and key are asked for again" bash -c "
    grep -q 'cannot use https://bad.example/v1: curl: (6) Could not resolve host' '$fake/out' && [ $tty_status = 0 ] &&
    grep -qx 'SITE_API_KEY=k1' '$home/.openclaw/.env' && [ \"\$('$fake/pj' '$state/patch.json' models.providers.site.baseUrl)\" = https://llm.example.org/v1 ]"
install_on_tty 'http://ollama.test:11434/v1\n2\n'
assert "the endpoint type is detected: Ollama, at /api/tags, and asks no key" bash -c "
    grep -q 'Endpoint type: ollama' '$fake/out' && grep -q 'curl.*http://ollama.test:11434/api/tags' '$state/calls' && ! grep -q 'API key' '$fake/out' &&
    [ \"\$('$fake/pj' '$state/patch.json' agents.entries.xrclaw.model.primary)\" = ollama/qwen3.8:27b ]"
assert "... with the native URL, without the /v1 typed" [ "$("$fake/pj" "$state/patch.json" models.providers.ollama.baseUrl)" = http://ollama.test:11434 ]
install_on_tty '1\n' ANTHROPIC_API_KEY=key-a
assert "ANTHROPIC_API_KEY alone means Anthropic: its variable is named, not its value" bash -c "
    grep -q 'API key: from ANTHROPIC_API_KEY' '$fake/out' && grep -q 'Endpoint type: anthropic' '$fake/out' && ! grep -q key-a '$fake/out'"
assert "... and its models are listed with the key and version headers" bash -c "
    grep -q 'curl.*https://api.anthropic.com/v1/models' '$state/calls' && grep -qx 'x-api-key: key-a' '$state/curl_headers' &&
    grep -q '^anthropic-version: ' '$state/curl_headers' && [ \"\$('$fake/pj' '$state/patch.json' agents.entries.xrclaw.model.primary)\" = anthropic/model-a ]"
install_on_tty '2\n' XRCLAW_MODEL_URL=https://proxy.example/anthropic XRCLAW_MODEL_API_KEY=k-proxy
assert "an Anthropic API at another URL (a third-party provider) is detected by its model list" bash -c "
    grep -q 'Endpoint type: anthropic-compatible' '$fake/out' && [ \"\$('$fake/pj' '$state/patch.json' agents.entries.xrclaw.model.primary)\" = site/model-b ]"
assert "... and becomes a provider of its own with the Anthropic Messages API" \
    [ "$("$fake/pj" "$state/patch.json" models.providers.site.baseUrl) $("$fake/pj" "$state/patch.json" models.providers.site.api)" = "https://proxy.example/anthropic anthropic-messages" ]
install_on_tty '1\n' XRCLAW_MODEL_URL=https://llm.example.org/v1 XRCLAW_MODEL_API_KEY=k-secret-9 OPENAI_API_KEY=k-other
assert "URL and key from XRCLAW_MODEL_URL and XRCLAW_MODEL_API_KEY: named, values not shown, nothing asked" bash -c "
    grep -q 'Base URL: from XRCLAW_MODEL_URL' '$fake/out' && grep -q 'API key: from XRCLAW_MODEL_API_KEY' '$fake/out' &&
    ! grep -q 'k-secret-9' '$fake/out' && ! grep -q 'Base URL of the model endpoint' '$fake/out' && grep -qx 'SITE_API_KEY=k-secret-9' '$home/.openclaw/.env'"
install_on_tty '1\n' OPENAI_BASE_URL=https://llm.example.org/v1 OPENAI_API_KEY=k-openai
assert "without them, OPENAI_BASE_URL and OPENAI_API_KEY are used and named" bash -c "
    grep -q 'Base URL: from OPENAI_BASE_URL' '$fake/out' && grep -q 'API key: from OPENAI_API_KEY' '$fake/out' && grep -qx 'SITE_API_KEY=k-openai' '$home/.openclaw/.env'"
install_on_tty '1\n' OLLAMA_HOST=ollama.test:11434
assert "... and OLLAMA_HOST, also without a scheme" bash -c "grep -q 'Base URL: from OLLAMA_HOST' '$fake/out' && [ \"\$('$fake/pj' '$state/patch.json' models.providers.ollama.baseUrl)\" = http://ollama.test:11434 ]"

# Hosts that were not tested: a warning, no refusal.
printf 'ID=debian\nVERSION_ID="12"\n' > "$fake/os-debian"
install_gateway XRCLAW_OS_RELEASE="$fake/os-debian" --; os_status=$?
assert "an untested distribution is only a warning" bash -c "[ $os_status = 0 ] && grep -qi untested '$fake/out'"
assert "... that names the distribution" bash -c "grep -q 'not Ubuntu 24.04 or newer (debian-12)' '$fake/out'"
install_gateway FAKE_ARCH=aarch64 --; arch_status=$?
assert "an untested architecture is only a warning" bash -c "[ $arch_status = 0 ] && grep -qi untested '$fake/out'"
assert "... that names the architecture only, not Ubuntu 24.04 as untested" bash -c "grep -q 'aarch64, not x86_64' '$fake/out' && ! grep -q 'not Ubuntu' '$fake/out'"
install_gateway --
assert "Ubuntu 24.04 on x86_64 gives no warning" bash -c "! grep -qi untested '$fake/out'"

# Endpoints from the environment, without a terminal.
install_gateway ANTHROPIC_API_KEY= XRCLAW_MODEL=ollama/qwen3.8:27b XRCLAW_MODEL_URL=http://ollama.test:11434 --
assert "Ollama sets the native base URL" [ "$(patched models.providers.ollama.baseUrl)" = "http://ollama.test:11434" ]
install_gateway ANTHROPIC_API_KEY= XRCLAW_MODEL=site/some-model XRCLAW_MODEL_URL=https://llm.example.org/v1 XRCLAW_MODEL_API_KEY=k1 --
assert "an OpenAI-compatible endpoint is a provider that reads its key from the environment" \
    [ "$(patched models.providers.site.baseUrl) $(patched models.providers.site.api) $(patched models.providers.site.apiKey) $(patched models.providers.site.models.0.id)" = 'https://llm.example.org/v1 openai-completions ${SITE_API_KEY} some-model' ]
assert "... and the key is in .env" bash -c "grep -qx 'SITE_API_KEY=k1' '$home/.openclaw/.env'"

# The thinking level (#390): off unless XRCLAW_THINKING says otherwise, for both agents.
assert "the agents think off by default" [ "$(patched agents.entries.xrclaw.thinkingDefault) $(patched agents.entries.xrclaw-dev.thinkingDefault) $(patched agents.defaults.thinkingDefault)" = "off off off" ]
install_gateway XRCLAW_THINKING=low --
assert "XRCLAW_THINKING sets the thinking level of both agents and of the defaults" [ "$(patched agents.entries.xrclaw.thinkingDefault) $(patched agents.entries.xrclaw-dev.thinkingDefault) $(patched agents.defaults.thinkingDefault)" = "low low low" ]

# Fallback models (#390): none unless XRCLAW_MODEL_FALLBACKS lists some, from the models the endpoint lists.
assert "no fallbacks by default" bash -c "! grep -q fallbacks '$state/patch.json'"
install_gateway XRCLAW_MODEL_FALLBACKS=anthropic/model-a,anthropic/model-b --
assert "XRCLAW_MODEL_FALLBACKS becomes the fallbacks of both agents" [ "$(patched agents.entries.xrclaw.model.fallbacks) $(patched agents.entries.xrclaw-dev.model.fallbacks)" = '["anthropic/model-a", "anthropic/model-b"] ["anthropic/model-a", "anthropic/model-b"]' ]
assert "a fallback the endpoint does not list is refused, naming it" refused "anthropic/nope" XRCLAW_MODEL_FALLBACKS=anthropic/model-a,anthropic/nope --

# The model entry of a provider of the site (#390): what the endpoint's model list reports, and nothing else.
install_gateway ANTHROPIC_API_KEY= XRCLAW_MODEL=site/model-a XRCLAW_MODEL_URL=https://caps.example/anthropic XRCLAW_MODEL_API_KEY=k1 --
assert "an Anthropic-style list gives the model's thinking, images, context window and output limit" \
    [ "$(patched models.providers.site.models.0.reasoning) $(patched models.providers.site.models.0.input) $(patched models.providers.site.models.0.contextWindow) $(patched models.providers.site.models.0.maxTokens)" = 'true ["text", "image"] 200000 64000' ]
assert "a model that thinks gets the thinking level as its own parameter (off by default)" [ "$(patched agents.defaults.models.site/model-a.params.thinking)" = off ]
install_gateway ANTHROPIC_API_KEY= XRCLAW_THINKING=low XRCLAW_MODEL=site/model-a XRCLAW_MODEL_URL=https://caps.example/anthropic XRCLAW_MODEL_API_KEY=k1 --
assert "... and XRCLAW_THINKING sets it" [ "$(patched agents.defaults.models.site/model-a.params.thinking)" = low ]
install_gateway ANTHROPIC_API_KEY= XRCLAW_MODEL=site/model-b XRCLAW_MODEL_URL=https://caps.example/anthropic XRCLAW_MODEL_API_KEY=k1 --
assert "a model the list says cannot think or see is entered that way, with no limits it did not report" \
    [ "$(patched models.providers.site.models.0.reasoning) $(patched models.providers.site.models.0.input)" = 'false ["text"]' ] && bash -c "! grep -q 'contextWindow\|maxTokens\|params' '$state/patch.json'"
install_gateway ANTHROPIC_API_KEY= XRCLAW_MODEL=site/model-a XRCLAW_MODEL_URL=https://caps.example/v1 XRCLAW_MODEL_API_KEY=k1 --
assert "an OpenAI-style list gives the context window it reports and nothing more" \
    [ "$(patched models.providers.site.models.0.contextWindow)" = 128000 ] && bash -c "! grep -q 'reasoning\|\"input\"\|maxTokens' '$state/patch.json'"
assert "... and the installer names what the endpoint did not report" bash -c "grep -q 'reasoning, input, maxTokens not reported by the endpoint' '$fake/out'"

# The nightly compaction of the agents' session (#390): one cron job per agent, found again by its declaration key.
install_gateway --
assert "a fresh install adds the nightly compaction for both agents, each under a declaration key of its own" bash -c "
    [ \$(grep -c '^openclaw cron add' '$state/calls') = 2 ] && grep -q 'cron add.*--declaration-key xrclaw-compact-xrclaw --' '$state/calls' && grep -q 'cron add.*--declaration-key xrclaw-compact-xrclaw-dev --' '$state/calls'"
assert "... at 03:00, in the timezone of the OpenClaw Server unless XRCLAW_CRON_TZ is set" bash -c "grep -q -- '--cron 0 3 \* \* \*' '$state/calls' && ! grep -q -- '--tz' '$state/calls'"
assert "... after the probe, as the cron job needs the running OpenClaw Server" bash -c "
    grep -n 'cron add' '$state/calls' | head -1 | cut -d: -f1 > '$fake/n1'; grep -n 'openclaw/xrclaw-dev' '$state/calls' | head -1 | cut -d: -f1 > '$fake/n2'
    [ \$(cat '$fake/n1') -gt \$(cat '$fake/n2') ]"
assert "... running the script of the package for the agent, from the folder of the installer" bash -c "
    grep -q 'cron add.*compact-session.sh.*xrclaw-dev' '$state/calls' && [ -x '$home/.openclaw/xrclaw/compact-session.sh' ] && diff -q '$pkg/compact-session.sh' '$home/.openclaw/xrclaw/compact-session.sh'"
assert "... and the installer lists the jobs at the end" bash -c "grep -q '^openclaw cron list' '$state/calls'"
KEEP_HOME=1 install_gateway XRCLAW_CRON_TZ=Europe/Berlin XRCLAW_MODEL= ANTHROPIC_API_KEY= --
assert "a re-run adds the jobs again under the same keys, and XRCLAW_CRON_TZ sets the timezone" bash -c "
    [ \$(grep -c -- '--declaration-key xrclaw-compact-xrclaw --' '$state/calls') = 1 ] && [ \$(grep -c -- '--tz Europe/Berlin' '$state/calls') = 2 ]"

# compact-session.sh: "Already compacted" and a session that is not there yet are no failures; any other error is.
mkdir -p "$fake/cs"
compact_with() {  # compact_with <exit code> <output>: the script against an openclaw that answers so
    printf '#!/bin/sh\necho "$*" > "%s/cs/args"; echo "%s"; exit %s\n' "$fake" "$2" "$1" > "$fake/cs/openclaw"; chmod +x "$fake/cs/openclaw"
    PATH="$fake/cs:$PATH" sh "$repo/openclaw-server-package/compact-session.sh" xrclaw-dev > "$fake/cs/out" 2>&1
}
compact_with 0 '{"ok":true}'; status=$?
assert "the compaction script compacts the session of the agent and succeeds" bash -c "[ $status = 0 ] && grep -qx 'sessions compact agent:xrclaw-dev:openai-user:xrclaw --agent xrclaw-dev --json' '$fake/cs/args'"
compact_with 1 'Error: Already compacted'; status=$?
assert "... treats Already compacted as success" [ $status = 0 ]
compact_with 1 'Session agent:xrclaw-dev:openai-user:xrclaw not found.'; status=$?
assert "... and so is a session that does not exist yet (the client has not talked to the agent)" [ $status = 0 ]
compact_with 127 'compact-session.sh: openclaw: command not found'; status=$?
assert "... but not a missing openclaw command" [ $status = 127 ]
compact_with 3 'Error: gateway unreachable'; status=$?
assert "... fails with the exit code of any other error, showing it" bash -c "[ $status = 3 ] && grep -q 'gateway unreachable' '$fake/cs/out'"

# The probe decides the result.
failing_probe_fails() { ! install_gateway FAKE_PROBE=fail XRCLAW_PROBE_RETRIES=3 -- && grep -q "the probe failed" "$fake/out" && ! grep -q "Installation successful" "$fake/out"; }
assert "a failing probe fails the install and says so" failing_probe_fails
assert "... showing its progress while it waits" bash -c "grep -q 'waiting for the agent xrclaw: try 3 of 3' '$fake/out'"
assert "... and the OpenClaw Server's last error" bash -c "grep -q 'last error of the OpenClaw Server: SandboxProvisioningError: the sandbox cannot start' '$fake/out'"
assert "... and the last words say it failed and what to check" bash -c "tail -8 '$fake/out' | grep -q 'Installation failed' && tail -8 '$fake/out' | grep -q 'journalctl --user -u openclaw-gateway'"

# The end: success, the token's place and a tunnel test to run on the laptop.
install_gateway OPENCLAW_GATEWAY_SSH=me@gw.example:2222 --
token=$(patched gateway.auth.token)
assert "a successful install ends with the tunnel test for the laptop" bash -c "
    tail -12 '$fake/out' | grep -q 'Installation successful' && grep -qF 'ssh -f -o ExitOnForwardFailure=yes -L 18790:127.0.0.1:18789 ssh://me@gw.example:2222 sleep 10' '$fake/out'"
assert "... says nothing about SSH keys, and does not print the token" bash -c "! grep -q 'authorized_keys' '$fake/out' && ! grep -q '$token' '$fake/out'"
# Pasted on a laptop: stubs for ssh (the remote files are those of the fresh HOME) and curl.
mkdir -p "$fake/laptop/bin" "$fake/laptop/UserSettings"
printf '#!/bin/sh\ncase "$*" in *"cat .openclaw/openclaw.json"*) cat "%s/.openclaw/openclaw.json" ;; esac\n' "$home" > "$fake/laptop/bin/ssh"
printf '#!/bin/sh\necho "$*" > "%s/laptop/curl_args"; cat > "%s/laptop/curl_headers"\n' "$fake" "$fake" > "$fake/laptop/bin/curl"
chmod +x "$fake/laptop/bin/ssh" "$fake/laptop/bin/curl"
grep -E '^ +(ssh|curl) ' "$fake/out" | (cd "$fake/laptop" && PATH="$fake/laptop/bin:$PATH" bash)
assert "... which, pasted, asks the model list with the token, kept off the command line" bash -c "
    grep -qx 'Authorization: Bearer $token' '$fake/laptop/curl_headers' && grep -q '127.0.0.1:18790/v1/models' '$fake/laptop/curl_args' && ! grep -q '$token' '$fake/laptop/curl_args'"
assert "... and writes the token file" [ "$(cat "$fake/laptop/UserSettings/OpenClawToken.txt")" = "$token" ]
assert "the probe sends the token in a header on stdin, never on the command line of curl" bash -c "! grep '^curl' '$state/calls' | grep -q '$token'"
failed_step_is_named() { ! install_gateway FAKE_NPM_FAIL=1 -- && tail -4 "$fake/out" | grep -q 'Installation failed at step "Plugin xrclaw"' && tail -4 "$fake/out" | grep -q 'run install.sh again'; }
assert "a command that fails unexpectedly ends with the failed step and what to do" failed_step_is_named
assert "... and npm's errors are shown, not silenced" bash -c "grep -q 'npm error ENOSPC' '$fake/out' && ! grep -q '^npm install.*--silent' '$state/calls'"
assert "too little free disk is refused before anything is installed, with how much is needed" refused "free disk" FAKE_FREE_KB=45000 --
echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
