# ADR 0018: Tables shared by the client and the tools live in JSON files

* Status: Accepted; amended 2026-11-11: TtsDefaults.json supersedes QwenInstructions.json and hardcoded TTS constants (#156, #181–#185)
* Date: 2026-11-10

## Context
The Unity client and the Python tools need the same tables. Until #157, `PROTOTYPE_PAD` in `tools/tts/tts_server.py` was a copy of the typical points in `EmotionTranslationPlutchik.cs`, and nothing tied the two together: a change took two edits in two languages. When #157 moved the wording of the style instruction into the client (`QwenTtsServerTTS`), the wording table would have become a second such copy, because `tools/tts/evaluate.py` still needs both tables in Python (the L2 distance to the typical point, and prompts worded like the client). `Assets/Smiley/emotion_faces.json`, which `tools/smiley/smiley.py` reads by path, already shows that a data file works for both languages (ADR 0007).

Requirements:
* Each table exists once.
* The runtime TTS server does not depend on the benchmark or on the tables: it speaks the instruction it gets.
* Unity reads the file in a player build too, with `JsonUtility`, which reads no dictionaries.

## Decision
A table that the client and the tools share lives once, as a JSON file under `Assets/Resources/`. C# loads it with `Resources.Load<TextAsset>` (as `AppVersion` loads `BuildVersion`), Python reads it by path (as `smiley.py` reads `emotion_faces.json`). Lists are arrays of objects with a `name`. Each file has a `_comment` with its source and the formulas.

* `EmotionModels.json`: the typical PAD points of Plutchik's emotion model and its axis weights, read by `EmotionTranslationPlutchik` and `evaluate.py`. Russell's model stays in `EmotionTranslationRussell.cs`: it has no copy elsewhere, and its angles carry "published"/"recomputed" notes.
* `TtsDefaults.json` (added 2026-11-11, #181): the single canonical source of truth for runtime TTS default parameters (model, voice, language, speed, temperature), persona prompt, emotion thresholds and category wordings, read by `TtsSettings.cs`, `QwenTtsServerTTS.cs`, `TtsTab.cs`, and `tools/tts/evaluate.py`. This supersedes the previous standalone `QwenInstructions.json` and eliminates duplicated TTS constant definitions across C# and Python.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Keep the copies and tie them with a test that compares C# and Python | A change still takes two edits, and the test needs a way to run both languages. |
| Generate one language's code from the other | A build step for two small tables; a generated file in the repo that nobody should edit. |
| The server owns the tables and the client asks it | The server would need an endpoint and a running process to answer what the client needs for a label; the client could not work without it. |

## Consequences
* Good: a change to a table is one edit; no test has to compare two copies.
* Good: the tools get the client's wording by construction, so the benchmark and the app speak the same instructions.
* Bad: the data has to fit `JsonUtility` (arrays of objects, no dictionaries), so Python builds its dictionaries on loading.
* Bad: the tools depend on the Unity project's folder layout (`Assets/Resources`).

## When to revisit
* A third table is shared, or a table needs more structure than `JsonUtility` reads.
