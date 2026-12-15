# Third-party notices

XR Claw's code is under the Apache License 2.0 (`LICENSE`); its own persona text, waiting snippets and Smiley faces are under CC BY 4.0 (`LICENSE-CONTENT.md`). This file lists what it uses from others. Material that is only downloaded, not stored in this repository, keeps its own terms.

## In this repository

| What | Where | Licence |
|---|---|---|
| Inter (fonts) | `Assets/Resources/Fonts/Inter-*.ttf` | SIL OFL 1.1, `Inter-LICENSE.txt` |
| JetBrains Mono | `Assets/Resources/Fonts/JetBrainsMono-Regular.ttf` | SIL OFL 1.1, `JetBrainsMono-LICENSE.txt` |
| Liberation Sans | `Assets/TextMesh Pro/Fonts/LiberationSans.ttf` | SIL OFL 1.1 ([liberationfonts/liberation-fonts](https://github.com/liberationfonts/liberation-fonts)) |
| Markdig (binary) | `Assets/Plugins/Markdig/Markdig.dll` | BSD 2-Clause, © Alexandre Mutel ([xoofx/markdig](https://github.com/xoofx/markdig)) |
| XR Interaction Toolkit samples 3.7.0 | `Assets/Samples/XR Interaction Toolkit/` | Unity Companion License |
| XR Hands samples 1.10.0 | `Assets/Samples/XR Hands/` | Unity Companion License |
| `jfk.wav` (test audio) | `TestAudio/jfk.wav` | Speech clip as in the [whisper.cpp](https://github.com/ggml-org/whisper.cpp) samples (MIT for the code) |

The waiting snippets (`Assets/Audio/WaitingSnippets/`) and the Smiley faces (`Assets/Smiley/Emotions/`) were created in this project (CC BY 4.0, `LICENSE-CONTENT.md`). The ratings of eight words from Warriner et al. (2013, [doi:10.3758/s13428-012-0314-x](https://doi.org/10.3758/s13428-012-0314-x)) are in `Assets/Resources/EmotionModels.json`; the full norm table is not included.

## Unity packages (fetched by the Package Manager)

From the Unity registry: AI Navigation, Input System, Newtonsoft Json, Pipeline, Universal Render Pipeline, Test Framework, Timeline, UGUI, Visual Scripting, XR Hands, XR Interaction Toolkit, Meta OpenXR, OpenXR. Each carries its own licence file (mostly the Unity Companion License). From GitHub: `xrwebview` and `openwebview` ([fwoelk/XRWebview](https://github.com/fwoelk/XRWebview), v0.5.0).

## Models and services (downloaded when the servers run)

| What | Used by | Licence |
|---|---|---|
| [audeering wav2vec2-large-robust-12-ft-emotion-msp-dim](https://huggingface.co/audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim) | `tools/voice_analysis` | CC BY-NC-SA 4.0: non-commercial; audeering offers a commercial licence (ADR 0003) |
| [SpeechBrain ECAPA](https://huggingface.co/speechbrain/spkrec-ecapa-voxceleb) | `tools/voice_analysis` | Apache 2.0 |
| [Qwen3-TTS 1.7B CustomVoice](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice) (MLX 8-bit build) | `tools/tts` | Apache 2.0 |
| [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and its ggml Whisper models | `start-xr-claw-services.sh` | MIT |
| [Silero VAD](https://github.com/snakers4/silero-vad) | `start-xr-claw-services.sh` | MIT |
| [OpenClaw](https://github.com/openclaw/openclaw) gateway | runtime, not included | MIT |

## Libraries (installed by `uv` and `npm`, not stored here)

- `tools/`: torch, torchaudio, transformers, numpy, speechbrain (Apache 2.0), mlx-audio 0.5.8 (MIT), audiotsm 0.1.2 (MIT).
- `openclaw-plugin/`: typebox (MIT), TypeScript, `@types/node`.

## Full notices

### Markdig 1.5.1

`Assets/Plugins/Markdig/Markdig.dll` (netstandard2.1), https://github.com/xoofx/markdig. BSD 2-Clause License.

Copyright (c) 2018-2025, Alexandre Mutel. All rights reserved.

Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

### JetBrains Mono

`Assets/Resources/Fonts/JetBrainsMono-Regular.ttf`, the monospace font of Markdown notes. SIL Open Font License 1.1, in `Assets/Resources/Fonts/JetBrainsMono-LICENSE.txt`.

### Inter

`Assets/Resources/Fonts/Inter-*.ttf`, license in `Assets/Resources/Fonts/Inter-LICENSE.txt`.
