# ADR 0004: Use IndexTTS-2.5 for emotional text-to-speech

* Status: Superseded by ADR 0005
* Date: 2026-10-09

## Context
OpenClaw's replies are shown as text on the chat billboard. In a VR headset, a spoken reply is easier to follow and makes the agent feel more present, so XR Claw needs text-to-speech (TTS).

The research goal is that OpenClaw becomes more relatable through emotions (ADR 0003). The agent's emotion is modelled as a point in the PAD space (valence, arousal, dominance, each 0..1) and already shown by the smiley. The voice should express the same emotion, so the emotional tone has to be controllable per utterance, ideally continuously from PAD values.

Requirements:
* The emotional tone of the speech can be controlled from code, as continuously as possible. This is the most important requirement.
* Runs on our own hardware. No text is sent to a cloud service (same reasoning as ADR 0001). Replies can repeat personal content from the conversation.
* English. German is optional.
* A consistent voice for the agent, independent of the emotion.
* Fits the existing architecture: the XR Claw Server runs on the laptop (MacBook Pro M2 Max) and the XR Claw client talks to it over HTTP (ADR 0002).
* Usable in a research project, including its licence.

## Decision
We use **[IndexTTS-2.5](https://github.com/index-tts/index-tts)** (Bilibili IndexTeam, released 2026-08), running locally on the laptop as a small HTTP server (`tools/tts/tts_server.py`, POST `/tts`) next to `whisper-server` and the emotion server.

IndexTTS clones the agent's voice from one short reference recording and controls emotion separately from the voice, with an **emotion vector** of eight weights: happy, angry, sad, afraid, disgusted, melancholic, surprised, calm. The server maps a PAD point to this vector:
* Every emotion has an anchor point in the PAD space (after the table in `docs/research/emotions.md`).
* The weights are a softmax over the distances to the anchors, so neighbouring emotions blend, the same way the smiley blends its reference faces.
* The intensity (sum of the weights, at most 0.8 as recommended by IndexTTS) grows with the distance from neutral (0.5, 0.5, 0.5). At neutral, the voice keeps the tone of the reference recording.

In Unity, TTS sits behind the interface `ITextToSpeech` (text + PAD in, `AudioClip` out); `IndexTtsServerTTS` is the implementation that talks to the server. `AgentVoice` on the smiley sphere plays each reply sentence by sentence through a spatial `AudioSource`. It takes the tone from the smiley's PAD values, which are set with the IMGUI sliders for now. The emotion recognized from the user's voice (ADR 0003) no longer moves the smiley; it is only shown in the chat.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Cloud TTS (ElevenLabs, OpenAI `gpt-4o-mini-tts`, Azure, Hume Octave) | Very good emotional control, but text leaves our hardware; needs accounts and costs per request. |
| Piper | Fast, German voices, runs even on the headset, but no emotion control. |
| Kokoro-82M | Fast and good English, but no emotion control and no German. |
| Chatterbox (Resemble AI) | Easy to run on Apple Silicon, MIT licence, but only one "exaggeration" knob (intensity), so valence and dominance cannot be expressed. |
| Zonos (Zyphra) | Also an emotion vector, Apache 2.0, German. Its emotion conditioning is reported to be unreliable and its macOS support is weaker. Candidate if German becomes a must. |
| Fish Audio S2 Pro, CosyVoice 3 | Very expressive control with natural-language tags. Better suited for the agent writing the tone into its replies than for a continuous mapping from PAD; harder to reproduce and evaluate. Fish Audio's research licence is non-commercial. |
| IndexTTS-2 | Same emotion control, but slower and only Chinese/English; 2.5 is its successor. |
| Research models with direct PAD conditioning (UDDETTS, EmoSphere-TTS) | Exactly the desired control, but research code without maintained releases. |
| Running TTS on the headset | Quest cannot run a model of this size; same reasoning as ADR 0002. |

## Consequences
* Good: the emotional tone is controlled continuously from PAD values, consistent with the smiley. The voice stays the same across emotions.
* Good: everything runs locally; no cost per request. Any voice can be used by changing the reference recording (`--voice`).
* Good: measurable. The emotion server (ADR 0003) can rate the generated speech. In a first test, the same sentence was rated valence 0.59 with a happy PAD point (0.9/0.75/0.7) and 0.28 with a sad one (0.1/0.2/0.25).
* Good: `ITextToSpeech` allows other backends later without changing the chat or `AgentVoice`.
* Bad: **slow on the M2 Max.** IndexTTS is optimised for NVIDIA GPUs; on Apple Silicon (MPS, float32) a sentence of about 4 s takes 7–10 s to synthesize (real-time factor about 2) with beam search turned off (`num_beams=1`; the default of 3 beams is about twice as slow). Speaking sentence by sentence brings the first sound to about one sentence's synthesis time after the reply, but longer replies have pauses between sentences.
* Bad: no German. IndexTTS-2.5 speaks Chinese, English, Japanese, Spanish and Arabic.
* Bad: a third Python/PyTorch service on the laptop. It needs about 5 GB of model files, a separate checkout of the IndexTTS repository (outside this repository, see `docs/operations/text-to-speech.md`), and about a minute to start.
* Bad: the PAD anchors of the eight emotions are our own estimates and have to be tuned by listening and with the emotion server.
* Bad: licence is the bilibili Model Use License: fine for research, commercial use only below the licence's thresholds.
* Bad: voice cloning can imitate real people. Only use reference recordings with the speaker's consent.
* Bad: markdown and other formatting in replies are read as text; the agent should answer in plain sentences.

## When to revisit
* Latency disturbs the conversation. Options: a machine with an NVIDIA GPU, IndexTTS's vLLM deployment, or a faster model.
* German becomes a must.
* The agent produces its own emotion, or writes the tone into its replies. Then consider tag-based models (Fish Audio S2, CosyVoice 3).
* The project is used commercially beyond the licence's thresholds.
