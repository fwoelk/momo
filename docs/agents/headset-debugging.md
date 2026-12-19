# Debugging the headset app

For when the app is installed (`headset-deploy.md`) and something on the headset is wrong: no connection over Wi-Fi, a black room instead of passthrough, the microphone, or speech that becomes no text. The log level and the audio recording are set in `xrclaw.json` ([headset-deploy.md](headset-deploy.md), "Settings file"); `adb` is `tools/adb.sh`.

## Checking the Wi-Fi (#127, #406)

`tools/check-wifi.sh [--host <ip>]` tests whether the headset reaches the XR Claw Server over HTTPS on the Wi-Fi network both are on (ADR 0032). It is read-only: it changes neither the VPN, the routes, the firewall, the XR Claw Server nor the headset; fix commands are only printed. It needs the headset on adb (USB cable, or several devices: `ANDROID_SERIAL`).

1. **adb:** exactly one headset.
2. **Same Wi-Fi:** the headset's `wlan0` and the laptop's Wi-Fi interface are in the same IPv4 subnet (both are printed when not; the SSID only when both sides can read it, macOS often hides it). Checks 1 and 2 stop the script.
3. **Ping** from the headset to the laptop.
4. **Local CA:** checks that `${XRCLAW_TLS_DIR:-$HOME/.xrclaw/tls}/caddy/pki/authorities/local/root.crt` exists on the laptop and `xrclaw-ca.crt` exists in the app's data folder on the headset.
5. **Headset TCP reachability:** checks `nc -w 4 -q 1 <ip> <XRCLAW_HTTPS_PORT> </dev/null` from the headset (default `18443`; Quest's Toybox `nc` rejects `-z` and `-q 0`).
6. **HTTPS + TLS trust + Bearer auth:** verifies with `curl --cacert` from the laptop that Caddy's certificate chains to the local CA, `/openclaw/v1/models` answers `200`, `/whisper/`, `/voice/`, and `/tts/` answer non-`401` with the Bearer token, and unauthenticated `/whisper/` is rejected (`401`).

The XR Claw Server address is the Wi-Fi interface's; `--host` overrides it (`XRCLAW_HTTPS_PORT` overrides `18443`). One line per check, exit code 1 if any failed. *Connection refused* means Caddy is not running (start with `./start-xr-claw-services.sh --wifi`) or the Mac firewall blocks `caddy`. A *timeout* means the network may isolate its clients, or, when `route -n get <headset ip>` leaves through a `utun`, that the VPN hides the headset's subnet: turn it off, or `sudo route add -net <subnet> -interface en0` (the script never runs it).

`tools/test/check-wifi-test.sh` runs the script against a fake adb, fake curl, and fake network commands.

## Passthrough (#114)

The headset app shows Momo and the windows over the real room (Quest 3S, mixed reality). What it takes, all committed, none set by a script:

- **OpenXR, Android tab** (`Assets/XR/Settings/OpenXR Package Settings.asset`, package `com.unity.xr.meta-openxr`): the features *Meta Quest: Session* (`ARSessionFeature`) and *Meta Quest: Camera (Passthrough)* (`ARCameraFeature`) are on, and so is *OpenXR Composition Layers* (`OpenXRCompositionLayersFeature`): the passthrough is a composition layer, and without the feature the room stays black (Unity also switches on the package's *OpenXRLifeCycleFeature* as their dependency; leave it on, pause and resume go through it). The package's build step then adds `<uses-feature android:name="com.oculus.feature.PASSTHROUGH">` to the manifest; no manifest of ours is needed (checked in the APK of this build with `aapt2 dump badging`).
- **`XRScene`**: an `AR Session` object, an `ARCameraManager` on the rig's `Main Camera`, whose clear flags are *Solid Color* with background `(0, 0, 0, 0)` and whose post-processing is off. No `ARCameraBackground`: the probe of #80 worked without it, and URP's renderer needs no extra feature.
- **`Mobile_RPAsset` and `Mobile_Renderer`**: HDR off on the asset (`HeadsetBuild` sets it at every build), post-processing off on the renderer (its *Post-processing* data is empty), as Meta's graphics settings ask.
- **Editor and tests**: the Standalone tab still loads no provider, so under the XR Interaction Simulator there is no passthrough; the transparent background shows as black. The `xr` suite checks the scene, the camera and these settings.

To check it, deploy and put the headset on: the room must be visible behind Momo and the windows, not a black or grey background. System menu and back (pause and resume) must bring it back. In `adb logcat -s Unity:I`, look for errors from `ARSession` or the OpenXR feature at start. The APK's manifest shows with `aapt2 dump badging Builds/XRClaw-dev-<version>.apk | grep -i feature` (`com.oculus.feature.PASSTHROUGH`).

## Debugging the microphone (#130)

- `adb pull /sdcard/Android/data/de.hawkiel.xrclaw.dev/files/ <folder>` fetches the recordings.
- `tools/headset-logcat.sh` writes the filtered logcat to `tmp/headset-logs/` and starts again when adb drops; note the time of day of a failure and look it up there.
- `tools/headset-sleep-loop.sh [cycles] [sleep seconds...]` sends sleep and wake key events and marks every cycle in logcat (tag `SleepTest`). It reproduces a wake only while the headset is worn; unworn, the headset wakes into its lock screen.

## Utterances transcribed to nothing (#167)

When the app hears speech but the transcript is empty (`Pipeline: empty transcript, nothing is sent`), it keeps the audio itself, with no setting and no restart: `EmptyTranscriptKeeper` writes `empty-<date>-<time>-u<id>.wav` and a `.txt` (time, length, peak and when it happened, rms, exact-zero count and share, zero-crossing rate, transcript) into the data folder, the newest 20. The files hold the user's voice and stay on the device until pulled; delete them afterwards. At level `LOG`:
- `WhisperServerSTT` logs every request (`Whisper: <bytes> bytes (<samples> samples at <Hz> Hz) sent, HTTP <status>, <ms> ms, <n> characters`, with `, answer <raw JSON>` when the transcript is empty, blank or `[BLANK_AUDIO]`; a failed request logs `Whisper: request of <bytes> bytes (<samples> samples) failed after <ms> ms (<status>): <error>`).
- `Pipeline.Analyse` logs the voice-analysis-server result for the same utterance (`Pipeline: analysis of utterance <id> is in (pleasure <p>, arousal <a>, dominance <d>, best match <user> <score>)` or `no match`), even when the transcript was empty.
- `MicrophoneInput` logs the real rate of its clip when it opens (`Microphone: opened, clip 16000 Hz, ...`).

1. `adb logcat -s Unity:I` (or `tools/headset-logcat.sh`): compare the three log lines for that utterance:
   - `Whisper: ... <ms> ms, 0 characters, answer ...`: 15–40 ms means `whisper-server --vad` (Silero VAD) filtered out all speech segments (`Final speech segments after filtering: 0`) and skipped Whisper inference (~700–1100 ms).
   - `Empty transcripts: saved the utterance <id>, which was transcribed to nothing, as <path> (peak <val> at <t> s, rms <val>, zeros <pct>%, zero crossings <rate> /s)`: check the peak and when it happened, the share of exact zeros and the zero crossings (the `.txt` also has the zero count as `zeros <z>/<n>`). A peak at `0.00 s` with high `zeros %` (e.g. 75–85% as in #130) or low-frequency zero crossings (~150–350 /s) points to an upstream Quest mic/DSP transient rather than clean speech.
   - `Pipeline: analysis of utterance <id> is in (...)`: the voice analysis server (`:8090`) analyses the exact same `Utterance` independent of Whisper (`:8080`). If `best match <user> <score>` matches the speaker while Whisper returned 0 characters, the audio captured by `MicrophoneInput` was valid speech and the fault is in `whisper-server` or its transport; if `no match` (or a low score), the audio buffer itself was degraded upstream.
2. `adb pull /sdcard/Android/data/de.hawkiel.xrclaw.dev/files/ <folder>` and inspect/listen to `empty-*.wav` and `empty-*.txt`.
3. Replay it against the server, as the XR Claw client sends it: `curl -F file=@<empty-....wav> -F response_format=json http://127.0.0.1:8080/inference`. The same text as the XR Claw client got means the server (e.g. Silero `--vad` rejecting the audio) or the way to it is at fault; a good text when replaying the saved `.wav` means the request bytes in flight differed from the saved `.wav`.
4. To see the requests as the server gets them, run `python3 tools/whisper-proxy.py` on the laptop and `adb reverse tcp:8080 tcp:8081`; it saves each request (`req<N>.bin`), extracted WAV (`req<N>.wav`), header and answer in `tmp/whisper-captures/` and prints the WAV signal stats. Take it out with `tools/deploy-headset.sh --no-build --no-install`. Seen in #167: the proxy changed the outcome (see the issue), so compare a direct run with a proxied one.
