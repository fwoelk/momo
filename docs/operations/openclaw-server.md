# OpenClaw Server

The OpenClaw Server runs OpenClaw with Momo's agents and provides the OpenClaw API on its loopback port 18789. The XR Claw Server reaches it through an SSH tunnel.

The agent-facing side of this — reusing the tunnel to call OpenClaw Server methods, read and patch config, probe sessions — is [docs/agents/openclaw-server.md](../agents/openclaw-server.md).

The tools take the SSH target (`<user>@<host>`, or `<user>@<host>:<port>` for another SSH port, which they pass to `ssh` as `ssh://<user>@<host>:<port>`) from the environment variable `OPENCLAW_GATEWAY_SSH`, or from the first line of the untracked file `UserSettings/OpenClawGatewaySsh.txt` (`tools/openclaw-server-ssh.sh`). They stop when neither is set.

On the OpenClaw Server, the workspaces and the plugin live under the SSH user's home directory (`~/openclaw-workspaces/<agent>`, `~/openclaw-plugins/xrclaw`). The tools take that directory as `/home/<user>` (`OPENCLAW_HOME`, set by `tools/openclaw-server-ssh.sh`).

## Installation

A new OpenClaw Server on a server, a VM or a Docker container: the [installation guide](../Installation.md).

## OpenClaw Server package and test container

- **Package** (`dist/xr-claw-openclaw-server-<version>.tar.gz`, built by `tools/build-openclaw-server-package.sh`, [ADR 0030](../adr/0030-hand-the-gateway-to-other-sites-as-install-script-and-config-template.md)): `install.sh`, config template, plugin and persona core of the checkout, named after `git describe --tags --dirty`, refused if it holds a secret. It is committed, and updated with every release. Its [README](../../openclaw-server-package/README.md) describes the installer: model endpoint variables and detection, re-runs, what leaves the OpenClaw Server.
- **Installer:** it configures the OpenClaw 2026.10.10 that is already installed, run as the user who installed it, with rootless Podman; the OpenClaw Server is a systemd user service on loopback port 18789. It installs both agents of [ADR 0026](../adr/0026-parallel-demo-and-development-environments.md): `xrclaw-dev` (Editor, dev builds) and `xrclaw` (demo builds). A re-run keeps the config and the token and asks nothing.
- **Test container:** systemd is PID 1, since the OpenClaw Server is a systemd user service. It runs privileged, because systemd and rootless Podman run inside: for a test only.
  - `--cgroupns=private` (no `/sys/fs/cgroup` mount): systemd can hand the `pids` controller to `openclaw`; otherwise Podman stops with "the requested cgroup controller `pids` is not available".
  - `-v xrclaw-gw-home:/home`: Podman's overlay storage needs a real file system below it; on the container's own overlay every container start fails with "Invalid argument". Without `docker volume rm xrclaw-gw-home`, a new container starts with the old install.
  - Port 2222 on the laptop's loopback is the container's SSH server. A new container has a new host key: `ssh-keygen -R "[127.0.0.1]:2222"`.
  - Too little free disk is usually the Docker VM's disk: `docker system df` shows it, `docker builder prune` frees it.
- **SSH target with a port:** `user@host:port` in `OPENCLAW_GATEWAY_SSH` or `UserSettings/OpenClawGatewaySsh.txt`; the tools pass it to `ssh` as `ssh://user@host:port`.
- **Variables win over files:** `OPENCLAW_GATEWAY_SSH` and `OPENCLAW_GATEWAY_TOKEN` override both files, for `start-xr-claw-services.sh` and for an Editor started from that terminal. Unity Hub does not read the shell profile.

## Startup

```sh
ssh -N -L 18789:127.0.0.1:18789 "$OPENCLAW_GATEWAY_SSH"
```

`./start-xr-claw-services.sh` opens this tunnel for you and keeps it open. The target in `OPENCLAW_GATEWAY_SSH` is `user@host[:port]` of the OpenClaw Server, from the environment or `UserSettings/OpenClawGatewaySsh.txt`; it has no default.

## Agent and LLM

The chat goes over the OpenClaw Server's WebSocket ([ADR 0015](../adr/0015-send-the-chat-over-the-gateway-websocket.md)): `OpenClawAgentSession` subscribes to the agent session and sends every message as a run of its own, whose reply streams back. The OpenClaw Server's token comes from the environment variable `OPENCLAW_GATEWAY_TOKEN` or the file `UserSettings/OpenClawToken.txt` (not committed) and needs the scopes `operator.read` and `operator.write`. `OpenClawClient` selects the agent by the environment ([ADR 0026](../adr/0026-parallel-demo-and-development-environments.md)): `openclaw/xrclaw-dev` for dev, `openclaw/xrclaw` for demo. A headset build fixes it (a release is demo, a dev build or patch is dev); in the Editor `"environment"` in `UserSettings/xrclaw.json` sets it, otherwise the dropdown on `OpenClawClient`, Dev in the repo. All users share one agent session, also across restarts ([ADR 0010](../adr/0010-recognize-users-by-voice-and-leave-user-memory-to-the-agent.md)). The Model dropdown in the General tab of the settings window sets the LLM of that agent session, for every client; what it offers and shows is described in `ModelSettings`.

