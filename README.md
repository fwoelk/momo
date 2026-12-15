# XR Claw

**An emotionally aware AI tutor, Momo, in your VR headset.**

[![License: Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)
[![Release](https://img.shields.io/badge/release-v0.5.dev-orange.svg)](CHANGELOG.md)
[![Unity 6000.6](https://img.shields.io/badge/Unity-6000.6.11f1-black.svg?logo=unity)](https://unity.com/releases/editor/archive)
[![Platform: Meta Quest 3S](https://img.shields.io/badge/platform-Meta%20Quest%203S-lightgrey.svg)](docs/users/getting-started.md)

![Momo greeting in the desktop scene](docs/img/momo.png)

[![Momo introduces itself to a new user (animated, click for the video with sound)](docs/img/momo-introduction.gif)](docs/img/momo-introduction.mp4)

XR Claw is a Unity app for the Meta Quest that brings an [OpenClaw](https://github.com/openclaw/openclaw) agent into mixed reality.

**Needs:** a Mac, Unity 6000.6.11f1, an OpenClaw Server (Ubuntu) and an LLM endpoint; a Meta Quest 3S for the headset app.

## Features

- **Voice conversation** with local speech-to-text (whisper.cpp) and emotional text-to-speech (Qwen3-TTS)
- **Emotion awareness**: recognizes emotion in speech and answers with matching facial expressions and head gestures
- **Speaker recognition**: tells users apart by voice and remembers them
- **Language lessons**: Momo teaches through an agent skill, from level B1 up
- **Shared workspace**: Momo opens notes, code, images, videos, audio, web pages and 3D models next to the conversation
- **Eyes in the room**: Momo can look through the headset's camera when asked
- **Headset or desktop**: runs on the Quest or in the Unity Editor, by voice or by text



## Documentation

| I want to… | Go to |
| --- | --- |
| install XR Claw from a release (OpenClaw Server, XR Claw Server, headset) | [docs/Installation.md](docs/Installation.md) |
| wear the headset and talk to Momo | [docs/users/getting-started.md](docs/users/getting-started.md) |
| run the XR Claw Server for a demo | [docs/operations/README.md](docs/operations/README.md) |
| work on the Unity project | [docs/developers/setup.md](docs/developers/setup.md) |
| understand how it is built | [docs/developers/architecture.md](docs/developers/architecture.md) |
| read the decisions behind it | [docs/adr/README.md](docs/adr/README.md) |
| look up a term | [GLOSSARY.md](GLOSSARY.md) |

The full index is [docs/README.md](docs/README.md).

## How it works

![Deployment of Momo](docs/developers/img/deployment.svg)

For every utterance, the headset sends the user's audio over Wi-Fi to the XR Claw Server and gets back text, emotion and who spoke. It sends that to the OpenClaw Server over a WebSocket through an SSH tunnel; the OpenClaw Server asks the LLM. The reply is spoken by the TTS service. Details: [docs/developers/architecture.md](docs/developers/architecture.md).

### Components

- **Unity XR client** (this project): headset app, desktop scene, Momo's face and the windows ([setup](docs/developers/setup.md))
- **OpenClaw Server**: the agent, the `xrclaw` plugin and Momo's persona ([OpenClaw Server](docs/operations/openclaw-server.md))
- **Speech-to-text**: local whisper.cpp with voice activity detection ([speech-to-text](docs/operations/speech-to-text.md))
- **Voice analysis**: speech emotion and voiceprints ([voice analysis](docs/operations/voice-analysis.md))
- **Text-to-speech**: local Qwen3-TTS, steered by emotion ([text-to-speech](docs/operations/text-to-speech.md))

### Repository layout

| Path | What lives there |
| --- | --- |
| `Assets/` | the Unity client, its tests (`Assets/Tests`) and the shared prefabs (`Assets/Prefabs`) |
| `agent/` | Momo's persona core (`SOUL.md`, `IDENTITY.md`, `AGENTS.md`), deployed to the OpenClaw Server |
| `openclaw-plugin/` | the OpenClaw plugin `xrclaw` with the `report_user` signal and shared workspace tools and HTTP routes |
| `tools/` | XR Claw Server components, deploy scripts, evaluation and measurement scripts |
| `dist/` | the OpenClaw Server package, `xr-claw-openclaw-server-<version>.tar.gz`, ready to copy to an OpenClaw Server |
| `docs/` | [the documentation](docs/README.md): users, developers, operations, agents, ADRs, research |

## Contributing

XR Claw is a research prototype from HAW Kiel, developed on the HAW Kiel GitLab; this GitHub repository is a one-way mirror of `main`. Issues and pull requests are welcome: a maintainer applies them by hand. See [CONTRIBUTING.md](CONTRIBUTING.md), [CODING_STANDARDS.md](CODING_STANDARDS.md), [docs/developers/testing.md](docs/developers/testing.md) and the [Code of Conduct](CODE_OF_CONDUCT.md). Security issues: [SECURITY.md](SECURITY.md). Releases: [CHANGELOG.md](CHANGELOG.md).

## Licence

The code is under the [Apache License 2.0](LICENSE). The persona text, waiting snippets and Smiley faces are under [CC BY 4.0](LICENSE-CONTENT.md). Third-party material keeps its own terms: see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). The voice analysis server downloads audeering's emotion model, licensed CC BY-NC-SA 4.0: as shipped, that service is for non-commercial use only (ADR 0003).

## Citation

The paper *Momo: An Emotionally Aware XR Tutor* (F. Woelk, L. Putzar, S. Schmidt, S. Lukosch, IEEE AIVR 2027) is in preparation: cite it and this software as given in [CITATION.cff](CITATION.cff) (GitHub shows it under "Cite this repository"). Once the paper is out, its DOI and a BibTeX entry go here.

