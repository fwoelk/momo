# ADR 0030: Hand the OpenClaw Server to other sites as an install script and a config template

* Status: Accepted; implemented in #324, the amendments of 2026-12-10 and 2026-12-13 too, and in #390 the one of 2026-12-15
* Date: 2026-12-05; amended 2026-12-15 (#390): model entry, thinking level, fallbacks and the nightly compaction job; amended 2026-12-13 (#324): a package for the XR Claw Server, the headset scripts and GitHub as the download place; amended 2026-12-10 (#324): the script configures an OpenClaw that is already installed, with Podman only; amended 2026-12-05 (#324): re-runs, OpenClaw Servers and the docker.sock check, after the code review; renumbered from 0027 on 2026-12-07 (main took 0027 to 0029); amended 2026-12-08 (#324): both agents, the model endpoint and the tunnel target's port, after the first container test

## Context

HITLab and HAW Hamburg each need their own OpenClaw Server for XR Claw (#324). Ours is a hand-set-up install on one VPS: OpenClaw 2026.10.10 from npm as the user `openclaw`, a rootless Podman sandbox (`sandbox.mode: all`, `capDrop: ALL`, read-only root, `workspaceAccess: none`), the `xrclaw` plugin and the persona core in `agent/` (ADR 0011, ADR 0014, ADR 0026). It binds to loopback with token auth; the XR Claw Server reaches it over the SSH tunnel of `start-xr-claw-services.sh` (ADR 0017).

Facts:
* The OpenClaw Server is a Node service and needs no GPU. Whisper, TTS and Ollama are separate services that each site provides.
* A sandbox started from inside a container needs nested containers or the OpenClaw Server's `docker.sock`. Access to a rootful `docker.sock` is root on the OpenClaw Server.
* `start-xr-claw-services.sh`, `tools/openclaw-server.sh`, `tools/deploy-agent.sh` and `voice_analysis_server.py` hardcode our OpenClaw Server.
* The sites' IT uses Docker as the sandbox engine. (Superseded 2026-12-10: the VM comes with Podman.)
* Amended 2026-12-10: the OpenClaw Server is a VM that already has OpenClaw 2026.10.10, installed with `--no-onboard`, and Podman.

Requirements:
* A site gets a working OpenClaw Server without access to our repo, our VPS or our SSH key.
* No secrets leave with the package.
* The sandbox stays as strict as ours.

## Decision

We ship a self-contained tarball built from a release tag and attached to the GitLab release, like the APK. Amended 2026-12-08: the tarball is also committed in `dist/`, named after `git describe --tags --dirty` and rebuilt from the checkout with every release, so a clone has a ready package and the installation guide needs no build step. It holds `install.sh`, a sanitised `openclaw.json` template, `openclaw-plugin/`, `agent/` and a README.

1. **OpenClaw Server**: Ubuntu 24.04 or newer on x86_64, and OpenClaw in the version pinned in the script, already installed. The script checks the installation and installs no OpenClaw. It runs as the user that has `openclaw` (usually `ubuntu`), creates no user and makes sure lingering is on. It does not check the Node version, which is OpenClaw's own requirement. Other systems get a warning, not a refusal. (Amended 2026-12-10; the script installed OpenClaw for a user `openclaw` that it created.)
2. **Sandbox**: rootless Podman, already installed. There is no `--sandbox` option and no check for `catatonit`. (Amended 2026-12-10; rootless Docker was an option.)
3. **Agents**: both of ADR 0026, `xrclaw` (demo builds) and `xrclaw-dev` (the Unity Editor and dev builds), each with its own workspace and agent folder, otherwise the same entry. The first test showed that a site developing in the Editor gets `Unknown agent id "xrclaw-dev"` with `xrclaw` alone. A re-run adds `xrclaw-dev` to a config that lacks it, with the model of `xrclaw`. (Amended 2026-12-08; it was "only `xrclaw`".)
4. **Secrets and models**: the template has no provider and no key. The script takes the model endpoint's base URL and key from `XRCLAW_MODEL_URL` and `XRCLAW_MODEL_API_KEY` (falling back to `OPENAI_BASE_URL`, `OLLAMA_HOST`, `OPENAI_API_KEY`, `ANTHROPIC_API_KEY`) or from prompts, prints the names of the variables it used but never their values, detects the endpoint's type from what it answers (Ollama; the Anthropic API, at api.anthropic.com or a third-party provider; the OpenAI API) and offers the endpoint's models by number. It generates the OpenClaw Server token, writes the config with mode 600 and ends by saying how to read the token, without printing it. (Amended 2026-12-10; the token was printed once.)
5. **Exposure**: the OpenClaw Server stays on loopback. The script opens no port and leaves `sshd` alone; SSH access for the XR Claw Server is set up before the install, so the script says nothing about keys. The XR Claw Server reaches the OpenClaw Server over the SSH tunnel, as today. TLS and a reverse proxy are not part of the package. (Amended 2026-12-10.)
6. **Tunnel target**: `OPENCLAW_SSH` is mandatory, read from the environment or `UserSettings/OpenClawSsh.txt`, with no default (amended 2026-12-16; it was `OPENCLAW_GATEWAY_SSH` and `UserSettings/OpenClawGatewaySsh.txt`). It is `user@host` or `user@host:port`; the helper passes the second to `ssh` as `ssh://user@host:port`, so an OpenClaw Server on another SSH port needs no SSH alias (amended 2026-12-08). The installer printed the commands that set the target and the token (removed 2026-12-10). `start-xr-claw-services.sh`, `tools/openclaw-server.sh`, `tools/deploy-agent.sh` and `voice_analysis_server.py` read it through one shared helper, `tools/openclaw-server-ssh.sh`, which #314 added to main while this was built.
7. **Template defaults kept from ours**: sandbox `network: bridge` and `tools.web.search` with `parallel-free`. The README lists both as outbound dependencies and shows the stricter option.
8. **Updates**: `install.sh` is idempotent and needs no provider settings on a re-run. It upgrades plugin and persona core and keeps the config and the agent-owned files (`self/SOUL.md`, `MEMORY.md`, `USER.md`, `memory/`); only the agents' tool allowlists follow the plugin manifest, so a new tool is allowed without a change in the package, and settings of the template that the config lacks are added (the dev agent, the bootstrap limit, the `self/SOUL.md` hook). A config that has neither agent gets both, and the OpenClaw Server settings it lacks; everything else in it stays (amended 2026-12-10). No auto-update.
9. **Done check**: the script ends with a probe of `POST /v1/chat/completions` on loopback for each agent (`openclaw/xrclaw`, `openclaw/xrclaw-dev`). The script does not test the SSH tunnel; it prints the commands that test it from the laptop (amended 2026-12-10).
10. **Packages for the other parts, and the download place** (amended 2026-12-13): the OpenClaw Server package is one of three kinds of file a release carries for other sites. The XR Claw Server has its own package, `dist/xr-claw-server-<version>.tar.gz`, built like the first by `tools/package.sh` (version name, secret scan, one package per kind in `dist/`): `install-xr-claw-server.sh` (Homebrew tools after asking, models, Python packages, SSH target and token fetched over SSH, from `OPENCLAW_SSH` when set; amended 2026-12-16, it was `GW_USER`, `GW_HOST` and `GW_PORT`), `uninstall-xr-claw-server.sh` (asks per group), `start-xr-claw-services.sh` and the files it runs. The headset needs no package: `tools/install-xr-claw-headset.sh` and `tools/uninstall-xr-claw-headset.sh` are single files on the release page; the first finds `adb` (a Unity Editor's, else the `PATH`), takes the token from the OpenClaw Server and installs the release APK in Wi-Fi mode, reading the app's ID from the APK's name. Users download from the GitHub release (https://github.com/fwoelk/momo), made by hand on the snapshot that `tools/publish-github.sh` pushes, and need no access to our GitLab; the GitLab release carries the same files. `docs/Installation.md` is the user's procedure from the release and replaces the README's Quickstart; developers use `docs/developers/setup.md`. `start-services.sh` became `start-xr-claw-services.sh`.

11. **Model entry, thinking, fallbacks and a cron job** (amended 2026-12-15, #390): the VM's model entry held `id` and `name` only, so OpenClaw's defaults applied where our own OpenClaw Server declares `reasoning`, `input`, `contextWindow` and `maxTokens`. For a provider `site` the script writes what the endpoint's model list reports and leaves out the rest (never an invented number), and names what is missing, and sets `params.thinking` of a model that thinks to the thinking level; Ollama and the Anthropic API need no entry, OpenClaw knows them. `XRCLAW_THINKING` sets `thinkingDefault` (default `off`, as on our OpenClaw Server) and `XRCLAW_MODEL_FALLBACKS` the fallbacks of both agents, from the same endpoint only. The script adds one cron job per agent, a nightly compaction of the client's session, found again by its declaration key, with `compact-session.sh` from the package. Not copied from our OpenClaw Server: a personal reminder job, the backup job (the repository is the site's choice), and the heartbeat and memory jobs that OpenClaw and its `memory-core` plugin create themselves.

Also decided while building it: the web search provider `parallel-free` needs the official plugin `@openclaw/parallel-plugin`, which `install.sh` installs from the OpenClaw registry; the OpenClaw Server token is passed once to `openclaw gateway install --token`, where it can show in `ps` on the OpenClaw Server for a moment (the service unit keeps it in a file of mode 600). From the container test (2026-12-08): `bootstrapMaxChars` is 40000, as `AGENTS.md` outgrew OpenClaw's default of 20000 and was cut off (on our own OpenClaw Server too); the hook `bootstrap-extra-files` loads `self/SOUL.md`, as on our OpenClaw Server; `skill_workshop` is not allowed, as OpenClaw gives it to no sandboxed run.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Docker image of the OpenClaw Server | The sandbox needs nested containers or a mounted `docker.sock`, which is root on the OpenClaw Server. It would also be a redesign of a setup that works. |
| VM image cloned from our VPS | A disk snapshot carries history, SSH keys, tokens and logs, drifts once running, is several GB and must be rebuilt for every update. A VM stays an option if a site asks for one, built from the same script. |
| OpenClaw Server bound to the LAN with a reverse proxy and certificates | More for the sites to run and for us to document; the SSH tunnel is the setup we already use and test. |
| Keep our OpenClaw Server as the default tunnel target | A site's XR Claw Server would silently point at our VPS. |

## Consequences
* Good: nothing to rebuild per site; the script is the build recipe for a VM image later.
* Good: the sandbox hardening is the one we run.
* Good: our own tools no longer hardcode the VPS.
* Bad: the sites install OpenClaw and Podman themselves before they run the script; the result depends on their OS, so the OpenClaw version is checked.
* Bad: we set `OPENCLAW_GATEWAY_SSH` once ourselves after the change.
* Bad: a site with Docker only cannot use the package.

## When to revisit
* A site cannot run rootless Podman.
* Two or more sites ask for a prebuilt image.
* OpenClaw ships its own supported container deployment with a safe sandbox setup.
