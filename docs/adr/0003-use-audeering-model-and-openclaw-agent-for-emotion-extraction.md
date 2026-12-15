# ADR 0003: Use the audEERING model and the OpenClaw agent to extract user emotions

* Status: Accepted
* Date: 2026-10-08

## Context
The research goal is that OpenClaw becomes more relatable by "understanding" the emotions of the user. XR Claw users talk to OpenClaw by voice (ADR 0001, ADR 0002), so emotion can be estimated from both how something is said (voice) and what is said (transcript).

Emotion is represented in the dimensional model (valence, arousal, dominance) instead of discrete categories such as "angry" or "happy". Dimensions are continuous, can be smoothed over several turns, and leave the interpretation to the agent.

Requirements:
* Data is kept secure: it is processed only by self-hosted services and by services that are sensitive to data protection, compliant with it and hosted in Europe. Emotion data is sensitive personal data.
* Returns dimensional values (valence, arousal, dominance), not only categories.
* Works on spontaneous speech, not only on acted lab recordings.
* Handles German and English, the languages of the app.
* Fits the existing architecture: audio is already recorded in the XR Claw client and processed by the XR Claw Server (ADR 0002), and the transcript is already sent to OpenClaw.
* Usable in a research project, including its licence.

## Decision
Emotion is extracted in two parts that are combined by the agent:

1. **Voice:** We run the **audEERING `wav2vec2-large-robust-12-ft-emotion-msp-dim`** model locally on the laptop. It is a wav2vec 2.0 model fine-tuned on MSP-Podcast (spontaneous speech) and returns continuous arousal, dominance and valence values for an audio segment. The XR Claw client sends the same recorded audio that goes to `whisper-server` to this model, which runs as a small local service next to it.
2. **Text and context:** The **OpenClaw agent** (on our self-hosted OpenClaw Server, with an LLM reached through our self-hosted LiteLLM proxy) interprets the transcript together with the audio-based valence/arousal/dominance values and the conversation context. It derives the user's emotional state and adapts its behaviour (for example tone, length of replies, checking in when unsure). Where confidence is low, the agent asks instead of assuming.

No separate text-emotion model is used. The LLM covers the text side, which also handles context and sarcasm better than lexicons or small classifiers.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Cloud emotion APIs (e.g. Hume AI) | Audio and transcripts go to a provider that is neither self-hosted nor chosen for data protection and hosting in Europe; needs an account and costs per request. |
| Transcript only (LLM without audio) | Misses tone, pitch and speed of the voice, so arousal in particular is hard to judge from text. Voice is the main extra signal that speech gives us. |
| Categorical speech emotion models (e.g. emotion2vec classifiers) | Return discrete labels, not the dimensional model we want. Dimensions could be regressed from embeddings, but that needs our own training head. |
| Training our own head on frozen wav2vec2/HuBERT/WavLM features (MSP-Podcast, IEMOCAP) | More effort; not needed to get a first working system. Remains an option if the audEERING model performs poorly. |
| Text VAD with NRC VAD Lexicon or a model fine-tuned on EmoBank | Fast, but no context and no sarcasm handling, and extra components to maintain. The agent's LLM already reads the transcript. |
| Separate text-emotion model plus fusion step before the agent | More components and an extra fusion step to tune. The agent can weigh text and audio values itself. Can be added later if the LLM proves too inconsistent. |

## Consequences
* Good: dimensional output (valence, arousal, dominance) from a model trained on spontaneous speech.
* Good: data stays secure: the voice model runs on the laptop, so no audio leaves it, and transcripts and emotion values only reach the self-hosted OpenClaw Server and LiteLLM proxy, and LLMs hosted in Europe that comply with data protection. Emotion recognition from the voice costs nothing per request.
* Good: reuses the audio capture from ADR 0001/0002 and the existing transcript path to OpenClaw. The agent needs no extra emotion model for text.
* Good: the agent sees the raw dimensions and the words together, so it can reason about contradictions, for example calm words with a tense voice.
* Bad: the model is trained on English speech (MSP-Podcast). Accuracy for German is unknown and has to be tested.
* Bad: the model is licensed under CC BY-NC-SA 4.0 (non-commercial). This is fine for the research project but blocks commercial use.
* Bad: per-utterance predictions are noisy, and the values only mean something relative to the model's training annotations. Values should be smoothed over several turns and compared with the user's own baseline instead of read as absolute truth.
* Bad: a second model (Python/PyTorch based) has to run on the laptop next to `whisper-server`, adding setup effort, memory use and some latency per utterance. The latency has not been measured yet.
* Bad: the quality of the interpretation depends on the LLM and may vary between runs. It needs to be evaluated, for example by user ratings of perceived empathy and a comparison with and without the emotion input.
* Bad: detecting emotion is not the same as understanding it. The agent may misread the cause or react wrongly, so it must stay tentative and must not manipulate the user.
* Bad: emotion recognition is regulated in some contexts (for example the EU AI Act in workplaces and education). Studies need informed consent and transparency towards participants.

## When to revisit
* The project is used commercially, so the non-commercial licence of the model no longer fits.
* Accuracy on German speech is too low. Then consider training our own head or another model.
* The added latency per utterance disturbs the conversation.
* The LLM is too inconsistent at interpreting the values. Then add a dedicated text-emotion model and a fusion step.
* A better local dimensional emotion model becomes available.
