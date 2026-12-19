# The OpenClaw Server

OpenClaw runs on a remote OpenClaw Server and is reached over the SSH tunnel of `./start-xr-claw-services.sh`. Its SSH target has no default: set `OPENCLAW_SSH` (`user@host`, or `user@host:port` for another SSH port) or put it in `UserSettings/OpenClawSsh.txt`; `tools/openclaw-server-ssh.sh` reads it for every script that reaches the OpenClaw Server. `tools/openclaw-server.sh` reuses that tunnel to call OpenClaw Server methods, read and patch the config, and search the docs; its header lists the commands. When it says the tunnel is down, ask the user to run `./start-xr-claw-services.sh`: the SSH key needs their passphrase.

## Agent sessions

- XR Claw's agent session has the key `agent:xrclaw:openai-user:xrclaw`. Its settings are shared by every client: what XR Claw or a test sets there, the user sees in the Control UI and in XR Claw.
- Probe the agent's behaviour in a session of its own, so the real one stays clean: send through `POST http://127.0.0.1:18789/v1/chat/completions` with `"model": "openclaw/xrclaw"` and `"user": "xrclaw-probe-<issue>"` (token in `UserSettings/OpenClawToken.txt`). Its key is `agent:xrclaw:openai-user:xrclaw-probe-<issue>`.
- Set a session's model or thinking level with `call sessions.patch '{"key": …, "model": …, "thinkingLevel": …}'` (`null` clears either); read them with `call sessions.describe '{"key": …}'`. A slash command such as `/think high` sent over HTTP reaches the agent as text and changes nothing.
- To see what a run did, read `call chat.history '{"sessionKey": …, "limit": 10}'`: a reply that thought has a `thinking` part next to its `text` part. The token counts of the HTTP reply leave thinking out.

## Config

- Change it with `tools/openclaw-server.sh patch <file.json5>`, which keeps a dated backup next to `~/.openclaw/openclaw.json` and applies without a restart. Objects merge, but an array is replaced whole: a patch of one model in `models.providers.<id>.models` lists every model of that provider.
- Thinking off is not reasoning off on a custom OpenAI-compatible provider: OpenClaw then sends no reasoning field, and the endpoint's default applies (#435). The model row must declare the switch; `reasoning_off` in `openclaw-server-package/install.sh` finds it for a fresh install. A short probe reply with hundreds of output tokens reasons.
- A config change belongs to the issue it serves: record it there (`docs/agents/issue-tracker.md`, "Record decisions").

## Docs

The OpenClaw Server's own docs match its installed version: `tools/openclaw-server.sh docs <pattern>` lists the pages that mention a term. The same docs are online at docs.openclaw.ai.

## Wire events

Before adding a new OpenClaw Server WebSocket event handler to `OpenClawAgentSession` or `FakeGateway`, capture one live frame on a probe session with `tools/openclaw-server.sh ws-spy <probe> [message]` rather than inferring wire shapes from SDK types (for example, OpenClaw omits `session.message` for `role: "toolResult"` and emits `agent` `stream: "item"` tool completions instead).

## OpenClaw plugin

The agent's persona core and the OpenClaw plugin are deployed with `tools/deploy-agent.sh` (ADR 0011; usage under "Agents per environment" below).

- **Sandbox allowlist:** `xrclaw` and `xrclaw-dev` run with `sandbox.mode: "all"`, so new plugin tools must be added to **both** `agents.entries.<agent>.tools.alsoAllow` and `agents.entries.<agent>.tools.sandbox.tools.alsoAllow`, for **both** agents.
- **Capability consent:** `tools/deploy-agent.sh` reloads the plugin with `--accept-capabilities`, so adding an HTTP route needs no reload by hand; installing the plugin stays its own step (openclaw-plugin/README.md).
- **Workspace root:** the workspace tools (`open_workspace_item` and the others) resolve `source` relative to the `workspaceDir` the OpenClaw Server passes with the tool call, else `agents.entries.xrclaw.workspace` (then `agents.defaults.workspace`, then `XRCLAW_WORKSPACE_DIR`) of the OpenClaw Server's config (`resolveWorkspaceDir`, `openclaw-plugin/src/register.ts`). A leading `workspace/` is not stripped: `workspace/a.txt` is `<root>/workspace/a.txt`, and a missing file fails with `WorkspacePathError: Workspace file "<source>" does not exist`.
- **Opening a test item:** which folder the OpenClaw Server passes for a sandboxed agent is decided by the OpenClaw Server, not by this repo. Have the agent write the file itself and open it with the same relative path it wrote it to, or compare with `list_workspace_items`.
- **Validation:** `definePluginEntry` plugins (tools + HTTP routes) validate via `npm test` and `openclaw plugins doctor`; `openclaw plugins build --check` only supports `defineToolPlugin` entries.

## Agents per environment (ADR 0026)

`agents.entries.xrclaw-dev` is a copy of `agents.entries.xrclaw` (model, tools including `report_user`, sandbox, skills) with its own `workspace` (`~/openclaw-workspaces/xrclaw-dev`) and `agentDir` (`~/.openclaw/agents/xrclaw-dev`). To create another entry, print the `xrclaw` one with `tools/openclaw-server.sh config agents entries xrclaw`, change those two paths and `name`, and apply it with `tools/openclaw-server.sh patch`. `tools/deploy-agent.sh` creates the workspace on its first deploy. `tools/openclaw-server.sh check-agents` names every key where the two entries differ apart from those paths, `name` and `identity.emoji` (which tells the agents apart in the Control UI), and `tools/deploy-agent.sh` warns when they do: allow a new plugin tool for both agents.

Check that both agents answer, each under its own session key, with a probe as above: `"model": "openclaw/xrclaw"` or `"openclaw/xrclaw-dev"` and `"user": "xrclaw-probe-<issue>"`; the keys are `agent:xrclaw:openai-user:xrclaw-probe-<issue>` and `agent:xrclaw-dev:openai-user:xrclaw-probe-<issue>`. Verified for #201 on 2026-11-18 and 2026-12-02.

The agent's persona core and the OpenClaw plugin are deployed with `tools/deploy-agent.sh <agent> [--tag <git-tag>] [--plugin]` (ADR 0011, ADR 0026): `openclaw/xrclaw-dev` from the working tree, `openclaw/xrclaw` only from a tag. The two agents share one plugin, so a demo deploy also gives `xrclaw-dev` the tag's plugin until the next `--plugin` deploy to it; a second plugin with the same tool name is rejected by the OpenClaw Server ("plugin tool name conflict").

## OpenClaw Servers of other sites (ADR 0030)

HITLab and HAW Hamburg run their own OpenClaw Server from the package in `dist/`, built by `tools/build-openclaw-server-package.sh` from the checkout and committed (`docs/agents/release.md`, step 8): `openclaw-server-package/` (installer, config template, README for the site), `openclaw-plugin/` and `agent/`. Changing the plugin's tools needs no change in the package: `install.sh` builds the tool allowlists from `contracts.tools` in `openclaw-plugin/openclaw.plugin.json`. Changing the template or `install.sh`: run `tools/test/install-openclaw-server-test.sh` (stubs) and check the rendered patch against the real OpenClaw with a throwaway `OPENCLAW_STATE_DIR` and `OPENCLAW_CONFIG_PATH`, never against the live config. The acceptance test is a fresh Ubuntu 24.04 VM.
