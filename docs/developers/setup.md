# Developer setup

From a fresh clone to Momo answering in the Unity Editor.

## Requirements

- XR Claw [installed](../Installation.md) on this Mac. The clone reuses its servers, the VM `openclaw` (whose agent `xrclaw-dev` serves the Editor), its token and its SSH target.
- **Unity 6000.6.11f1** with Android Build Support.

## First run

```sh
git clone https://github.com/fwoelk/momo.git && cd momo
git config core.hooksPath .githooks                  # pre-commit checks, see Testing

# Reuse the installation's token and SSH target (the Editor reads UserSettings/, the clone's scripts too)
mkdir -p UserSettings
cp "/Library/Application Support/XRClaw/config/"{OpenClawToken.txt,OpenClawSsh.txt} UserSettings/
ssh "ssh://$(head -1 UserSettings/OpenClawSsh.txt)" true   # the installer's key ~/.ssh/xrclaw_ed25519 logs in
```

1. Make sure the XR Claw Server runs: the menu bar icon shows it. The Editor uses the same loopback ports, so it needs no server of its own.
2. Open the folder in Unity Hub with 6000.6.11f1.
3. Open `Assets/Scenes/DesktopScene` and press **Play**. `ServiceCheck` names any server that does not answer and leaves Play mode ([health checks](../operations/README.md#health-checks)).
4. Momo greets you; talk, or switch the chat window to text.

> [!NOTE]
> **Running the servers from the clone** (to change them): stop them in the menu bar first, since both use the same ports, then `./start-xr-claw-services.sh`. A clone keeps its data in `~/.xrclaw` and `~/models`, not in the installation's folders, so the first start downloads the models again.

**Without an installation** (OpenClaw Server elsewhere): put the target `user@host` in `UserSettings/OpenClawSsh.txt` and the token (scopes `operator.read`, `operator.write`, and `operator.admin` for the thinking level) in `UserSettings/OpenClawToken.txt`, or use `OPENCLAW_SSH` and `OPENCLAW_GATEWAY_TOKEN`; then run `./start-xr-claw-services.sh` ([OpenClaw Server](../operations/openclaw-server.md#connecting)).

## Repository layout

| Path | Holds |
| --- | --- |
| `Assets/Scenes` | `DesktopScene` (Editor, tests) and `XRScene` (headset APK) |
| `Assets/Prefabs` | the prefabs both scenes compose (below) |
| `Assets/Scripts`, `Assets/UI` | the client: C#, UXML and USS |
| `Assets/Tests` | PlayMode tests ([Testing](testing.md)) |
| `agent/` | Momo's persona core, deployed to the OpenClaw Server |
| `openclaw-plugin/` | the OpenClaw plugin `xrclaw`: the agent's tools and HTTP routes |
| `openclaw-server-package/`, `dist/` | the OpenClaw Server installer and its built tarball |
| `tools/` | the XR Claw Server's components, deploy scripts, measurements |
| `tray/` | `XR Claw.app` and the installer window |
| `docs/` | [documentation](../README.md) |

## Prefabs and scenes

A scene holds only what differs per platform: the service URLs (overrides on its `OpenClawChat` instance) and the references between three shared prefabs, `OpenClawChat` (the conversation hub), `ConversationCoordinator` (the windows) and `VisibleVirtualEmbodiment` (Momo's face, posture and voice).

```mermaid
flowchart LR
    subgraph Unity["Unity client"]
        subgraph Window["ConversationCoordinator prefab"]
            GUI["ConversationCoordinator and windows"]
        end
        subgraph Chat["OpenClawChat prefab"]
            Client[OpenClawClient]
            STT[WhisperServerSTT]
            Mic["MicrophoneInput with VAD"]
            Voice[VoiceAnalysisServer]
        end
        subgraph Embodiment["VisibleVirtualEmbodiment prefab"]
            Smiley[EmotionSmiley]
            Posture[EmotionPosture]
            Input[EmotionInput]
            AgentVoice[AgentVoice]
            TTS[QwenTtsServerTTS]
        end
        Check[ServiceCheck]
    end
    subgraph Server["XR Claw Server"]
        Whisper["whisper-server 8080"]
        VoiceSrv["voice analysis 8090"]
        Prints[("voiceprints.json")]
        TTSSrv["TTS server 8100"]
        Tunnel["SSH tunnel 18789"]
    end
    subgraph VM["OpenClaw Server"]
        Gateway[OpenClaw]
        Agent["agent xrclaw, demo"]
        AgentDev["agent xrclaw-dev, development"]
        Plugin["plugin xrclaw"]
    end
    Repo["agent/ in this repo"]

    Mic -- utterance --> GUI
    Mic -. paused while Momo speaks .-> AgentVoice
    GUI -- utterance --> STT --> Whisper
    GUI -- utterance --> Voice --> VoiceSrv --- Prints
    GUI -- message --> Client -- WebSocket --> Tunnel --> Gateway
    Gateway -- release build --> Agent
    Gateway -- dev build or Editor --> AgentDev
    Gateway -. reply and tool calls .-> Tunnel -.-> Client
    Agent -- report_user and other tools --> Plugin
    AgentDev --> Plugin
    GUI -- reply --> AgentVoice --> TTS --> TTSSrv
    GUI -- Affect tab --> Input -- emotion --> Smiley
    Smiley -- tone --> AgentVoice
    Smiley -- emotion --> Posture
    Check -. checks .-> Server
    Repo -- deploy-agent.sh, release tag --> Agent
    Repo -- deploy-agent.sh, working tree --> AgentDev
```

## Headset builds

`tools/deploy-headset.sh` builds `XRScene` as an APK, installs it on the connected Quest, sets up cable mode and pushes the token; `--wifi <xr-claw-server-ip>` deploys for Wi-Fi mode. For fast iteration, patch from the open Editor (**XR Claw > Patch headset APK (fast dev)**). Full runbook: [headset deploy](../agents/headset-deploy.md); passthrough, microphone and Wi-Fi problems: [headset debugging](../agents/headset-debugging.md).

## Before you change things

Next: the [development loop](../../CONTRIBUTING.md#development-loop) and what [review](../../CONTRIBUTING.md#review) checks.
