# XR Claw OpenClaw Server package

Configures an installed OpenClaw as the OpenClaw Server for XR Claw: the `xrclaw` plugin, the persona core of the agent Momo and a sandbox for its tools. Momo is installed twice, as in ADR 0026 of XR Claw: `xrclaw` for the demo environment (demo builds of the headset app) and `xrclaw-dev` for development (the Unity Editor and dev builds), each with its own workspace and memory, sharing the model, the plugin and the sandbox. `install.sh` sets all of it up as a systemd user service of the user who runs it. The OpenClaw Server listens on **loopback only**; the XR Claw Server reaches it over an SSH tunnel.

Not part of this package: speech-to-text (Whisper), text-to-speech and the voice analysis server. They run on the XR Claw Server; see `docs/operations/` of XR Claw. You also provide the language model.

## Requirements

- Ubuntu 24.04 or newer, x86_64 (other systems only get a warning, they are untested), 3 GB of free disk, internet access for the install.
- OpenClaw 2026.10.10, installed by the user who runs `install.sh`: `curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version 2026.10.10 --no-prompt --no-onboard`.
- **Rootless** Podman (`sudo apt install podman`).
- SSH access for the XR Claw Server to that user.
- An API key or endpoint for a model (see below).

## Install

```sh
tar -xzf xr-claw-openclaw-server-<version>.tar.gz && cd xr-claw-openclaw-server-<version>
./install.sh                          # asks for what the environment does not give
```

Run it as the user who installed OpenClaw, not as root. It checks the OpenClaw version, the free disk and Podman, turns lingering on, asks for the model endpoint's base URL and API key unless the environment has them (below), detects the endpoint's type from what it answers, and offers the endpoint's models as a numbered list. When the endpoint cannot be used, it says why and asks for URL and key again. A config that already has other settings keeps them; the script adds the two agents and what else is missing, and refuses a config that listens beyond loopback.

Its last step is a probe: a chat request to each agent, `xrclaw` and `xrclaw-dev`, on `127.0.0.1:18789`. It always ends with one message: `Installation successful` and the commands to run on the laptop; or `Installation failed`, the cause or the step that failed, and what to do. After a fix, run it again: it keeps what is done.

### Model endpoint

| Variable | Holds | Used when it is not set |
|---|---|---|
| `XRCLAW_MODEL_URL` | the base URL, e.g. `https://host/v1`, `http://host:11434`, `https://host/anthropic` | `OPENAI_BASE_URL`, then `OLLAMA_HOST`, then `https://api.anthropic.com` when `ANTHROPIC_API_KEY` is set |
| `XRCLAW_MODEL_API_KEY` | its API key (none for Ollama) | `OPENAI_API_KEY` with `OPENAI_BASE_URL`, `ANTHROPIC_API_KEY` with `api.anthropic.com` |
| `XRCLAW_MODEL` | the model, as the installer lists it: `ollama/<model>`, `anthropic/<model>` (api.anthropic.com), `site/<model>` (any other endpoint) | asked for on a terminal |

The script prints which variable a value came from, never the value. Without a terminal, all three must be set (the key only for an endpoint that needs one).

The endpoint's type comes from what it answers:

| Type | Recognised by | Configured as |
|---|---|---|
| Ollama | an answer on `/api/tags` | provider `ollama`, the native URL (a `/v1` typed is dropped: tool calls break on it) |
| Anthropic | a model list of the Anthropic API at `api.anthropic.com` | OpenClaw's own provider `anthropic` |
| Anthropic-compatible | a model list of the Anthropic API elsewhere, e.g. a third-party inference provider | provider `site`, `api: anthropic-messages` |
| OpenAI-compatible | a model list of the OpenAI API (`/models`) | provider `site`, `api: openai-completions` |

### Model settings

Optional, read from the environment; the defaults give what an unattended install did before.

| Variable | Holds | Default |
|---|---|---|
| `XRCLAW_THINKING` | the thinking level of both agents: `off`, `minimal`, `low`, `medium`, `high`, `xhigh`, `adaptive`, `max` or `ultra` | `off` |
| `XRCLAW_MODEL_FALLBACKS` | models to try when the model fails, as `XRCLAW_MODEL` (`site/<model>`), comma separated, from the same endpoint | none: one failure of the provider ends the turn |
| `XRCLAW_CRON_TZ` | the timezone of the nightly compaction (below), an IANA name such as `Europe/Berlin` | the timezone of the OpenClaw Server |

