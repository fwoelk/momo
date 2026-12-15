# Privacy

XR Claw is a demo system, not a product with a privacy policy. This page says exactly what it records, where, and how to remove it.

## Microphone and audio

The microphone is open the whole time the XR Claw client runs ([ADR 0009](../adr/0009-detect-utterances-with-voice-activity-detection-in-unity.md)). The status window's microphone button mutes it; with speakers, the XR Claw client can also ignore the microphone while Momo speaks.

Every utterance is cut out of the stream and sent over HTTP to the XR Claw Server:

* to **whisper** for transcription,
* to the **voice analysis server** for the emotion of the voice and a voiceprint.

In Wi-Fi mode the voice analysis server and the TTS server require the OpenClaw Server's token, but whisper-server is third-party and stays open to everyone on the network ([ADR 0017](../adr/0017-open-the-laptop-services-to-the-demo-network-in-wi-fi-mode.md)). Do not run Wi-Fi mode on a network you do not trust.

## Voiceprints

**The voiceprints are biometric data.** The voice analysis server keeps them in `~/.xrclaw/voiceprints.json` on the laptop, outside the repository, and they are never sent anywhere ([ADR 0010](../adr/0010-recognize-users-by-voice-and-leave-user-memory-to-the-agent.md)). They are only created when you consent during an introduction; without consent you stay a guest and nothing is stored.

Deleting a user in the Speaker tab (`DELETE /users/<name>`) removes both their user memory on the OpenClaw Server and their voiceprint:

1. Their user memory `memory/users/<name>.md` is deleted in the agent workspaces of both agents on the OpenClaw Server, `xrclaw` (demo) and `xrclaw-dev`, over the SSH tunnel. If SSH fails — because the tunnel is down, for example — the voiceprint stays and the error is shown. If it fails in one agent workspace only, the user memory in the other is already gone; deleting again finishes the job.
2. Then their voiceprint is deleted. Names match ignoring case.

If the deleted user is the current one, the voice becomes unknown at once, and the next utterance starts a new introduction. To delete all users, stop the voice analysis server and remove the file.

## The utterance log

To find out how well speaker recognition works (#206), XR Claw logs the utterances of known speakers: the voiceprint, the match scores, who it took the speaker to be, and **the words**. The voice analysis server appends them to `~/.xrclaw/utterances.jsonl` on the laptop, outside the repository; they are never sent anywhere. It is on by default and off with `"logUtterances": false` in `xrclaw.json`. The agent tells every new user about it in the introduction.

* Nothing of an unknown voice is written before the person consents in the introduction. The XR Claw client holds those utterances in memory; with consent they are logged under the person's name, without it they are dropped, and so they are if the XR Claw client is closed first. A guest is not logged. Utterances without words are not logged.
* Deleting a user in the Speaker tab deletes their logged utterances too, with the words.
* There is no expiry: remove the file to delete the whole log.

## The affect log

To analyse how Momo's affect engine behaves in a session (#255), the XR Claw client appends one JSONL line per discrete affect-engine event (startup state, voice resonance, Momo's `report_emotion`, artificial impulses, resets, Emotional reaction toggles, and Affect tab parameter changes) to `affect-<UTC time>.jsonl` in the app's data folder (`Application.persistentDataPath` on the headset). It is never sent over the network.

* For voice resonance and `report_emotion` events, the entry includes the speaker (known user name, `"guest"`, or `"unknown"`) and **the transcript**.
* It is on by default and off with `"logAffect": false` in `xrclaw.json`.
* The XR Claw client keeps the newest 50 run files and removes older ones automatically. Deleting a user in the Speaker tab rewrites the affect log files: the speaker of their events becomes `"deleted"` and their transcripts are removed; the events themselves and Momo's emotional states stay.

## What Momo remembers

Everything you say is sent to the OpenClaw agent on the OpenClaw Server and stays there in the agent session, in the daily notes `memory/YYYY-MM-DD.md` and in `MEMORY.md`. All users share one agent session, also across restarts, so Momo's memory of one conversation can carry into another person's. Deleting a user does not remove what they said: the agent is not told about the deletion and its notes stay.

The OpenClaw Server's token is read from `UserSettings/OpenClawToken.txt` (not committed) and copied into the app's data folder on the headset.

## What is not recorded

The emotion detected in your voice is shown only in the Affect tab. It is not shown in the chat and not sent to OpenClaw. The voice analysis endpoints and their data are described at the top of `tools/voice_analysis/voice_analysis_server.py`.

Momo's replies are synthesised locally by the TTS server. Only the developer tools that compare TTS models (`tools/tts/compare_tts.py`) send their test sentence to Google, and only when a Gemini model is selected there.
