# The voice follows the emotion category

Built in #157. The face, the posture and the voice show the same emotion (GLOSSARY.md). **The client owns the emotion and its wording; the TTS server only speaks the style instruction it gets.**

Once per reply, `AgentVoice` takes the destination of the smiley (where the face is going, not the in-between point of a glide) and turns it into an emotion category of the selected emotion model and an intensity, the distance from neutral, at most 1. `QwenTtsServerTTS` words both as the Qwen3 style instruction from `Assets/Resources/QwenInstructions.json` and sends `POST /tts` with `text` and `instruct`. The server answers 400 when `instruct` is missing, empty or longer than 500 characters; it knows no PAD point and no wording. The tables the client and the tools share are JSON files that both read (ADR 0018).

What each class does in detail is in its `/// <summary>`.

```
smiley.Destination (PAD point)
   |  AgentVoice, once per reply
   |  EmotionTranslations.Create(smiley.EmotionModel).ToCategory(destination)
   |  intensity = min(1, distance from neutral)
   v
ITextToSpeech.Synthesize(stream, text, category, intensity)
   |  QwenTtsServerTTS.Instruction(category, intensity)   <-- QwenInstructions.json
   v
POST /tts {text, instruct}  --->  tts_server.py speaks instruct  --->  PCM stream  --->  SpeechStream
```

```mermaid
classDiagram
  direction LR

  class AgentVoice {
    -EmotionSmiley smiley
    -TakeEmotion()
  }

  class EmotionSmiley {
    +Vector3 Destination
    +EmotionModel EmotionModel
  }

  class IEmotionTranslation {
    <<interface>>
    +ToCategory(Vector3 pad) string
  }

  class EmotionTranslationPlutchik {
    reads EmotionModels.json
  }

  class EmotionTranslationRussell {
    28 categories in C# only
  }

  class ITextToSpeech {
    <<interface>>
    +Synthesize(SpeechStream stream, string text, string category, float intensity)
  }

  class QwenTtsServerTTS {
    +string LastInstruction
    +string LastTextStart
    +Instruction(string category, float intensity)$ string
  }

  class QwenInstructions_json {
    thresholds and three wordings per category
  }

  class EmotionModels_json {
    typical PAD points of Plutchik
  }

  class tts_server_py {
    POST tts with text and instruct
    400 without instruct
  }

  class evaluate_py {
    PROTOTYPE_PAD
    qwen_instruction
  }

  AgentVoice --> EmotionSmiley : reads Destination
  AgentVoice --> IEmotionTranslation : category of the destination
  IEmotionTranslation <|.. EmotionTranslationPlutchik
  IEmotionTranslation <|.. EmotionTranslationRussell
  EmotionTranslationPlutchik ..> EmotionModels_json : loads
  AgentVoice --> ITextToSpeech : category and intensity
  ITextToSpeech <|.. QwenTtsServerTTS
  QwenTtsServerTTS ..> QwenInstructions_json : loads
  QwenTtsServerTTS --> tts_server_py : text and instruct
  evaluate_py ..> EmotionModels_json : reads
  evaluate_py ..> QwenInstructions_json : reads
```

```mermaid
sequenceDiagram
  participant AV as AgentVoice
  participant SM as EmotionSmiley
  participant QT as QwenTtsServerTTS
  participant TS as tts_server.py

  AV->>SM: Destination and EmotionModel
  Note over AV: category and intensity taken once per reply
  AV->>QT: Synthesize with stream, text, category, intensity
  Note over QT: Instruction words them from QwenInstructions.json
  QT->>TS: POST tts with text and instruct
  TS-->>QT: 16-bit PCM chunks while generated
  QT-->>AV: samples written into the SpeechStream
```

## Not handled

- **Russell.** The wording table knows Plutchik's eight categories and neutral. A category of Russell's model gets the neutral wording, so speech with the Russell model selected is flat until #169 decides how its 28 categories are spoken.
- **Slider mode** (the user picks a PAD point, `EmotionInput.SelectedCategory` is null). Documented only, no change:
  - The category is the nearest typical point, which can be far from the selected point (the Diagnostics line shows the distance, e.g. "anger (0.32)"); the voice says the category as if the point were on its typical point.
  - Near a border between two categories, a small slider move flips the category and so the wording.
  - Sliders set the value at once, with no glide, and the emotion is taken once per reply: a slider moved during a reply changes only the next reply.
  - Russell has no dominance (always 0), so the dominance slider changes nothing in the voice there.
- **Intensity at the typical points.** With the intensity as the distance from neutral, the typical points of disgust (0.42) and anticipation (0.18) are spoken "Slightly", those of joy (0.95) and sadness (0.90) "Very". To be decided after listening whether the intensity should be relative to the typical point of the category.

## Changes from the approved diagram

The diagram approved in #157 (`tts-architecture.html`) showed the server wording the category. Built differently:

- The wording moved from the server to `QwenTtsServerTTS.Instruction`, as #156 decided; the server speaks `instruct` as given.
- The wording and the typical points of Plutchik's model are JSON files under `Assets/Resources/` that C# and Python read (ADR 0018), not tables in the server.

## The voice in Unity

`AgentVoice` on the object under the `SmileySphere` speaks every reply through its 3D `AudioSource`, so the voice comes from the face, in the emotion of the smiley's destination, taken once per reply. A piece of the reply starts to play once `AgentVoice.prebufferSeconds` (0.5 s) of it has arrived, so Bluetooth headphones, which read ahead, do not play silence into the speech. While Momo works on a reply to the user, a short recorded waiting snippet ("Hmm.", "Let me think.", ...) fills the silence. The snippets in `Assets/Audio/WaitingSnippets` were generated once with the TTS server in a neutral tone, with the server's default voice and speed, and trimmed; generate them again when the voice or speed changes.

Details: the summaries of `AgentVoice`, `SpeechStream` and `QwenTtsServerTTS`.

The server's install, startup flags and test are in [operations/text-to-speech.md](../operations/text-to-speech.md).

## Comparing and evaluating TTS models

To compare another text-to-speech model with this one, `tools/tts/compare_tts.py` lets each candidate speak a test sentence in five emotions (an emotion category and an intensity, worded by `qwen_instruction` in `tools/tts/evaluate.py`) and measures the time to the first audio, the speed, the emotion (with the voice analysis server) and the intelligibility (with whisper), as in ADR 0005. Besides XR Claw's own TTS server (`qwen`) it knows the TTS models of Google's Gemini API, which need a key in `GEMINI_API_KEY` or `UserSettings/GeminiApiKey.txt`; the test sentence is then sent to Google.

```sh
python3 tools/tts/compare_tts.py qwen gemini-3.8-flash-lite-tts --save /tmp/speech
```

### Category-steered TTS evaluation suite

To evaluate and benchmark local candidate models (Qwen3-TTS 0.6B/1.7B, CosyVoice 2) across Plutchik emotion categories (Set A category-specific, Set B common sentence), latency (TTFA, RTF), speaking pace (WPM), and emotion accuracy against typical PAD points (via the local audeering emotion model, generating an interactive HTML comparison report):

```sh
uv run tools/tts/evaluate.py --mock   # quick test run without GPU, generates tmp/tts_eval/index.html
uv run tools/tts/evaluate.py          # full live benchmark on Apple Silicon
python3 tools/tts/test_evaluate.py    # unit tests for PAD distances, summary stats and report generation
```
