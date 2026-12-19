# OpenClaw Server

The OpenClaw Server runs OpenClaw with Momo's two agents and serves the OpenClaw API on its loopback port 18789. The XR Claw Server reaches it only through an SSH tunnel. Install it with the [installer](../Installation.md) (VM on the Mac) or the [OpenClaw Server package](../../openclaw-server-package/README.md) (any Ubuntu host).

| Agent | Serves | Persona deployed from |
| --- | --- | --- |
| `xrclaw-dev` | the Unity Editor, dev builds and patches | the working tree |
| `xrclaw` | release (demo) builds | a release tag |

Each agent has its own workspace and memory ([ADR 0026](../adr/0026-parallel-demo-and-development-environments.md)); the model, plugin and sandbox are shared.

## Connecting

| Setting | From (a variable wins over the file) |
| --- | --- |
| SSH target `user@host` or `user@host:port` | `OPENCLAW_SSH`, or the first line of `UserSettings/OpenClawSsh.txt`; no default |
| token (scopes `operator.read`, `operator.write`; `operator.admin` to change the thinking level) | `OPENCLAW_GATEWAY_TOKEN`, or `UserSettings/OpenClawToken.txt` (not committed) |

Unity Hub does not read your shell profile: an Editor sees the variables only when started from that terminal. `./start-xr-claw-services.sh` opens and keeps the tunnel; by hand it is

```sh
ssh -N -L 18789:127.0.0.1:18789 "ssh://$OPENCLAW_SSH"
```

On the server, workspaces and plugin live under the SSH user's home: `~/openclaw-workspaces/<agent>`, `~/openclaw-plugins/xrclaw` (`OPENCLAW_HOME`, set by `tools/openclaw-server-ssh.sh`).

## How the client talks to the agent

```mermaid
sequenceDiagram
    participant C as XR Claw client
    participant G as OpenClaw Server
    participant A as agent
    C->>G: chat.send with cue line and words
    G->>A: run
    A-->>G: report_emotion and other tool calls
    G-->>C: reply streamed as events of the run
    Note over C: speaks sentence by sentence
```

- The chat runs over the OpenClaw WebSocket ([ADR 0015](../adr/0015-send-the-chat-over-the-gateway-websocket.md)); every message is a run of its own whose reply streams back (`OpenClawAgentSession`).
- Every message starts with a **cue line**, neither shown nor spoken: who speaks, whether a conversation starts, the voice emotion, open workspace items ([ADR 0014](../adr/0014-pass-cues-in-a-cue-line-and-signals-as-gateway-tool-calls.md), `Cue`, `ConversationStart`; how a message is taken, sent and answered: `Pipeline`).
- **Signals** from the agent are calls of the plugin's tools, read from the session's messages: `report_user` ends an introduction, `report_emotion`, `gesture`, workspace items and more ([plugin tools](../../openclaw-plugin/README.md)).
- Before a tool that reaches outside, the reply starts with a **holding remark** ([ADR 0012](../adr/0012-announce-tool-use-with-a-holding-remark-marked-in-the-streamed-reply.md), `StreamedReply`, `AgentVoice`).
- All users share **one agent session**, across restarts ([ADR 0010](../adr/0010-recognize-users-by-voice-and-leave-user-memory-to-the-agent.md)). At start the chat shows its last messages and Momo opens the conversation. The Model dropdown (General tab) sets the session's LLM for every client (`ModelSettings`).
- Slash commands such as `/model` in a message are run by the OpenClaw Server; turning that off needs `operator.admin`.
- The agent is chosen by environment (`OpenClawClient`): a release is demo, a dev build or patch is dev; in the Editor `"environment"` in `UserSettings/xrclaw.json`, else the dropdown on `OpenClawClient` (Dev in the repo).

## Plugin

The plugin `xrclaw` (`openclaw-plugin/`) gives the agent its XR Claw tools. Install it once, with the tunnel running:

1. `./tools/deploy-agent.sh --plugin openclaw/xrclaw-dev`. The first time it ends with "Plugin xrclaw built, but not installed".
2. On the server, link it and allow its tools for both agents: the commands are in the [plugin README](../../openclaw-plugin/README.md#installing-or-updating-the-tool-allowlist-on-the-openclaw-server), which lists the current tools. The ClawHub review warning is expected for a local plugin; no restart is needed.
3. Check: `openclaw plugins inspect xrclaw --runtime` shows `Status: loaded` and the tools.

After that, `./tools/deploy-agent.sh` copies, builds and reloads the plugin on every deploy to `xrclaw`, and on a deploy to `xrclaw-dev` with `--plugin`.

> [!TIP]
> **Every message of a new user arrives as `unknown voice`?** The plugin or its `report_user` tool is missing: the agent cannot end the introduction.

## Persona

Momo's persona core is `agent/` (`SOUL.md`, `IDENTITY.md`, `AGENTS.md`, `skills/`) ([ADR 0011](../adr/0011-give-the-agent-a-fixed-persona-core-kept-in-this-repo.md)). Edit it here, never on the server, and deploy with the tunnel running:

```sh
./tools/deploy-agent.sh openclaw/xrclaw-dev              # dev agent, from the working tree
./tools/deploy-agent.sh --tag v0.4.0 openclaw/xrclaw     # demo agent, from a release tag
```

A deploy touches one agent only. It overwrites the persona files in the workspace and commits them to the workspace's git repo, and leaves what Momo writes herself: `self/SOUL.md` (loaded by the `bootstrap-extra-files` hook), `MEMORY.md`, `USER.md`, `memory/`. Flags: the header of `tools/deploy-agent.sh`.

## Reply style

Replies are spoken, so `SOUL.md` asks for one to three sentences of plain text; LLMs do not always comply. `SpokenText` strips markdown and emoji and spells out symbols, but does not shorten. Measure how well an LLM keeps the style, in fresh probe sessions:

```sh
uv run tools/agent/measure_style.py [--show]
```

## Package and test container

The package `dist/xr-claw-openclaw-server-<version>.tar.gz` (`tools/build-openclaw-server-package.sh`, [ADR 0030](../adr/0030-hand-the-gateway-to-other-sites-as-install-script-and-config-template.md)) holds `install.sh`, the config template, plugin and persona of the checkout. It is named by `git describe --tags --dirty --always`, refused if it holds a secret, committed, and rebuilt every release. Its installer configures an installed OpenClaw 2026.10.10 as a systemd user service with rootless Podman; a re-run keeps config and token and asks nothing.

To test it in Docker, the container runs systemd as PID 1, privileged (test only):

| Flag or command | Why |
| --- | --- |
| `--cgroupns=private` (no `/sys/fs/cgroup` mount) | systemd can delegate `pids`; otherwise Podman fails with "the requested cgroup controller `pids` is not available" |
| `-v xrclaw-gw-home:/home` | Podman's overlay needs a real file system ("Invalid argument" otherwise). `docker volume rm xrclaw-gw-home` for a clean install. |
| SSH on `127.0.0.1:2222` | a new container has a new host key: `ssh-keygen -R "[127.0.0.1]:2222"` |
| disk full | usually the Docker VM: `docker system df`, `docker builder prune` |

Calling the OpenClaw API, reading and patching its config, probing sessions: [agent runbook](../agents/openclaw-server.md).
