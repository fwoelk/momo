# XR Claw documentation

Start with the [README](../README.md) for what XR Claw is and the [installation guide](Installation.md) to set it up, and read the paper (in preparation) for the overview of the affect model and the system. Then pick the track that matches what you are doing.

| Track | For | Start at |
| --- | --- | --- |
| Users | wearing the headset and talking to Momo | [users/getting-started.md](users/getting-started.md) |
| Operations | running the XR Claw Server, the OpenClaw Server and demos | [operations/README.md](operations/README.md) |
| Developers | the Unity client, its architecture and its tests | [developers/setup.md](developers/setup.md) |
| Researchers | emotion models, posture cues and background literature | [research/emotions.md](research/emotions.md) |
| AI agents | issue workflow, tests, deployment and domain docs | [../AGENTS.md](../AGENTS.md) |

## Users

* [Getting started](users/getting-started.md): install the app, start it, cable mode and Wi-Fi mode.
* [Using Momo](users/using-momo.md): talking to her, the three windows, the smiley, introductions.
* [Privacy](users/privacy.md): microphone, voiceprints, user memory, what is stored where.

## Operations

* [Overview](operations/README.md): the XR Claw Server, `./start-xr-claw-services.sh`, ports, health checks, Wi-Fi mode.
* [OpenClaw Server](operations/openclaw-server.md): tunnel, token, agent session, plugin, persona, reply style.
* [Speech-to-text](operations/speech-to-text.md): whisper.cpp install, startup, voice activity detection.
* [Voice analysis](operations/voice-analysis.md): emotion and voiceprints, thresholds, renaming a user.
* [Text-to-speech](operations/text-to-speech.md): Qwen3-TTS install and startup.

## Developers

* [Setup](developers/setup.md): Unity version, scenes, the XR Claw Server and the Editor.
* [Architecture](developers/architecture.md): the deployment and the interaction pipeline (four stages, their components and queues).
* [Pipeline](developers/pipeline.md): the pipeline components, the queues, the status window and the VAD tab.
* [Chat windows](developers/chat-windows.md): `ConversationCoordinator` and the three windows.
* [Emotions](developers/emotions.md): the affect engine, the smiley, reference faces, postures and emotion categories.
* [Text-to-speech](developers/tts.md): how the emotion category becomes a style instruction.
* [Testing](developers/testing.md): PlayMode tests, checks before a commit, the graphify graph.

## Reference

* Paper: F. Woelk, L. Putzar, S. Schmidt, S. Lukosch: *Momo: An Emotionally Aware XR Tutor*, IEEE AIVR 2027, in preparation. The figures in `developers/` are adapted from it.
* [Architecture decisions](adr/README.md): all ADRs, with the template for a new one.
* [GLOSSARY.md](../GLOSSARY.md): the project's vocabulary. Use its terms everywhere.
* [CODING_STANDARDS.md](../CODING_STANDARDS.md): what a change is reviewed against.
* [CHANGELOG.md](../CHANGELOG.md): releases.
* [Licence](../README.md#licence): code under Apache-2.0, content under CC BY 4.0; [third-party notices](../THIRD_PARTY_NOTICES.md).
* [Research](research/) and the [background literature](paper/README.md): emotion theory, posture literature, microphone permissions, the WASABI alternatives survey and lip sync options.
* [Agent docs](agents/): the runbooks AI agents use (issue tracker, tests, deployment, OpenClaw Server, releases, triage labels, domain docs).
* [Publishing to GitHub](agents/publish-github.md): snapshots of `main`, one way, with the dataflow and the guards.

Two folders keep a fixed path because tooling and the agent skills depend on it: `docs/agents/` (referenced by `AGENTS.md`, shell scripts and the graphify guard tests) and `docs/adr/` (cited across code, tests and ADRs). Do not move or rename them.