For a provider `site` (an Anthropic- or OpenAI-compatible endpoint) the installer writes into the model's entry what the endpoint's model list reports: `reasoning` and `input` (images) from the `capabilities` of an Anthropic-style list, `contextWindow` from `max_input_tokens` or `context_length`, `maxTokens` from `max_tokens`. What the list does not report stays out, so OpenClaw's defaults apply, and the installer names those fields; set them by hand in `models.providers.site.models` of `~/.openclaw/openclaw.json` when the defaults do not fit the model (a model that thinks but is listed without `reasoning` does not expose its thinking). For a model that thinks it also sets `agents.defaults.models.<model>.params.thinking` to `XRCLAW_THINKING`. Ollama and the Anthropic API are described by OpenClaw itself (it discovers an Ollama model's capabilities from `/api/show`), so the installer writes no model entry for them. Fallbacks from another provider (`agents.entries.<agent>.model.fallbacks`, a list of `<provider>/<model>`), a `reasoningDefault` (`stream` on ours), a different per-model `params.thinking` (`low` for DeepSeek on ours) and the memory search of our own OpenClaw Server are site tuning: add them to `~/.openclaw/openclaw.json` yourself.

### Nightly compaction

For each agent the installer adds the cron job `<agent>-session-nightly-compact`, at 03:00, which runs `~/.openclaw/xrclaw/compact-session.sh <agent>` (a copy of the package's script) to compact the session of the XR Claw client (`agent:<agent>:openai-user:xrclaw`), so it does not grow without bound. A re-run replaces the job (its declaration key is `xrclaw-compact-<agent>`) and the script. A session that is already compacted, or that does not exist yet, is no failure. The installer ends with the list of the cron jobs. OpenClaw adds the heartbeat and, with the `memory-core` plugin, the job `Memory Dreaming Promotion` itself; a backup job (`openclaw backup git create --repository <path> --all`) is up to the site.

Keys go to `~/.openclaw/.env` (mode 600), never into the config. The persona was developed and demonstrated with DeepSeek V4.1 Flash behind an OpenAI-compatible endpoint; the agent needs a model with tool calling, and another model changes its tone and speed. Change the model later with `openclaw config set agents.entries.xrclaw.model.primary <provider/model>`.

## Connect XR Claw

The XR Claw client never connects to the OpenClaw Server directly. On the laptop that runs the XR Claw Server (`start-xr-claw-services.sh`):

1. Test the SSH tunnel with the two commands the installer printed.
2. Set the target once: `<user>@<OpenClaw Server>`, or `<user>@<OpenClaw Server>:<port>` for another SSH port, in the environment variable `OPENCLAW_GATEWAY_SSH` or as the one line of `UserSettings/OpenClawGatewaySsh.txt`. There is no default.
3. Put the OpenClaw Server's token in `UserSettings/OpenClawToken.txt` (or `OPENCLAW_GATEWAY_TOKEN`). The installer prints the command that reads it from the server, not the token.
4. Run `./start-xr-claw-services.sh` (cable mode) or `./start-xr-claw-services.sh --wifi` (headset over Wi-Fi). It opens the tunnel to port 18789.

The printed commands use `<user>@<the server's name>`, or the target in `OPENCLAW_GATEWAY_SSH` when it is set while the installer runs.

Do not open port 18789 to the network and do not put the OpenClaw Server behind a public proxy: the token is the only protection of an agent that runs tools.

## What leaves the OpenClaw Server

- The agent's prompts and replies go to your model provider.
- The agent's web search (`tools.web.search`, provider `parallel-free`) sends search terms to a third party. To turn it off: `openclaw config set tools.web.search.enabled false --strict-json`.
- Sandboxed tools run in a rootless container with all capabilities dropped, a read-only root file system and no access to the workspace, but with `network: bridge`: they can reach the OpenClaw Server's network and the internet, as the agent narrates web lookups. For a stricter setup set `agents.entries.xrclaw.sandbox.docker.network` to `none`; web lookups then fail. Block the container's access to your internal network at the firewall in either case.
- `tools.elevated` (exec outside the sandbox) is off. Keep it off.

## Update and operate

- Update: unpack the new tarball and run `install.sh` again. It needs no provider settings then. It upgrades the plugin and the persona core and keeps the config, the token, the provider keys and the files Momo owns (`self/SOUL.md`, `MEMORY.md`, `USER.md`, `memory/`). Only the agents' tool allowlists follow the new plugin, so a tool it adds is allowed, and settings of the new template that the config lacks are added. A change made to `SOUL.md`, `IDENTITY.md` or `AGENTS.md` in the workspace is committed to the workspace's git history first, then replaced.
- The package needs the OpenClaw version in `OPENCLAW_VERSION` of `install.sh`; the script does not install or update OpenClaw.
- Logs: `journalctl --user -u openclaw-gateway -f`. Health: `openclaw doctor`.
- Config: `~/.openclaw/openclaw.json` (mode 600). Check it with `openclaw config validate`.

## Files

| File | Purpose |
|---|---|
| `install.sh` | the installer |
| `compact-session.sh` | the script of the nightly compaction job, copied to `~/.openclaw/xrclaw/` |
| `openclaw.template.json` | the config the installer fills in and applies once, on a new install |
| `workspace.gitignore` | `.gitignore` of the agent's workspace (memory and notes stay out of git) |
| `openclaw-plugin/` | the `xrclaw` OpenClaw plugin: tools and HTTP routes for XR Claw |
| `agent/` | the persona core of the agent: `SOUL.md`, `IDENTITY.md`, `AGENTS.md`, `skills/` (installed into both workspaces) |
