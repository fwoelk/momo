# XR Claw OpenClaw Server package

Turns an installed OpenClaw into the OpenClaw Server for XR Claw: the `xrclaw` plugin, the persona core of the agent Momo, and a sandbox for its tools. `install.sh` sets it up as a systemd user service listening on **loopback only**; the XR Claw Server reaches it over an SSH tunnel.

Momo is installed twice (ADR 0026 of XR Claw), each with its own workspace and memory, sharing model, plugin and sandbox:

| Agent | For |
| --- | --- |
| `xrclaw` | demo: release builds of the headset app |
| `xrclaw-dev` | development: the Unity Editor and dev builds |

Not included: speech-to-text, text-to-speech and voice analysis (they run on the XR Claw Server, see `docs/operations/` of XR Claw), and the language model, which you provide.

## Requirements

- Ubuntu 24.04 or newer, x86_64 (others get a warning and are untested), 3 GB free disk, internet during the install.
- OpenClaw 2026.10.10, installed by the user who will run `install.sh`:
  `curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version 2026.10.10 --no-prompt --no-onboard`
- **Rootless** Podman: `sudo apt install podman`.
- SSH access to that user for the XR Claw Server.
- A model endpoint with tool calling.

## Install

```sh
tar -xzf xr-claw-openclaw-server-<version>.tar.gz && cd xr-claw-openclaw-server-<version>
./install.sh            # as the user who installed OpenClaw, not root
```

It checks OpenClaw, disk and Podman, turns on lingering, asks for the model endpoint (unless the environment gives it, below), detects the endpoint's type, and lists its models; when the endpoint cannot be used it says why and asks for URL and key again. An existing config keeps its other settings; the script adds the two agents and what is missing, and refuses a config that listens beyond loopback.

It ends with a chat probe of both agents on `127.0.0.1:18789`, and one verdict: `Installation successful` with the commands to run on the Mac, or `Installation failed` with the cause and what to do. Run it again after a fix: it keeps what is done (except a new config whose agents never answered: then it asks for endpoint and model again).

### Model endpoint

| Variable | Holds | Falls back to |
| --- | --- | --- |
| `XRCLAW_MODEL_URL` | base URL: `https://host/v1`, `http://host:11434`, `https://host/anthropic` | `OPENAI_BASE_URL`, then `OLLAMA_HOST`, then `https://api.anthropic.com` if `ANTHROPIC_API_KEY` is set |
| `XRCLAW_MODEL_API_KEY` | its key (none for Ollama) | `OPENAI_API_KEY` with `OPENAI_BASE_URL`; `ANTHROPIC_API_KEY` with api.anthropic.com |
| `XRCLAW_MODEL` | `ollama/<model>`, `anthropic/<model>` (api.anthropic.com), or `site/<model>` (any other endpoint) | asked on a terminal |

The script prints which variable a value came from, never the value. Without a terminal all three must be set (the key only where needed). Modes that change nothing, used by the XR Claw Installer: `--ask-model` asks, checks and writes the three variables to file descriptor 3; `--has-model` succeeds when a run would keep the existing model; `--list-models` and `--show-model` (see the header of `install.sh`).

| Endpoint type | Recognised by | Configured as |
| --- | --- | --- |
| Ollama | an answer on `/api/tags` | provider `ollama`, native URL (a typed `/v1` is dropped: tool calls break on it) |
| Anthropic | Anthropic model list at api.anthropic.com | OpenClaw's provider `anthropic` |
| Anthropic-compatible | Anthropic model list elsewhere | provider `site`, `api: anthropic-messages` |
| OpenAI-compatible | OpenAI model list (`/models`) | provider `site`, `api: openai-completions` |

### Model settings

Optional, from the environment:

| Variable | Holds | Default |
| --- | --- | --- |
| `XRCLAW_THINKING` | thinking level of both agents: `off`, `minimal`, `low`, `medium`, `high`, `xhigh`, `adaptive`, `max`, `ultra` | `off` |
| `XRCLAW_MODEL_FALLBACKS` | comma-separated models from the same endpoint (`site/<model>`) to try when the model fails | none: one provider failure ends the turn |
| `XRCLAW_CRON_TZ` | IANA timezone of the nightly compaction | the server's |

**For a `site` provider** the installer writes into the model entry what the endpoint's list reports: `reasoning` and `input` (images) from Anthropic-style `capabilities` or SAIA-style `input`/`output`, `contextWindow` from `max_input_tokens` or `context_length`, `maxTokens` from `max_tokens`. It names the fields the list lacks; set those by hand in `models.providers.site.models` of `~/.openclaw/openclaw.json` if OpenClaw's defaults do not fit (a thinking model listed without `reasoning` hides its thinking). A thinking model also gets `agents.defaults.models.<model>.params.thinking` = `XRCLAW_THINKING`; fallbacks get entries of their own.

