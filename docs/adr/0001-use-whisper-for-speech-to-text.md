# ADR 0001: Use Whisper (whisper.cpp) for speech-to-text

* Status: Accepted
* Date: 2026-10-07

## Context
XR Claw is used with a VR headset, where typing on a keyboard is impractical. Users should be able to talk to OpenClaw instead, so the app needs speech-to-text (STT).

Requirements:
* Runs on our own hardware. No audio is sent to a cloud service (privacy, no per-request cost, no account).
* Recognizes German and English.
* Fast enough for conversation: a transcript within about a second after the user stops speaking.
* Available on all platforms we may run it on: macOS (development laptop), Android (Meta Quest) and visionOS (Apple Vision Pro).

Where the speech recognition runs is decided separately in ADR 0002.

## Decision
We use OpenAI's open **Whisper** speech recognition models, run with **[whisper.cpp](https://github.com/ggml-org/whisper.cpp)**, a native C/C++ implementation of Whisper.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Cloud STT (Meta Voice SDK / Wit.ai, OpenAI API, Google, Azure) | Audio leaves our hardware; needs accounts and network access to the provider; costs per request. |
| Apple Speech framework (`SpeechAnalyzer`) | Apple platforms only, so it does not run on Quest. |
| Android `SpeechRecognizer` | Relies on Google services, which Quest (Horizon OS) does not provide; not available on Apple platforms. |
| Python Whisper implementations (openai-whisper, faster-whisper, mlx-whisper) | Need a Python environment and do not run on the headsets; faster-whisper has no GPU acceleration on Mac; mlx-whisper is Apple-only. |
| Whisper via Unity Inference Engine | Runs inside Unity on every platform, but in practice only with the smallest Whisper model, which is noticeably less accurate, especially for German. |

## Consequences
* Good: high recognition quality for German and English, multilingual in one model, no cloud service, free.
* Good: whisper.cpp builds for macOS (with Metal GPU acceleration), Android and visionOS, so the engine does not have to change if the place where it runs changes (ADR 0002).
* Good: a range of model sizes (tiny to large) lets us trade accuracy against speed per platform.
* Bad: Whisper transcribes complete audio segments and has no native streaming mode. The full transcription time is added after the user stops speaking, and there are no live partial results. (The UI used push-to-talk at first; since ADR 0009 the client cuts the microphone signal into utterances itself.)
* Bad: Whisper may return `[BLANK_AUDIO]` or invent text for silence or noise. The client ignores `[BLANK_AUDIO]`.
* Bad: automatic language detection is less reliable than setting the language explicitly.
