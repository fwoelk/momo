# XR Claw

**Momo, an emotionally aware AI tutor, in your mixed-reality headset.**

[![License: Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)
[![Release](https://img.shields.io/badge/release-v0.6.dev-orange.svg)](CHANGELOG.md)
[![Unity 6000.6](https://img.shields.io/badge/Unity-6000.6.11f1-black.svg?logo=unity)](https://unity.com/releases/editor/archive)
[![Platform: Meta Quest 3S](https://img.shields.io/badge/platform-Meta%20Quest%203S-lightgrey.svg)](docs/users/getting-started.md)

[![Momo introduces itself to a new user (animated, click for the video with sound)](docs/img/momo-introduction.gif)](docs/img/momo-introduction.mp4)

XR Claw brings an [OpenClaw](https://github.com/openclaw/openclaw) agent into the room. You talk; Momo hears how you feel, answers with a matching voice and face, and opens notes, code, pictures or web pages beside you.

## Features

- **Voice conversation**: hands-free, no push-to-talk; local speech-to-text (whisper.cpp), emotional speech (Qwen3-TTS).
- **Emotion**: reads emotion in your voice; face, posture, head gestures and voice follow one affect engine.
- **Speaker recognition**: tells people apart by voice and, with their consent, remembers them.
- **Language lessons**: from level B1 up.
- **Shared workspace**: notes, code, images, video, audio, web pages and 3D models around the conversation.
- **Eyes in the room**: looks through the headset's camera when you ask.
- **Headset or desktop**: the Meta Quest app, or the Unity Editor by voice or text.

## Quick start

You need a Mac with Apple silicon (16 GB RAM, 25 GB free disk), [Homebrew](https://brew.sh), and an LLM endpoint with tool calling (OpenAI-compatible, Anthropic or Ollama).

1. Download `XRClaw-<version>.dmg` from the [latest release](https://github.com/fwoelk/momo/releases/latest) and open **Install XR Claw**. macOS blocks it once because we have no Apple developer account: choose **Done**, then **System Settings → Privacy & Security → Open Anyway**, and enter your password.
2. Enter your LLM endpoint, tick the headset, choose **Install**.
3. Put on the Quest, open **Library → Unknown Sources → XR Claw**, and ask *"What can you do?"*

Updates, uninstalling and more: [Installation](docs/Installation.md).

## How it works

![Deployment: the headset, the XR Claw Server on a Mac, the OpenClaw Server and the LLM](docs/developers/img/deployment.svg)

| Part | Runs on | Does |
| --- | --- | --- |
| **XR Claw client** (`Assets/`) | Quest, or the Unity Editor | microphone, Momo's face and voice, windows, workspace items |
| **XR Claw Server** (`start-xr-claw-services.sh`) | Mac | speech-to-text, voice analysis (emotion, voiceprints), text-to-speech, SSH tunnel |
| **OpenClaw Server** (`openclaw-server-package/`) | VM on the Mac, or an Ubuntu host | the agent, its persona (`agent/`) and plugin (`openclaw-plugin/`) |
| **LLM** | your provider | the agent's model |

One utterance, step by step: [Architecture](docs/developers/architecture.md).

## Documentation

| I want to… | Read |
| --- | --- |
| install or update XR Claw | [Installation](docs/Installation.md) |
| talk to Momo | [Users](docs/users/README.md), starting with [Getting started](docs/users/getting-started.md) |
| run and troubleshoot the servers | [Operations](docs/operations/README.md) |
| change the code | [Developers](docs/developers/README.md) |
| know why it is built this way | [Architecture decisions](docs/adr/README.md), [Glossary](GLOSSARY.md) |

Every page: [docs/README.md](docs/README.md).

## Contributing

XR Claw is a research prototype of HAW Kiel, developed on the HAW Kiel GitLab; this GitHub repository is a one-way mirror of `main`. Issues and pull requests are welcome here: a maintainer carries accepted ones over. See [CONTRIBUTING.md](CONTRIBUTING.md); security issues: [SECURITY.md](SECURITY.md).

## Licence

Code: [Apache 2.0](LICENSE). Persona text, waiting snippets and Smiley faces: [CC BY 4.0](LICENSE-CONTENT.md). Third-party material: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

> [!IMPORTANT]
> The voice analysis server downloads audeering's emotion model (CC BY-NC-SA 4.0). As shipped, that service is for **non-commercial use only** ([ADR 0003](docs/adr/0003-use-audeering-model-and-openclaw-agent-for-emotion-extraction.md)).

## Citation

*Momo: An Emotionally Aware XR Tutor* (F. Woelk, L. Putzar, S. Schmidt, S. Lukosch, [IARIA AIVR 2027](https://www.iaria.org/conferences2027/CfPAIVR27.html), Barcelona, in preparation). Cite the paper and this software as in [CITATION.cff](CITATION.cff) (GitHub: "Cite this repository"). The DOI and BibTeX follow on publication.