**Turning reasoning off.** With thinking `off`, OpenClaw sends no reasoning field to an OpenAI-compatible endpoint, and many models then reason anyway. So the installer probes each model with three short requests and declares the switch that works: `compat.reasoningEffortMap` `off: "none"`, or `compat.thinkingFormat: "qwen-chat-template"`. Where nothing turns it off, it takes the lowest effort that clearly reasons less (`off: "low"`, e.g. SAIA's Mistral Large 4 and GLM-5.3) and says so. A model that reasons unasked gets `reasoning: true`; one that nothing lowers is named.

Ollama and the Anthropic API describe themselves to OpenClaw (Ollama via `/api/show`), so no model entry is written. Site tuning stays yours in `~/.openclaw/openclaw.json`: fallbacks from another provider (`agents.entries.<agent>.model.fallbacks`), `reasoningDefault` (`stream` on ours), per-model `params.thinking` (`low` for DeepSeek on ours), memory search.

Keys go to `~/.openclaw/.env` (mode 600), never into the config. The persona was built and demonstrated with DeepSeek V4.1 Flash behind an OpenAI-compatible endpoint; another model changes tone and speed. Change it later: `openclaw config set agents.entries.xrclaw.model.primary <provider/model>`.

### Nightly compaction

Each agent gets the cron job `<agent>-session-nightly-compact` at 03:00, which runs `~/.openclaw/xrclaw/compact-session.sh <agent>` on the XR Claw client's session (`agent:<agent>:openai-user:xrclaw`) so it does not grow without bound. A session already compacted, or not yet existing, is no failure. A re-run replaces job (key `xrclaw-compact-<agent>`) and script; the installer ends by listing all cron jobs. OpenClaw adds its heartbeat and, with `memory-core`, `Memory Dreaming Promotion`. Backups (`openclaw backup git create --repository <path> --all`) are up to you.

## Connect XR Claw

The client never connects directly. On the Mac running the XR Claw Server:

1. Test the tunnel with the two commands the installer printed (they use `<user>@<server name>`, or `OPENCLAW_SSH` if set during the install).
2. Set the SSH target and the token as in [Connecting](../docs/operations/openclaw-server.md#connecting). The installer prints the command that reads the token, not the token.
3. Run `./start-xr-claw-services.sh` (cable mode) or `--wifi`. It opens the tunnel to port 18789.

> [!CAUTION]
> Never open port 18789 to the network or put it behind a public proxy: the token is the only protection of an agent that runs tools.

## What leaves the OpenClaw Server

| What | To | Change it |
| --- | --- | --- |
| prompts and replies | your model provider | — |
| search terms (`tools.web.search`, provider `parallel-free`) | a third party | `openclaw config set tools.web.search.enabled false --strict-json` |
| sandboxed tools' traffic (`network: bridge`) | the server's network and the internet | `agents.entries.xrclaw.sandbox.docker.network` = `none` (web lookups then fail) |

The sandbox is rootless, drops all capabilities, has a read-only root and no access to the workspace. Block its access to your internal network at the firewall either way. `tools.elevated` (exec outside the sandbox) is off: keep it off.

## Update and operate

- **Update**: unpack the new tarball and run `install.sh` again; no provider settings needed. It upgrades plugin and persona and keeps config, token, keys and Momo's own files (`self/SOUL.md`, `MEMORY.md`, `USER.md`, `memory/`). Tool allowlists follow the new plugin; template settings the config lacks are added. Local edits to `SOUL.md`, `IDENTITY.md` or `AGENTS.md` are committed to the workspace's git history, then replaced.
- **OpenClaw version**: must match `OPENCLAW_VERSION` in `install.sh`; the script never installs or updates OpenClaw.
- **Logs**: `journalctl --user -u openclaw-gateway -f`. **Health**: `openclaw doctor`.
- **Config**: `~/.openclaw/openclaw.json` (mode 600); check with `openclaw config validate`.

## Files

| File | Purpose |
| --- | --- |
| `install.sh` | the installer |
| `compact-session.sh` | the nightly compaction, copied to `~/.openclaw/xrclaw/` |
| `openclaw.template.json` | the config filled in and applied once, on a new install |
| `workspace.gitignore` | keeps memory and notes out of the workspace's git |
| `openclaw-plugin/` | the `xrclaw` plugin: tools and HTTP routes |
| `agent/` | the persona core: `SOUL.md`, `IDENTITY.md`, `AGENTS.md`, `skills/` (installed into both workspaces) |
