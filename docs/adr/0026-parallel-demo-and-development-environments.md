# ADR 0026: Run demo and development versions in parallel with distinct package IDs and OpenClaw Server agents

* Status: Accepted; implemented in #201, #202 and #203
* Date: 2026-11-09; amended 2026-11-18 (#201): deploy rules for the shared plugin; amended 2026-12-02 (#203): tagged releases are the demo apps; amended 2026-12-02 (#202, #203): which environment an app takes

## Context

Demonstrating XR Claw (e.g. a pinned release such as `v0.1.0`) requires a stable environment that is guaranteed not to break during active development (#144). Ongoing engineering frequently alters client scenes, scripts, prompt instructions (`agent/`), and experimental features.

Facts:
* On the Quest 3S, Android identifies applications by their package ID (`applicationId`). Two builds with the same package ID cannot be installed at the same time; installing one replaces the other and overwrites its private storage (`Application.persistentDataPath`).
* On the OpenClaw Server, an agent's persona instructions (`SOUL.md`, `IDENTITY.md`, `AGENTS.md`) and session history live under its workspace (`~/openclaw-workspaces/<agent>`). A single OpenClaw Server daemon can host multiple agents simultaneously.
* The XR Claw Server (Whisper, Voice analysis server, TTS server, and the SSH tunnel to the OpenClaw Server) runs as local background processes. Whisper and TTS are stateless HTTP services; the Voice analysis server identifies speakers via `~/.xrclaw/voiceprints.json`; the OpenClaw Server multiplexes multiple agent sessions over its single port (`18789`).

Requirements:
* A demo version and a development version must be installable side-by-side on the same Quest 3S headset.
* The demo version's agent instructions and conversation history must be insulated from ongoing development experiments.
* Starting the XR Claw Server once must serve both demo and development clients without needing duplicate processes or complex port offsets.

## Decision

We separate the demo and development versions across clients and OpenClaw Server agents while keeping a single, unified server stack:

1. **Headset app identity**:
   * **Demo**: a tagged release. Its package ID is `de.hawkiel.xrclaw.v<major>_<minor>_<patch>` (#229), product name `XR Claw <version>`, connects to `openclaw/xrclaw`. Built via **XR Claw > Build headset APK** and deployed with `tools/deploy-headset.sh --release` (or `--apk`). Decided 2026-12-02 (#203): there is no separate demo build; each release is a demo app.
   * **Development**: Package ID `de.hawkiel.xrclaw.dev`, product name `XR Claw dev <version>`, connects to `openclaw/xrclaw-dev`. Built via **Build development headset APK** / **Patch headset APK (fast dev)** and deployed with default `tools/deploy-headset.sh`.
   * Both APKs can remain installed on the Quest simultaneously with isolated app storage (`/sdcard/Android/data/<package>/files/`).

2. **OpenClaw Server agents**:
   * **Demo agent**: `openclaw/xrclaw` in `~/openclaw-workspaces/xrclaw`, session key `agent:xrclaw:openai-user:xrclaw`. Deployed from pinned git release tags using `tools/deploy-agent.sh --tag <git-tag> openclaw/xrclaw`.
   * **Development agent**: `openclaw/xrclaw-dev` in `~/openclaw-workspaces/xrclaw-dev`, session key `agent:xrclaw-dev:openai-user:xrclaw`. Deployed from the local working tree using `tools/deploy-agent.sh openclaw/xrclaw-dev`.
   * The OpenClaw plugin (`openclaw-plugins/xrclaw` on the OpenClaw Server, `openclaw-plugin/` in this repository) remains a single shared plugin providing `report_user` to both agents. Probed on 2026-11-18 (#201): a second plugin that registers `report_user` loads, but the OpenClaw Server logs `plugin tool name conflict` and keeps only the first, so a separate dev plugin would need another tool name and a client change. `tools/deploy-agent.sh` therefore deploys the plugin to `openclaw/xrclaw` always (from the tag) and to `openclaw/xrclaw-dev` only with `--plugin`.

3. **Server on computer**:
   * `./start-xr-claw-services.sh` runs once on standard ports (`8080`, `8090`, `8100`, `18789`). It serves both demo and development clients concurrently without port offsets.
   * Voiceprints default to `~/.xrclaw/voiceprints.json` across both environments; an optional `--voiceprints <path>` flag on `start-xr-claw-services.sh` allows providing an isolated voiceprint set if required.

4. **Client configuration**:
   * Each app takes the first environment it finds (#202, #203): the build's (`BuildVersion.json`: `demo` for a release build, `dev` for a dev build or patch), then `"environment": "dev" | "demo"` in `xrclaw.json`, then the inspector dropdown on `OpenClawClient` (Dev in the repository). The build comes first, so the `xrclaw.json` that `tools/deploy-headset.sh` pushes to every app cannot move a headset app to the other agent; the key changes the agent in the Editor.
   * The session keys differ only in the agent: `agent:xrclaw:openai-user:xrclaw` and `agent:xrclaw-dev:openai-user:xrclaw`.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Port offsets (+10) and two independent server stacks | Running duplicate Whisper and TTS instances consumes excessive GPU/RAM memory (~10–15 GB) on the laptop for no benefit; Whisper and TTS are stateless, and OpenClaw natively multiplexes agents over port 18789. |
| Separate `agent-demo/` folder in git repository | Pollutes the repository with duplicated prompt files; deploying demo from pinned git tags preserves git history as the single source of truth. |
| Single headset package ID, reinstalling when switching | Destroys the other build's app cache, settings, and requires a full reinstall cycle over adb before every presentation. |
| Single OpenClaw Server agent with session key separation only | Persona instructions (`SOUL.md`, `AGENTS.md`) and tool configurations could not be changed in development without altering the demo agent. |

## Consequences
* Good: Demo and development apps can stay installed side-by-side on the Quest; switching between them is instant and requires no redeploy.
* Good: The XR Claw Server is started only once, keeping CPU and RAM consumption minimal.
* Good: Development experiments in prompts or OpenClaw Server agent configs never affect the stable demo agent.
* Bad: Maintaining two agent workspaces on the OpenClaw Server requires deploying persona changes to `openclaw/xrclaw-dev` during dev and to `openclaw/xrclaw` upon release.
* Bad: Every release adds a package to the headset; old releases stay installed until removed by hand.

## When to revisit
* The server components diverge in API or underlying model architecture between demo and dev, requiring distinct running server binaries.
* The headset app transitions to an app store release where several builds can no longer be installed side by side.