Every message starts with a cue line that tells the agent who speaks and whether a conversation starts; it is neither shown nor spoken ([ADR 0014](../adr/0014-pass-cues-in-a-cue-line-and-signals-as-gateway-tool-calls.md)). At the start the chat shows the last messages of the agent session, and Momo opens the conversation by itself. The Clear button empties the chat panel; the agent session, with what the agent remembers, stays. Slash commands in a message, such as `/model`, are run by the OpenClaw Server; turning that off needs `operator.admin`.

Details: the summaries of `OpenClawAgentSession`, `OpenClawClient`, `Cue`, `ConversationStart` and `Pipeline` (how a message is taken, sent and answered).

## Holding remarks and signals

The reply is shown and spoken while it streams in, sentence by sentence. Before a tool that reaches outside, such as a web search, the agent says a holding remark; it is simply the start of the reply ([ADR 0012](../adr/0012-announce-tool-use-with-a-holding-remark-marked-in-the-streamed-reply.md), [ADR 0014](../adr/0014-pass-cues-in-a-cue-line-and-signals-as-gateway-tool-calls.md), `agent/AGENTS.md`). Details: the summaries of `StreamedReply` and `AgentVoice`.

What the agent tells the XR Claw client besides what it says comes as calls of its tools, which the OpenClaw plugin `xrclaw` in `openclaw-plugin/` adds ([ADR 0014](../adr/0014-pass-cues-in-a-cue-line-and-signals-as-gateway-tool-calls.md)): `report_user(name, consent)` ends an introduction. `OpenClawAgentSession` reads the calls from the messages of the agent session it subscribes to. `./tools/deploy-agent.sh` also deploys the plugin, after it has been installed once (see below).

## OpenClaw plugin

The plugin `xrclaw` (`openclaw-plugin/`) is installed on the OpenClaw Server once; afterwards `./tools/deploy-agent.sh` copies it (see its header for when) to `~/openclaw-plugins/xrclaw`, builds it there and reloads it. To install it, with the tunnel of `./start-xr-claw-services.sh` running:

1. Run `./tools/deploy-agent.sh --plugin openclaw/xrclaw-dev`. The first time, it ends with "Plugin xrclaw built, but not installed".
2. On the OpenClaw Server (`ssh "$OPENCLAW_GATEWAY_SSH"`, then `export PATH=$HOME/.npm-global/bin:$PATH`), link the plugin and allow its tools for both agents, `xrclaw` and `xrclaw-dev`, whose tool profiles and sandbox policies admit only the tools they name ([openclaw-plugin/README.md](../../openclaw-plugin/README.md) lists the current tools):
   ```sh
   openclaw plugins install --link --force ~/openclaw-plugins/xrclaw
   for a in xrclaw xrclaw-dev; do
     openclaw config set agents.entries.$a.tools.alsoAllow '["group:web","group:runtime","report_user"]' --strict-json
     openclaw config set agents.entries.$a.tools.sandbox.tools.alsoAllow '["group:web","report_user"]' --strict-json
   done
   ```
   The install warns that the source is outside ClawHub review; that is expected for a local plugin. Both changes apply without restarting the OpenClaw Server.
3. Check that the plugin is loaded and has its tool: `openclaw plugins inspect xrclaw --runtime` shows `Status: loaded` and `report_user` under `Tools`.

Without the plugin the agent cannot end an introduction, so every message of a new user keeps arriving as `unknown voice`. The plugin's own README is [openclaw-plugin/README.md](../../openclaw-plugin/README.md).

## Persona

The `xrclaw` agent plays **Momo** ([ADR 0011](../adr/0011-give-the-agent-a-fixed-persona-core-kept-in-this-repo.md)). Its persona core is in `agent/` (`SOUL.md`, `IDENTITY.md`, `AGENTS.md`); edit it here, not on the OpenClaw Server, and deploy it with the tunnel of `./start-xr-claw-services.sh` running:

```sh
./tools/deploy-agent.sh openclaw/xrclaw-dev                 # development agent, from the working tree
./tools/deploy-agent.sh --tag v0.4.0 openclaw/xrclaw        # demo agent, from a release tag
```

Each environment has its own agent and workspace ([ADR 0026](../adr/0026-parallel-demo-and-development-environments.md)); a deploy to one never touches the other. The flags are described in the header of `tools/deploy-agent.sh`.
The script copies the files into the agent's workspace (`~/openclaw-workspaces/<agent>`), overwriting them, and commits them in the workspace's git repo. It leaves alone what the agent writes itself: `self/SOUL.md` (what Momo adds to its persona, loaded by the OpenClaw Server hook `bootstrap-extra-files`), `MEMORY.md`, `USER.md` and `memory/`.

## Reply style

Momo's replies are spoken, so `SOUL.md` asks for one to three sentences of plain spoken text; LLMs do not always follow. `SpokenText` removes markdown and emoji from every reply and writes symbols out for the voice, but does not shorten replies. How well the agent keeps to the style is measured per LLM, in fresh probe sessions (issue #35):

```sh
uv run tools/agent/measure_style.py [--show]
```
