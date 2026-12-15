# ADR 0005: Use Qwen3-TTS with streaming for low-latency emotional speech

* Status: Accepted (supersedes ADR 0004); amended 2026-10-16: voice `aiden` at 1.1 times the speed; amended 2026-11-06: Qwen3-TTS 1.7B CustomVoice with temp=0.3 and seed=42 (#132); amended 2026-11-09: speed 1 again, the time stretch cut off the end of every sentence; amended 2026-11-10: the client words the emotion and sends the style instruction, the server only speaks it (#157, ADR 0018); amended 2026-11-11: runtime TTS tab in settings window, client-side speaking style modifier composition, per-request parameter dispatch, and local settings persistence (#156, #181–#185)
* Date: 2026-10-09

## Context
ADR 0004 chose IndexTTS-2.5 because its emotion vector allows continuous control of the tone from PAD values. In use it turned out too slow for a conversation: on the MacBook Pro (M2 Max), IndexTTS needs 7–10 s for a sentence of about 4 s (real-time factor about 2). The user waited about 8 s for the first sound, and longer replies had pauses between sentences. Optimisations (fewer diffusion steps, shorter text chunks, half precision) gained at most about 30 % or broke the model (half precision gives NaNs on Apple Silicon). The speed is limited by PyTorch on Apple Silicon (MPS), which IndexTTS is not optimised for.

Requirements, changed from ADR 0004:
* **Low latency is now the most important requirement.** The first sound should come within a second after the reply arrives, and speech should play without pauses.
* The emotional tone can still be controlled from code. A non-dimensional control (emotion categories, instructions) is acceptable if continuous control is not possible.
* English only. German is no longer needed for speech output.
* Unchanged: runs on our own hardware (no cloud), runs on the laptop as part of the XR Claw Server (ADR 0002), usable in a research project.

## Decision
We use **[Qwen3-TTS](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice) 1.7B CustomVoice** (Alibaba Qwen, Apache 2.0) in the 8-bit MLX version (`mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit`), run with [mlx-audio](https://github.com/Blaizzy/mlx-audio) on the Apple GPU. It replaces the 0.6B model in `tools/tts/tts_server.py` (POST `/tts`; since #157 the request carries the style instruction, see Emotion) following the evaluation in #132.

* **Streaming:** the server sends the speech as raw 16-bit PCM (`audio/L16;rate=24000`) while it is generated, in chunks of 0.32 s. In Unity, `QwenTtsServerTTS` writes the samples into a `SpeechStream`, and `AgentVoice` plays them through a streaming `AudioClip` on the smiley sphere's spatial `AudioSource` as soon as the first chunk arrives. A reply is sent as one request; text is no longer split into sentences on the client.
* **Emotion and style instruction:** Qwen3-TTS takes a style instruction in natural language. Until #157 the server mapped the PAD point to the Plutchik category with the nearest typical point and worded it itself. Since #157 the client owns the emotion and its wording: `AgentVoice` takes the category of the emotion model that the face shows and the intensity (the distance from neutral), `QwenTtsServerTTS.Instruction` words them from `Assets/Resources/TtsDefaults.json` (superseding `QwenInstructions.json`, ADR 0018), and the server speaks the `instruct` it gets in `POST /tts {text, instruct}` (400 without it). The wording is qualified by the intensity, e.g. "Slightly curious and interested.", "Calm and relaxed.", "Very joyful, happy and cheerful."; at neutral it asks for a "Neutral, even tone." On 1.7B, any active speaking style modifier is appended to the instruction. The control is therefore categorical with three intensity levels instead of continuous.
* **Voice, sampling temperature and seed:** preset speaker `aiden` (native English) at `--speed 1`, the model's own pace. `--speed` stretches the audio with WSOLA, but `audiotsm` never outputs its last analysis window, so at 1.1 every sentence lost its last 60 to 80 ms and ended in mid-syllable; it works again with 0.1 s of silence fed in before the flush, which is not done yet. Sampling temperature is default `0.3` with seed `42` (`--temperature` and `--seed` flags), eliminating pace and timbre jitter while achieving superior emotion accuracy (median L2 error 0.433 against typical PAD points) and low streaming latency (0.18 s TTFA).
* **Runtime settings and parameter dispatch (#156, #181–#185):** A dedicated TTS tab in the settings window (between Settings and Diagnostics) exposes interactive controls for voice model (1.7B vs 0.6B), speaker voice, language, speed (0.50×–2.00×), sampling temperature (0.00–1.00), and an optional speaking style modifier (up to 400 characters, appended to the base instruction on 1.7B; disabled on 0.6B). A live prompt & dispatch card shows real-time composed instructions and streaming readiness. Local overrides persist in `xrclaw.json` (falling back cleanly to canonical `Assets/Resources/TtsDefaults.json`, ADR 0018). Each HTTP request to `POST /tts` dispatches active parameters (`model`, `voice`/`speaker`, `lang_code`/`language`, `speed`, `temperature`, and composed `instruct`); the TTS server dynamically switches and caches loaded models in memory.

## Alternatives considered
Measured on the M2 Max with the same test sentence; emotion rated with the emotion server (ADR 0003), intelligibility with whisper (ADR 0001).

| Option | Result | Why not chosen |
|---|---|---|
| Keep IndexTTS-2.5 (ADR 0004), optimised | RTF ~1.4 at best, ~5 s to the first sound, pauses | Too slow; see Context. |
| Qwen3-TTS 1.7B CustomVoice | RTF 0.40 (0.48 at temp 0.3), first audio 0.18–0.44 s; stronger emotional range | Initially chosen 0.6B; upgraded to 1.7B in amendment 2026-11-06 (#132) after evaluation suite proved lower PAD distance error and steady pace. |
| Chatterbox Turbo (Resemble AI, MIT) | RTF 0.37, first streamed audio ~1 s | Emotion only through the reference recording and sound tags; the tone hardly followed the emotional reference clips. Its streaming made generation about 4× slower. |
| Chatterbox (MIT) | RTF 0.44 | Its intensity knob barely changed the tone; no real streaming in mlx-audio. |
| Kyutai TTS | not measured | Emotion only by choosing an emotional voice sample. Candidate if Qwen3-TTS disappoints. |
| Kokoro-82M | not measured | Fastest, but no emotion control. |
| Fish Audio S2.1 Pro (incl. free tier) | not measured | Cloud only: reply text would leave our hardware (ADR 0001), needs an account; free tier only for an initial period. |

Measured values:

| | RTF | first audio (streaming) | arousal neutral / happy / sad / angry / calm | words correct |
|---|---|---|---|---|
| Qwen3-TTS 0.6B | 0.28 | 0.12–0.39 s | 0.37 / 0.58 / 0.34 / 0.61 / 0.29 | 16/16 in all |
| **Qwen3-TTS 1.7B** (temp 0.3) | **0.48** | **0.18 s** | **0.37 / 0.52 / 0.19 / 0.57 / 0.24** | **16/16 in all** |
| Chatterbox Turbo | 0.37 | ~1 s | 0.91 / 0.69 / 0.71 / 0.76 / 0.77 | 14–16/16 |
| Chatterbox | 0.44 | – | 0.86 / 0.72 / 0.74 / 0.76 / 0.79 | 16/16 in all |
| IndexTTS-2.5 (ADR 0004) | ~2 | – | 0.99 / 0.75 / 0.72 / 0.87 / 0.79 | 16/16 in all |

*Note on #132 evaluation:* In the 9-emotion benchmark across Set A and Set B utterances, Qwen3-TTS 1.7B (temp 0.3) achieved a median L2 distance error of 0.433 against typical PAD points (compared to 0.516–0.565 for 0.6B).


## Consequences
* Good: the first sound comes about 0.15 s after the request instead of about 8 s; an 8 s reply is generated in under 3 s, so playback has no pauses.
* Good: the tone follows the emotion measurably, in the expected direction: happy and angry with more arousal and dominance, sad and calm with less. Valence hardly differs in the measurement, as with all tested models.
* Good: Apache 2.0, no restrictions for commercial use. Smaller footprint (about 2 GB of model files instead of 12 GB for the IndexTTS checkout with its environment and weights), no separate checkout: `uv run tools/tts/tts_server.py` installs everything. Starts in seconds once the model is cached.
* Good: the Unity side stays behind `ITextToSpeech`; the interface now returns a `SpeechStream`, which also suits other streaming backends.
* Good: voice model, acoustics, and speaking style modifier can be tuned and auditioned at runtime without restarting the server or editing config files.
* Good: TTS server loads models lazily and keeps them cached in memory, allowing instant switching back and forth between 1.7B and 0.6B.
* Bad: the emotion is no longer continuous. Three intensity levels of eight categories replace the 8-dimensional vector; small slider movements around neutral do not change the voice. The PAD anchors and the wording of the instructions are our own and should be tuned by listening.
* Bad: only the model's preset voices can be combined with emotion instructions. Voice cloning (Base model) does not take instructions.
* Bad: the tone is fixed per reply; a slider change applies to the next reply, not within one.
* Bad: MLX runs on Apple Silicon only; another machine would need a different runtime (Qwen3-TTS also runs with PyTorch on NVIDIA GPUs).
* Bad: the instruction is interpreted by the model and may vary between runs.

## When to revisit
* A local model offers continuous emotion control at a similar speed.
* The emotional range of the 0.6B model turns out too small in user tests (addressed in #132 by upgrading to 1.7B with temperature 0.3).
* XR Claw needs a custom or cloned voice for the agent.
