# Voice analysis server

Every utterance also goes to `tools/voice_analysis/voice_analysis_server.py` (port 8090), which returns two things:

| Output | Model | Licence |
| --- | --- | --- |
| the voice's emotion (PAD) | [audeering wav2vec2 emotion](https://huggingface.co/audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim) | CC BY-NC-SA 4.0, **non-commercial** |
| a voiceprint, matched against stored users | SpeechBrain [ECAPA](https://huggingface.co/speechbrain/spkrec-ecapa-voxceleb) | Apache 2.0 |

Its endpoints are listed at the top of the script. What is stored and how to delete it: [Privacy](../users/privacy.md).

## Install and run

```sh
brew install uv
uv run tools/voice_analysis/voice_analysis_server.py    # http://127.0.0.1:8090, Apple GPU (MPS) if available
```

The first start downloads PyTorch, transformers, SpeechBrain and the models (~1.3 GB and ~80 MB, to `~/.cache/huggingface` and `~/.cache/xrclaw-ecapa`). `./start-xr-claw-services.sh` runs it for you. It listens on `127.0.0.1` only; in Wi-Fi mode Caddy serves it as `/voice` ([Operations](README.md#cable-mode-and-wi-fi-mode)).

## Test

```sh
curl --data-binary @TestAudio/jfk.wav http://127.0.0.1:8090/emotion    # {"arousal": 0.62, "dominance": 0.64, "pleasure": -0.5}
curl --data-binary @TestAudio/jfk.wav http://127.0.0.1:8090/analysis   # adds "voiceprint" and "matches"
uv run tools/voice_analysis/test_voice_analysis_server.py              # user endpoints, without models or SSH
```

A user stored from `jfk.wav` matches it with score 1.

## Recognizing users

```mermaid
flowchart LR
    U[utterance] --> S{best match score}
    S -- at least Sure from --> K[known user]
    S -- between --> P[perhaps, Momo asks]
    S -- below Unknown below --> N[unknown voice, introduction]
    N -- consent --> St[voiceprints stored]
    N -- no consent --> G[guest, nothing stored]
```

`UserRecognition` compares the scores with two thresholds, **Sure from** 0.60 and **Unknown below** 0.45 by default, set on the Speaker tab (which also has **Force unknown**, to make the current voice unknown by hand) and kept in `xrclaw.json` as `"speaker": { "sureFrom": …, "unknownBelow": … }`. The agent ends an introduction with `report_user(name, consent)`; only utterances that pass the storing check add to the voiceprint. Details: `VoiceAnalysisServer`, `UserRecognition`, `SpeakerTab`.

To choose thresholds, print the score distributions of same and different voices, for utterance pairs and against a stored 10 s voiceprint:

```sh
uv run tools/voice_analysis/measure_speaker.py ravdess 20    # real speakers (RAVDESS; download: see the script)
uv run tools/voice_analysis/measure_tts_voices.py            # the TTS model's 9 preset voices; needs the server running
```

`measure_tts_voices.py` speaks three sentences per voice, neutral and in Plutchik's eight emotions, and keeps them in `~/.cache/xrclaw-tts-voices` for trying `/analysis` and `/users` by hand. Synthetic voices of one model complement RAVDESS; they do not replace it.

## Utterance log

The client posts one record per logged utterance to `POST /log`; the server appends it to `~/.xrclaw/utterances.jsonl` (`--utterance-log`, fields at the top of the script). Which utterances are logged: `UtteranceLog`, `UtteranceLogRecord`. Each storing also writes a `"kind": "store"` record with the voiceprints added and rejected (`StoreLogRecord`); `log_spread.py` skips it.

How far each user's voiceprints spread, and the cosine between users:

```sh
uv run tools/voice_analysis/log_spread.py [--min-seconds 2]
uv run tools/voice_analysis/test_log_spread.py
```

## Renaming a user

For an installation, first `export XRCLAW_DATA_DIR="/Library/Application Support/XRClaw/data"`. A name misheard in the introduction and corrected later in the chat is fixed only for the agent: the voiceprint keeps the old name, and every cue repeats it. Rename it by hand, here `Jain` to `Jane`:

1. Stop Play mode and the voice analysis server (`Ctrl+C`); both hold the names in memory, and the server would overwrite the file.
2. Rename the voiceprint. Use the old name exactly as the Speaker tab shows it; an existing voiceprint of the new name is merged.
   ```sh
   OLD=Jain NEW=Jane python3 - <<'EOF'
   import json, os
   path = os.path.join(os.environ.get("XRCLAW_DATA_DIR", os.path.expanduser("~/.xrclaw")), "voiceprints.json")
   users = json.load(open(path))
   old = users.pop(os.environ["OLD"])
   new = users.get(os.environ["NEW"], {"voiceprint": [0.0] * len(old["voiceprint"]), "count": 0})
   count = old["count"] + new["count"]
   users[os.environ["NEW"]] = {"voiceprint": [(a * old["count"] + b * new["count"]) / count
                                             for a, b in zip(old["voiceprint"], new["voiceprint"])], "count": count}
   json.dump(users, open(path, "w"), indent=1)
   EOF
   ```
3. Rename the user memory on the OpenClaw Server, through the running tunnel. It appends to an existing file of the new name and replaces the name inside. Run it for `xrclaw`, then again with `openclaw-workspaces/xrclaw-dev`; it stops harmlessly where there is no `$OLD.md`.
   ```sh
   OLD=Jain NEW=Jane
   ssh -S "${TMPDIR:-/tmp}/xrclaw-openclaw-tunnel.sock" "ssh://$OPENCLAW_SSH" \
     "cd ~/openclaw-workspaces/xrclaw/memory/users && cat -- '$OLD.md' >> '$NEW.md' && rm -- '$OLD.md' && sed -i 's/$OLD/$NEW/g' '$NEW.md'"
   ```
4. Rename the user in the utterance log, or `log_spread.py` counts two users (unsure records, `Jain?`, are renamed too; other spellings stay):
   ```sh
   OLD=Jain NEW=Jane python3 - <<'EOF'
   import json, os
   path = os.path.join(os.environ.get("XRCLAW_DATA_DIR", os.path.expanduser("~/.xrclaw")), "utterances.jsonl")
   records = [json.loads(line) for line in open(path)]
   for r in records:
       if r["speaker"].rstrip("?") == os.environ["OLD"]:
           r["speaker"] = os.environ["NEW"] + r["speaker"][len(os.environ["OLD"]):]
   open(path, "w").write("".join(json.dumps(r) + "\n" for r in records))
   EOF
   ```
5. Start the server and Play mode again; the Speaker tab shows the new name.

The old name stays in the agent session, the daily notes and `MEMORY.md`, as after a deletion.
