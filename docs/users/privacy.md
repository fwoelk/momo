# Privacy

XR Claw is a research demo, not a product with a privacy policy. This page lists what it records, where, and how to remove it.

```mermaid
flowchart LR
    Mic[Headset microphone] -- each utterance --> Srv[XR Claw Server on the Mac]
    Srv --> W[whisper, words]
    Srv --> V[voice analysis, emotion and voiceprint]
    V --- VP[(voiceprints.json)]
    V --- UL[(utterances.jsonl)]
    Client[XR Claw client] --- AL[(affect log)]
    Client -- words and cues --> OC[OpenClaw Server]
    OC --- Mem[(session and memory files)]
    OC -- prompts --> LLM[LLM provider]
    OC -- search terms --> Web[web search]
```

## What is stored

| Data | Where | Contains | Off | Delete |
| --- | --- | --- | --- | --- |
| **Voiceprints** (biometric) | `voiceprints.json` on the Mac¹ | one voiceprint per user who consented | refuse consent: you stay a guest | Speaker tab, or stop the voice analysis server and delete the file |
| **Utterance log** | `utterances.jsonl` on the Mac¹ | per utterance of a known user: voiceprint, match scores, who it was taken for, **the words** | `"logUtterances": false` in `xrclaw.json` | Speaker tab (that user), or delete the file; no expiry |
| **Affect log** | `affect-<UTC time>.jsonl` in the app's data folder (`Application.persistentDataPath`) | one line per affect event (startup state, voice resonance, `report_emotion`, impulses, resets, Emotional reaction toggles, Affect tab changes); for voice and `report_emotion` events the speaker (name, `"guest"` or `"unknown"`) and **the transcript** | `"logAffect": false` in `xrclaw.json` | newest 50 runs kept; Speaker tab marks that user `"deleted"` and removes their transcripts; the events and Momo's states stay |
| **Momo's memory** | OpenClaw Server: agent session, `memory/YYYY-MM-DD.md`, `MEMORY.md`, `memory/users/<name>.md` | everything said, shared by all users across restarts | — | user memory: Speaker tab; the rest: by hand on the OpenClaw Server |

¹ In `/Library/Application Support/XRClaw/data/` for an installation, in `~/.xrclaw/` when the servers run from a clone.

None of the files on the Mac or headset are sent anywhere. Both logs are on by default, for research on speaker recognition and the affect engine; Momo mentions the utterance log in every introduction.

## Rules that protect you

- **No consent, no record.** Utterances of an unknown voice stay in the client's memory until the introduction ends: logged under your name with consent, dropped without it or when the client closes. Guests and utterances without words are never logged.
- **Deleting a user** in the Speaker tab (`DELETE /users/<name>`) removes, in this order, their user memory in both agent workspaces (`xrclaw`, `xrclaw-dev`) over SSH, then their voiceprint and logged utterances (names match ignoring case). If SSH fails, the voiceprint and logged utterances stay and the error is shown; if it fails in one workspace only, the other's memory is already gone; delete again to finish. If that user is speaking, the voice becomes unknown at once.
- **Deleting does not reach the agent's notes.** The agent is not told; what the person said stays in the session, the daily notes and `MEMORY.md`.
- **Your voice's emotion** is not shown in the chat. It goes to the agent as a PAD point in the hidden cue line of each message, so it reaches the LLM provider, and the Affect tab shows it.

## Network

Each utterance goes to the XR Claw Server on the Mac, encrypted over HTTPS with the OpenClaw Server's token in Wi-Fi mode, or through the USB cable in cable mode: to whisper for the words, to the voice analysis server for emotion and voiceprint. Replies are spoken by the local TTS server.

What leaves the OpenClaw Server (prompts to the LLM provider, web search terms, the sandbox's network): [OpenClaw Server package](../../openclaw-server-package/README.md#what-leaves-the-openclaw-server). The token sits in `/Library/Application Support/XRClaw/config/OpenClawToken.txt` (in a clone: `UserSettings/OpenClawToken.txt`, not committed) and is copied to the app's data folder on the headset.

Only one developer tool sends text to a third party: `tools/tts/compare_tts.py` sends its test sentence to Google when a Gemini model is selected. The voice analysis endpoints are listed at the top of `tools/voice_analysis/voice_analysis_server.py`.
