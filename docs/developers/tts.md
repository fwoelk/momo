# Voice

Momo's voice speaks in the same emotion as her face. **The client owns the emotion and its wording; the TTS server only speaks the instruction it gets.**

```
smiley.Destination (PAD point the face is heading to)
   │  AgentVoice, once per reply:
   │    category  = EmotionTranslations.Create(model).ToCategory(destination)
   │    intensity = min(1, distance from neutral)
   ▼
ITextToSpeech.Synthesize(stream, text, category, intensity)
   │  QwenTtsServerTTS.Instruction(category, intensity)  ◄── Assets/Resources/QwenInstructions.json
   ▼
POST /tts {text, instruct} ──► tts_server.py ──► 16-bit PCM chunks ──► SpeechStream ──► AudioSource on the face
```

The server answers 400 when `instruct` is missing, empty or over 500 characters; it knows no PAD point and no wording. Tables both C# and Python need (`QwenInstructions.json`: thresholds and three wordings per category; `EmotionModels.json`: Plutchik's typical PAD points; Russell's 28 categories live in C# only) are JSON files under `Assets/Resources/` ([ADR 0018](../adr/0018-tables-shared-by-the-client-and-the-tools-live-in-json-files.md)).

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
  class ITextToSpeech {
    <<interface>>
    +Synthesize(stream, text, category, intensity)
  }
  class QwenTtsServerTTS {
    +string LastInstruction
    +Instruction(category, intensity)$ string
  }
  class tts_server_py {
    POST tts with text and instruct
  }
  class evaluate_py
  AgentVoice --> EmotionSmiley : reads Destination
  AgentVoice --> IEmotionTranslation : category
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

## In Unity

`AgentVoice` sits on an object under `SmileySphere`, so the 3D `AudioSource` makes the voice come from the face. A piece of the reply starts once `AgentVoice.prebufferSeconds` (0.5 s) of it has arrived, so Bluetooth headphones, which read ahead, do not play silence into the speech. While Momo works on a reply, a recorded waiting snippet fills the silence: the clips in `Assets/Audio/WaitingSnippets` were generated once with the TTS server (neutral, default voice and speed) and trimmed; **regenerate them when the voice or speed changes**. Details: `AgentVoice`, `SpeechStream`, `QwenTtsServerTTS`.

## Known limitations

- **Russell's model is spoken flat.** The wording table knows Plutchik's eight categories and neutral; Russell's 28 categories get the neutral wording until #169 decides otherwise.
- **Slider mode** (a hand-set PAD point, `EmotionInput.SelectedCategory` null): the voice uses the nearest category as if the point were on its typical point; sliders set the value at once, with no glide; near a border a small move flips the wording; the emotion is taken once per reply, so a move during a reply changes the next one; Russell's dominance is always 0.
- **Intensity is the distance from neutral**, so typical points far from neutral sound "Very" (joy 0.95, sadness 0.90) and near ones "Slightly" (disgust 0.42, anticipation 0.18). Whether intensity should be relative to the category's typical point is open.

## Comparing TTS models

```sh
# qwen is XR Claw's own TTS server; five emotions per candidate: time to first audio, speed, emotion (voice analysis), intelligibility (whisper), as in ADR 0005
python3 tools/tts/compare_tts.py qwen gemini-3.8-flash-lite-tts --save /tmp/speech

# local candidates (Qwen3-TTS 0.6B/1.7B, CosyVoice 2) over Plutchik's categories: TTFA, RTF, WPM, emotion accuracy via the local audeering model; HTML report
uv run tools/tts/evaluate.py --mock    # no GPU, writes tmp/tts_eval/index.html
uv run tools/tts/evaluate.py           # full run on Apple silicon
python3 tools/tts/test_evaluate.py     # its unit tests
```

Gemini models need `GEMINI_API_KEY` or `UserSettings/GeminiApiKey.txt`, and send the test sentence to Google. `evaluate.py` uses two sentence sets (A: one per category, B: one shared). Server flags and test: [Text-to-speech](../operations/text-to-speech.md).
