# Voice analysis server

Every utterance is also sent to a local voice analysis server (`tools/voice_analysis/voice_analysis_server.py`). It runs [audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim](https://huggingface.co/audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim) (license CC BY-NC-SA 4.0, non-commercial use only) for the emotion of the voice, and SpeechBrain's [ECAPA](https://huggingface.co/speechbrain/spkrec-ecapa-voxceleb) (Apache 2.0) for a voiceprint, to recognize users by their voice ([ADR 0010](../adr/0010-recognize-users-by-voice-and-leave-user-memory-to-the-agent.md)). Its endpoints are described at the top of `tools/voice_analysis/voice_analysis_server.py`.

`UserRecognition` decides from the matches of each utterance who the user is: surely a known user, perhaps one (the agent then asks), or an unknown voice, against the two thresholds Sure from and Unknown below (defaults 0.60 and 0.45, #206), which the Speaker tab of the settings window sets and `xrclaw.json` keeps (`"speaker": { "sureFrom": …, "unknownBelow": … }`). For an unknown voice the agent starts an introduction and settles who is speaking with its tool `report_user(name, consent)`: with consent the voiceprints of the user's utterances that pass the storing check are stored, without it the person is a guest and nothing is stored. The Speaker tab of the settings window shows who Momo thinks she talks to and what was recognized, makes the voice unknown by hand (Force unknown), deletes a stored user, and on the desktop introduces or discards the collected voiceprints (#34, #52, #91, #206). What is stored, and where, is in [users/privacy.md](../users/privacy.md).

Details: the summaries of `VoiceAnalysisServer`, `UserRecognition` and `SpeakerTab`. The classes of the chat window and the settings window: [developers/chat-windows.md](../developers/chat-windows.md).

## The utterance log

The XR Claw client sends a record per utterance to `POST /log`, and the server appends it as one line to `~/.xrclaw/utterances.jsonl` (`--utterance-log`; fields in the head of `tools/voice_analysis/voice_analysis_server.py`). Which utterances are logged, when the records of an unknown voice are sent or dropped, and the switch `"logUtterances"` in `xrclaw.json` (on by default) are described in `UtteranceLog` and `UtteranceLogRecord`; a user's deletion removes their records. A store record (`"kind": "store"`, #206) is written at every storing: the voiceprints added to the user and those the storing check rejected (`StoreLogRecord`); `log_spread.py` skips it. What is stored and how it is deleted: [users/privacy.md](../users/privacy.md).

How much the voiceprints of each user spread, with the cosine between the users:

```sh
uv run tools/voice_analysis/log_spread.py [--min-seconds 2]
uv run tools/voice_analysis/test_log_spread.py    # its test
```

## Installation

```sh
brew install uv
```

Python dependencies (PyTorch, transformers, SpeechBrain) and the models (~1.3 GB and ~80 MB, cached in `~/.cache/huggingface` and `~/.cache/xrclaw-ecapa`) are downloaded on the first start.

## Startup

```sh
uv run tools/voice_analysis/voice_analysis_server.py                # http://127.0.0.1:8090, uses the Apple GPU (MPS) if available
```

`--host 0.0.0.0` makes it reachable from a headset (and everyone else on the network).

## Test

```sh
curl --data-binary @TestAudio/jfk.wav http://127.0.0.1:8090/emotion
curl --data-binary @TestAudio/jfk.wav http://127.0.0.1:8090/analysis
```

The first response looks like `{"arousal": 0.62, "dominance": 0.64, "pleasure": -0.5}`; the second adds `"voiceprint"` and `"matches"`. Once a user has been stored from `jfk.wav`, it matches itself with a score of 1.

The user endpoints are tested without models and without SSH:

```sh
uv run tools/voice_analysis/test_voice_analysis_server.py
```

## Thresholds for recognizing users

The client decides from the scores of `matches` whether a voice is surely a user, perhaps a user, or unknown. Two scripts print the score distributions of same and different voices from which its two thresholds are chosen, for pairs of utterances and for utterances against a stored voiceprint of 10 s:

```sh
uv run tools/voice_analysis/measure_speaker.py ravdess 20    # real speakers: RAVDESS, download see the script
uv run tools/voice_analysis/measure_tts_voices.py            # the 9 preset voices of the TTS model; needs the voice analysis server
```

`measure_tts_voices.py` makes the voices of the TTS model stand in for different people. It speaks three sentences per voice in neutral and the eight emotions of Plutchik's model (worded as the client words them) and keeps them in `~/.cache/xrclaw-tts-voices`, where they can also be used to try out `/analysis` and `/users` by hand. They are synthetic voices of one model, so they complement RAVDESS and do not replace it.

## Renaming a user

If a name was misheard in the introduction and corrected later in the chat, only the agent knows the right one: the voiceprint is still stored under the old name, and every message tells the agent that name again. Rename the user by hand in both places, here with `Jain` as the misheard and `Jane` as the right name:

1. Stop Play mode and the voice analysis server (Ctrl-C). Both keep the names in memory, and the server would overwrite the file.
2. Rename the voiceprint in `~/.xrclaw/voiceprints.json`. Write the old name exactly as the Speaker tab lists it. If the right name already has a voiceprint, the two are merged.
   ```sh
   OLD=Jain NEW=Jane python3 - <<'EOF'
   import json, os
   path = os.path.expanduser("~/.xrclaw/voiceprints.json")
   users = json.load(open(path))
   old = users.pop(os.environ["OLD"])
   new = users.get(os.environ["NEW"], {"voiceprint": [0.0] * len(old["voiceprint"]), "count": 0})
   count = old["count"] + new["count"]
   users[os.environ["NEW"]] = {"voiceprint": [(a * old["count"] + b * new["count"]) / count
                                             for a, b in zip(old["voiceprint"], new["voiceprint"])], "count": count}
   json.dump(users, open(path, "w"), indent=1)
   EOF
   ```
3. Rename the user memory on the OpenClaw Server, over the tunnel of `./start-xr-claw-services.sh`. If the agent already wrote a file under the right name, the old one is appended to it; the name inside is replaced too. Both agents, `xrclaw` (demo) and `xrclaw-dev`, share the voiceprints but each has its own agent workspace (#303): run the command for each, with `openclaw-workspaces/xrclaw-dev` the second time; it stops harmlessly where there is no `$OLD.md`.
   ```sh
   OLD=Jain NEW=Jane
   ssh -S "${TMPDIR:-/tmp}/xrclaw-openclaw-tunnel.sock" "$OPENCLAW_GATEWAY_SSH" \
     "cd ~/openclaw-workspaces/xrclaw/memory/users && cat -- '$OLD.md' >> '$NEW.md' && rm -- '$OLD.md' && sed -i 's/$OLD/$NEW/g' '$NEW.md'"
   ```
4. Rename the user in the utterance log too, or `log_spread.py` counts them as two users (records where the cue was unsure of the user, `Jain?`, are renamed too; the old name in other spellings stays as it is):
   ```sh
   OLD=Jain NEW=Jane python3 - <<'EOF'
   import json, os
   path = os.path.expanduser("~/.xrclaw/utterances.jsonl")
   records = [json.loads(line) for line in open(path)]
   for r in records:
       if r["speaker"].rstrip("?") == os.environ["OLD"]:
           r["speaker"] = os.environ["NEW"] + r["speaker"][len(os.environ["OLD"]):]
   open(path, "w").write("".join(json.dumps(r) + "\n" for r in records))
   EOF
   ```
5. Start the voice analysis server and Play mode again. The Speaker tab lists the user under the right name.

The old name stays where deleting a user leaves it too: in the agent session, the daily notes and `MEMORY.md`.
