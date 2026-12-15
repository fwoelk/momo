# Setup for Developers



The XR Claw client is a Unity project; the XR Claw Server runs on a laptop. This page gets the project open and moving. The XR Claw Server itself is in the [operations track](../operations/README.md).

## Requirements

* Everything that is needed to run the app, see [Installation](../Installation.md).
* **Unity 6000.6.11f1** including Android Build Support.

## Clone the sources and open the project

1. Clone the repository and open the folder in Unity Hub with 6000.6.11f1.
    ```sh
    git clone https://github.com/fwoelk/momo.git
    cd momo
    ```
2. The scenes live in `Assets/Scenes`:
   * `DesktopScene` — the desktop client; this is what the Editor opens and what the tests build on.
   * `XRScene` — the headset client, built as the Android APK.
3. Start the XR Claw Server with `./start-xr-claw-services.sh` and keep it running ([operations](../operations/README.md)). Set `OPENCLAW_GATEWAY_TOKEN`, or put the token in `UserSettings/OpenClawToken.txt` (not committed); the OpenClaw Server needs the scopes `operator.read` and `operator.write`.
4. Press Play in `DesktopScene`. The `ServiceCheck` in it names whatever service is not reachable and quits Play mode; the health checks are described in [operations](../operations/README.md#health-checks).

## Prefabs and scenes

Each scene composes the shared prefabs in `Assets/Prefabs`: the conversation hub `OpenClawChat`, the `ConversationCoordinator`, and the embodiment `VisibleVirtualEmbodiment`. The scene itself holds only what differs per platform, the service endpoints (as overrides on its `OpenClawChat` instance), and the references between the prefabs. [Architecture](architecture.md) shows how the pieces fit together.

How the prefabs and the XR Claw Server fit together:

```mermaid
flowchart LR
    subgraph Unity["Unity client"]
        subgraph Window["ConversationCoordinator prefab"]
            GUI["ConversationCoordinator, chat window"]
        end
        subgraph Chat["OpenClawChat prefab"]
            Client[OpenClawClient]
            STT[WhisperServerSTT]
            Mic["MicrophoneInput, voice activity detection"]
            Voice[VoiceAnalysisServer]
        end
        subgraph Embodiment["VisibleVirtualEmbodiment prefab, SmileySphere"]
            Smiley[EmotionSmiley]
            Posture[EmotionPosture]
            Input[EmotionInput]
        end
        subgraph Speaker["VisibleVirtualEmbodiment prefab, AgentVoice under SmileySphere"]
            AgentVoice[AgentVoice]
            TTS[QwenTtsServerTTS]
        end
        Check[ServiceCheck]
    end
    subgraph Server["XR Claw Server, ./start-xr-claw-services.sh"]
        Whisper["whisper-server, port 8080"]
        VoiceSrv["voice analysis server, port 8090, tools/voice_analysis"]
        Prints[("~/.xrclaw/voiceprints.json")]
        TTSSrv["TTS server, port 8100, tools/tts"]
        Tunnel["SSH tunnel, port 18789"]
    end
    subgraph VM["OpenClaw Server"]
        Gateway[OpenClaw]
        Agent["agent xrclaw, demo version"]
        AgentDev["agent xrclaw-dev, development version"]
        Plugin["plugin xrclaw (report_user)"]
    end
    Repo["agent/ in this repo"]

    Mic -- utterance --> GUI
    Mic -. "pauses while it speaks" .-> AgentVoice
    GUI -- utterance --> STT -- "POST /inference" --> Whisper
    GUI -- utterance --> Voice -- "POST /analysis and /users" --> VoiceSrv --- Prints
    GUI -- message --> Client -- "WebSocket chat.send" --> Tunnel --> Gateway
    Gateway -- release build --> Agent
    Gateway -- dev build or Editor --> AgentDev
    Gateway -. "the reply, what the agent does, report_user calls" .-> Tunnel -.-> Client
    Agent -- report_user --> Plugin
    AgentDev -- report_user --> Plugin
    GUI -- reply --> AgentVoice --> TTS -- "POST /tts" --> TTSSrv
    GUI -- "Affect tab" --> Input -- sets emotion --> Smiley
    Smiley -- tone --> AgentVoice
    Smiley -- emotion --> Posture
    Check -. checks .-> Server
    Repo -- "deploy-agent.sh, release tag" --> Agent
    Repo -- "deploy-agent.sh, working tree" --> AgentDev
    Repo -- deploy-agent.sh --> Plugin
```


## Build and deploy the headset app

`tools/deploy-headset.sh` builds `XRScene` as an Android APK, installs it on the connected headset, sets up cable mode and pushes the token. The full runbook — cable and Wi-Fi mode, fast iteration with patch builds, logcat — is [docs/agents/headset-deploy.md](../agents/headset-deploy.md); passthrough requirements and debugging on the headset are in [docs/agents/headset-debugging.md](../agents/headset-debugging.md).

## House rules

* [CODING_STANDARDS.md](../../CODING_STANDARDS.md) is what a change is reviewed against.
* Use the terms in [GLOSSARY.md](../../GLOSSARY.md); a new domain concept gets its entry in the same change.
* Decisions are recorded as [ADRs](../adr/README.md).
* [Testing](testing.md) covers the PlayMode tests and the pre-commit checks.
* [AGENTS.md](../../AGENTS.md) has the instructions for AI agents working in this repo.
