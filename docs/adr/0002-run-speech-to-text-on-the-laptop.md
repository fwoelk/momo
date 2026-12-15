# ADR 0002: Run speech-to-text on the laptop, not on the headset

* Status: Accepted
* Date: 2026-10-07

## Context
ADR 0001 selects Whisper (whisper.cpp) for speech-to-text. The XR Claw client is developed in the Unity Editor on a MacBook Pro (M2 Max, 32 GB RAM) and will later run on a Meta Quest or an Apple Vision Pro. Whisper therefore has to run either on the headset or on another machine.

Relevant facts:
* The headset already depends on the laptop: the OpenClaw Server is reached through an SSH tunnel that runs on the laptop (`127.0.0.1:18789`). Without the laptop and a network connection, XR Claw cannot get answers anyway.
* Quest 3 (Snapdragon XR2 Gen 2) can only run small Whisper models (base/small) at acceptable speed. Those models are less accurate, and inference competes with rendering for CPU/GPU, power and heat.
* Vision Pro is powerful enough for larger models, but needs a native Swift plugin (WhisperKit or Apple's Speech framework) and a separate code path.
* The M2 Max has enough GPU power and memory for the largest practical Whisper models.

## Decision
Whisper runs on the **laptop** as `whisper-server`, the HTTP server that ships with whisper.cpp (installed with `brew install whisper-cpp`). It uses Metal for GPU acceleration and the model **large-v3-turbo, quantized to q5_0** (~550 MB).

The XR Claw client records audio from the microphone and sends it over HTTP to the server's `/inference` endpoint as a 16-bit mono WAV file. The transcript is then sent to OpenClaw.

In Unity, speech-to-text sits behind the interface `ISpeechToText`. `WhisperServerSTT` is the implementation that talks to the server; its address (`baseUrl`) is set in the Inspector.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| On Quest with whisper.cpp (e.g. via the whisper.unity plugin) | Only small models are practical; lower accuracy, especially for German; extra load during rendering; native plugin per platform. |
| On Vision Pro with Apple's Speech framework or WhisperKit | Needs a Swift plugin and a Vision Pro-only code path; not usable on Quest or in the Editor. |
| Inside the Unity app on the Mac (whisper.unity plugin) | Works in the Editor, but not on the headset, and ties the project to the plugin's whisper.cpp version. A separate server process also never stalls Unity's frame loop. |
| Smaller or distilled models on the laptop (base, small, distil-*) | Lower accuracy; the distil-* models are English-only. The M2 Max has enough headroom for large-v3-turbo. |

## Consequences
* Good: one code path for the Editor, Quest and Vision Pro; no native plugins in the Unity project.
* Good: the largest practical model is used. Measured on the M2 Max, an 11 s English test clip (`TestAudio/jfk.wav`) was transcribed correctly in about 1.9 s in total with `whisper-cli`.
* Good: models and settings can be changed by restarting the server, without rebuilding the app.
* Good: `ISpeechToText` allows adding on-device backends later without changing the chat UI.
* Bad: speech input needs the laptop running `whisper-server` and a network connection between headset and laptop. This adds no new dependency, because OpenClaw already requires the laptop.
* Bad: the model (~550 MB) is not part of the repository and has to be downloaded separately on the laptop (see `docs/operations/speech-to-text.md`).
* Bad: the recognition language is fixed when the server starts (`-l en`, `-l de` or `-l auto`), not per request.
* Bad: audio is sent over the local network. The added latency has not been measured yet; on a local Wi-Fi network it is expected to be small compared to the transcription and LLM response times.
* Bad: for headset access the server has to listen on all interfaces (`--host 0.0.0.0`). `whisper-server` has no authentication, so anyone on the same network can use it. Use a trusted network or restrict access with the macOS firewall.
* Bad: on the headset, `baseUrl` has to point to the XR Claw Server address instead of `127.0.0.1`.

## When to revisit
* Speech input must work without the laptop, for example offline or standalone use.
* Network latency or reliability on the target network turns out to be a problem.
* OpenClaw becomes reachable from the headset directly, removing the laptop dependency.
