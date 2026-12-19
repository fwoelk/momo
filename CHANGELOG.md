# Changelog

All notable changes to XR Claw. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions are git tags (`v0.2.0`), and the headset build shows `git describe` as its version (#122).

## [Unreleased]

### Added
- The XR Claw Installer (#149, ADR 0033): the release carries `XRClaw-<version>.dmg`. Drag `XR Claw.app` to Applications, allow it once, and a Terminal window sets up everything: the OpenClaw Server in the VM `openclaw`, the XR Claw Server, autostart and, if you wish, the XR Claw client on the headset. Opening a later version upgrades; the VM, Momo's memory, the token and your voiceprints are kept. `./uninstall-xr-claw-server.sh` in the install folder asks per group what to remove.
- `./xr-claw-autostart.sh enable --keep` keeps cable mode and the voiceprints file of the installed job (#412).
- The XR Claw Tray switches between cable mode and Wi-Fi mode (#456): **Switch to Cable Mode…** / **Switch to Wi-Fi Mode…** in the tray menu, below Headset, active while the headset is plugged in. The XR Claw Server and the XR Claw clients on the headset switch together (your settings in them stay), and a failure leaves both in the old mode; `tools/switch-mode.sh wifi|cable` does the same by hand. In cable mode each plug-in of the headset maps its ports again. `./xr-claw-autostart.sh enable` takes `--wifi` after `--keep`.
- `install-xr-claw-headset.sh --wait` shows the next missing step (connect, developer mode, allow USB debugging) and goes on by itself (#412).

### Changed
- The headset's service recovery window appears 0.9 m in front of you at eye level once the head is tracked, lists each missing service with its own hint at the status window's text size, can be moved by its handle, returns in front after a recentre, and comes back when a service stops later (#408).
- **Action needed:** releases no longer carry the XR Claw Server package `xr-claw-server-<version>.tar.gz`: use the DMG (#412). The OpenClaw Server package stays.
- `install.sh` of the OpenClaw Server asks for the model again when the agents never answered with the new config (#412).
- **Action needed:** the SSH target of the OpenClaw Server has one setting, `OPENCLAW_SSH=user@host[:port]` (#395). Rename the variable `OPENCLAW_GATEWAY_SSH` to `OPENCLAW_SSH` and the file `UserSettings/OpenClawGatewaySsh.txt` to `UserSettings/OpenClawSsh.txt`, and replace `GW_USER`, `GW_HOST` and `GW_PORT` in `~/.zshrc` by `export OPENCLAW_SSH=user@host:port`. The old names are no longer read. With autostart on, run `./xr-claw-autostart.sh enable` again. `OPENCLAW_GATEWAY_TOKEN` keeps its name.

### Fixed
- The XR Claw Installer's DMG always opens with its background, which shows how to allow the installer (#475); in v0.6.0-beta1 it was missing.
- macOS no longer asks each new account to allow "Python" to find devices on local networks (#458): the voice analysis server and the TTS server looked up the name of their own address at start.
- The speed of the voice no longer drops to 0.5× by itself (#420): opening the Settings window could set it. A 0.5× that is already saved stays; press Reset in the TTS tab.

## [0.5.1] - 2026-12-16

### Fixed
- `tools/install-xr-claw-headset.sh` no longer starts the app: started while nobody wears the headset, the headset set the app's audio permission (`PLAY_AUDIO`) to `ignore` and Momo was silent. Open the app in the headset under Library > Unknown Sources.

## [0.5.0] - 2026-12-15

### Fixed
- Autostart in Wi-Fi mode (#392): the headset could not reach servers that run in the background when the macOS firewall had no rule for them, since nobody answers its question there. `./xr-claw-autostart.sh enable` now adds the rules for `whisper-server` and uv's Python (asks for the `sudo` password), and `status` names a missing one. Run `enable` again after an upgrade.

### Added
- The XR Claw Server supervises its services (#393): a server that exits or stops answering is restarted on its own, a dropped tunnel is opened again, a silent OpenClaw Server has its `openclaw-gateway` restarted, and a local Multipass VM `openclaw` is restarted when SSH does not answer either.
- The XR Claw Server can start at login (#392): `./xr-claw-autostart.sh enable` installs a LaunchAgent that starts the server in Wi-Fi mode (`--cable` for loopback only), and restarts it when it fails. `disable`, `start`, `stop` and `status` control it.
- The OpenClaw Server package sets up the model and a nightly job (#390, ADR 0030): for an Anthropic- or OpenAI-compatible endpoint `install.sh` enters what the endpoint reports of the model (thinking, images, context window, output limit) in the config, `XRCLAW_THINKING` sets the thinking level, `XRCLAW_MODEL_FALLBACKS` the fallback models, and each agent gets the cron job `<agent>-session-nightly-compact` at 03:00 (`XRCLAW_CRON_TZ` sets the timezone).
- A package for the XR Claw Server, `dist/xr-claw-server-<version>.tar.gz` (#324): unpack it, run `./install-xr-claw-server.sh` once (tools, models, SSH target and token), then `./start-xr-claw-services.sh`; no clone of the repository needed. `./uninstall-xr-claw-server.sh` removes it again, asking per group.
- `tools/install-xr-claw-headset.sh`, a single file on the release page (#324): installs the release APK on a headset over USB for Wi-Fi mode, with the `adb` of a Unity installation or the one on the `PATH`, the token fetched from the OpenClaw Server (`GW_USER`, `GW_HOST`, `GW_PORT`) and the Mac's Wi-Fi address; no clone and no Unity needed. `tools/uninstall-xr-claw-headset.sh` removes the release apps again.
- Momo can start and end a language lesson (#350, ADR 0028): the new tool `report_lesson` carries the lesson's language and the user's CEFR level (#351), and while a lesson runs every cue has a `lesson` field. The `lesson` agent skill (`agent/skills/`) comes with `tools/deploy-agent.sh`: placement as a conversation, a conversation task with recasts, recall of the new words, a recap at the end and the lesson record in the user's memory (#354), and nods, shakes and joy as feedback (#356). It teaches English, French, German, Chinese and Japanese from B1 up, one user at a time. After updating, install the plugin again, add `report_lesson` to the agent's tool allow-lists and `lesson` to its skills, and run `tools/deploy-agent.sh`.
- During a lesson the conversation language is the lesson's: speech recognition and the voice switch to it when it starts, also under Auto, and back to the earlier choice when it ends (#353). The chat window says each change. A restart in the middle of a lesson keeps the earlier choice in the settings files.
- Waiting snippets follow the conversation language (#352): the French ones are recorded in Momo's voice (`Assets/Audio/WaitingSnippets/Fr_*`), and a language without recordings plays the existing snippets. After updating, the `AgentVoice` component needs the new `languageSnippets` field, one entry per language with its clips; `VisibleVirtualEmbodiment` already has the French ones, but a scene or prefab that has its own `AgentVoice` has none until you fill it in.
- Momo makes gestures (#7): with the new tool `gesture(name)` she nods, shakes her head or doubts (a slight tilt), a one-off movement on top of her posture. The Affect tab has a Gesture card with a button for each gesture. The motions are in `Resources/Gestures.json`, the literature in `docs/research/head-gestures.md`. After updating, install the plugin again (`openclaw-plugin/README.md`) and add `gesture` to the agent's tool allow-lists.
- Publishing to GitHub (#314, ADR 0029): `tools/publish-github.sh` commits snapshots of `main` to GitHub, one way and without history (`docs/agents/publish-github.md`). The code is under Apache-2.0 (`LICENSE`, `NOTICE`), the persona text, the waiting snippets and the Smiley faces under CC BY 4.0 (`LICENSE-CONTENT.md`); `THIRD_PARTY_NOTICES.md`, `CONTRIBUTING.md` and `CITATION.cff` come with them.
- On the headset, Momo and the workspace items are back in their places in the room after a restart or a sleep of the headset, the items also with their size and pin (#289). Recentring brings Momo and the unpinned items to you, and pinned items stay where they are in the room.

### Changed
- The OpenClaw Server's SSH target is no longer in the repository: set `OPENCLAW_GATEWAY_SSH` or write `UserSettings/OpenClawGatewaySsh.txt` (#314). `start-xr-claw-services.sh`, `tools/deploy-agent.sh` and `tools/openclaw-server.sh` stop without one; the voice analysis server starts, but deleting a user's memory fails. The OpenClaw Server's home directory is `/home/<ssh user>`.
- `xrwebview` and `openwebview` come from `github.com/fwoelk/XRWebview` (#314). The paper PDFs and the Warriner norm table are replaced by `docs/paper/README.md` with the DOIs.
- Unpinned workspace items follow Momo's status window instead of your head (#222).
- The file name of every headset APK carries the full version, as in the title bar and the library tile (#309): `Builds/XRClaw-<version>.apk` for a release, `Builds/XRClaw-dev-<version>.apk` for a dev build. `tools/deploy-headset.sh --no-build` installs the newest dev APK.
- Names follow the glossary (#383): the machine that runs OpenClaw is the **OpenClaw Server**, speech-to-text, voice analysis, TTS and the tunnel started by `start-xr-claw-services.sh` the **XR Claw Server**. Renamed: `openclaw-server-package/` (was `gateway-package/`), `dist/xr-claw-openclaw-server-<version>.tar.gz`, `start-xr-claw-services.sh` (was `start-services.sh`), `tools/build-openclaw-server-package.sh`, `tools/openclaw-server-ssh.sh`, `tools/openclaw-server.sh` (was `tools/gateway.sh`), `tools/openclaw-ws-spy.mjs`, `docs/operations/openclaw-server.md` and `docs/agents/openclaw-server.md`; script and app messages say OpenClaw Server and XR Claw Server. The settings keep their names (`OPENCLAW_GATEWAY_TOKEN`, `OPENCLAW_GATEWAY_SSH`, `UserSettings/OpenClawGatewaySsh.txt`, `serviceHost`), so existing setups keep working.

## [0.4.0] - 2026-12-03

### Added
- Momo's emotional reaction (#244, ADR 0022): an affect engine with a temperament, a mood and a current emotion drives the face (#250). It leans towards the emotion in the user's voice (#246), takes the emotions the agent reports with `report_emotion` (#247), and tells the agent Momo's mood in the cue line (#248). It can be switched off (#245).
- Momo says how she feels (#249), and the cue line carries the emotion in the user's voice (#45).
- Affect tab in the settings window: temperament, half-lives, artificial impulses, Reset, simulation speed and Pause, a trajectory chart and a PAD cube with predictions (#252, #259).
- Affect log: every session is written as a JSONL file (#255), and the affect log window shows it (#256).
- Website workspace items (#214): `https` pages and the agent's own `.html` files open in a window, in the Headset Browser by default (#251, ADR 0023). The Remote Browser is opt-in: `./start-services.sh --remote-browser` (#215).
- Momo offers an overview of what she can do after an introduction (#286).
- The agent is told how its replies were spoken, for example when one was cut off (#140).
- Utterance log (#236): the voiceprint, match scores, speaker and words of known speakers' utterances are kept in `~/.xrclaw/utterances.jsonl` on the laptop. It is on by default; `"logUtterances": false` in `xrclaw.json` turns it off. Nothing of an unknown voice is written before the person consents, and deleting a user deletes their entries ([privacy](docs/users/privacy.md)).
- Microphone controls in the VAD tab for a Quest microphone that hangs (#237).
- Demo and development versions side by side (#201, #202, #203, ADR 0026): the gateway hosts two agents with their own workspaces, `openclaw/xrclaw` for the demo version and `openclaw/xrclaw-dev` for the development version. A release build talks to `xrclaw` and a dev build or patch to `xrclaw-dev`. In the Editor, `"environment": "dev" | "demo"` in `UserSettings/xrclaw.json` or the dropdown on `OpenClawClient` picks the agent; it is Dev by default.
- `./start-services.sh --voiceprints <path>` gives the voice analysis server another voiceprints file (#203).
- `tools/gateway.sh check-agents` names the keys where the two agents' gateway entries differ; `tools/deploy-agent.sh` warns about them.

### Changed
- All windows and the framing of workspace items are UI Toolkit panels; the old window code is gone (#274–#284, ADR 0024).
- Hints show after the pointer has been on a control for 1 s instead of at once, sooner when moving on from another hint, and not while the control is used (#270).
- `tools/deploy-agent.sh` takes the agent: `tools/deploy-agent.sh openclaw/xrclaw-dev` deploys the working tree, and `tools/deploy-agent.sh --tag <git-tag> openclaw/xrclaw` deploys a release tag. The demo agent takes only a tag. `--plugin` also deploys the shared gateway plugin to the dev agent (#201).
- Headset app package ids (#229): dev builds install as `de.hawkiel.xrclaw.dev` into `Builds/XRClaw-dev.apk`, release builds as `de.hawkiel.xrclaw.v<major>_<minor>_<patch>` into `Builds/XRClaw-v<major>.<minor>.<patch>.apk`, so a release stays next to a dev build. `tools/deploy-headset.sh` reads the id from the APK with `aapt2`, defaults to the dev id, builds dev by default, and takes `--release` and `--package <id>`. The id is kept in `HeadsetBuild.cs` only.
- The documentation takes its figures and the names of the pipeline's stages and components from the paper (#299).
- The voice analysis server and the TTS server need torch and torchaudio 2.9 or newer (#272) and answer `GET /` as a health check.

### Fixed
- Windows that cross each other are each in front on their own side (#231).
- Deleting or renaming a user changes their user memory in both agent workspaces (#303).
- `start-services.sh` refuses to open a second gateway tunnel on the same control socket.

## [0.3.0] - 2026-11-20

### Added
- Workspace items: windows next to the user with a title bar (size cycling, pin, close) and a grab handle, spawned with the right controller's secondary button (#208, #209, #210, #211).
- Shared workspace between Momo and the app: a gateway plugin with a workspace manifest, tools and HTTP routes (#218), sync over WebSocket signals and HTTP (#219), a workspace summary and utterance-time `pointing_at` and `looking_at` cues (#220), agent workspace instructions (#221), and live sync on agent item tool completions (#217, ADR 0021).
- Attention dwell guard for the gaze cues (#224) and an auto-hiding scrollbar (#225).
- VAD tab in the settings window: level meter, timeline, numbers and the last utterances with replay; the mic button's level bar follows the detector (#196).
- TTS tab in the settings window: voice character and identity controls, acoustics and live per-request dispatch to the TTS server (#156, #181–#185).
- The voice follows the emotion category through a style instruction to the TTS server (#157).
- The app checks the microphone permission at startup and halts when it is missing (#195, #165).
- Utterances transcribed to nothing are kept and logged with their Whisper requests; a grey note follows an empty transcript (#167, #196).
- `tools/headset-screenshot.sh` for merge request screenshots (#212).

### Changed
- Unity 6000.6.9f1 and Unity Pipeline 1.0.0 (#186).
- All text renders with TextMesh Pro SDF at render scale 1.5; the Inter font assets are made at runtime (#212).
- Windows render at full resolution with 4x MSAA and mipmapped UI textures (#193).
- The microphone mute button works while Momo is speaking (#159).
- `VoiceServer` is now `VoiceAnalysisServer`, and `POST /voice` is now `POST /analysis` (#158).
- Documentation is split by audience: `docs/users/`, `docs/developers/` and `docs/operations/`, with `docs/README.md` as the index and `README.md` as the landing page (#145). The four `docs/*-architecture.md` files moved to `docs/developers/{architecture,pipeline,chat-windows,tts}.md`, `context/emotions.md` to `docs/research/emotions.md` (images in `docs/research/img/`), `research_notes/Alternatives to WASABI emotion model/` to `docs/research/wasabi-alternatives/`, and the ADR index to `docs/adr/README.md`. `tools/check-docs.sh` now fails a commit that leaves a relative link unresolved.

### Removed
- Unused code, Unity files, TTS settings code and tests that could not fail (#173).

### Fixed
- Duplicate speech when empty deltas shrank the streamed reply, and the holding remark lost across a tool continuation (#171).
- Runaway TTS synthesis that spoke for minutes: dashes are spoken as commas, generation is limited by the text length (#198).
- Division by zero when the microphone clip has no samples (#56).
- Simulated controllers stopping when the Editor loses focus, and the 6000.6 project validation and compiler warnings (#186).
- Double spawning of workspace items from the B button (#208).
- Sandboxed `workspaceDir` resolution in the gateway plugin (#221). is split by audience: `docs/users/`, `docs/developers/` and `docs/operations/`, with `docs/README.md` as the index and `README.md` as the landing page (#145). The four `docs/*-architecture.md` files moved to `docs/developers/{architecture,pipeline,chat-windows,tts}.md`, `context/emotions.md` to `docs/research/emotions.md` (images in `docs/research/img/`), `research_notes/Alternatives to WASABI emotion model/` to `docs/research/wasabi-alternatives/`, and the ADR index to `docs/adr/README.md`. `tools/check-docs.sh` now fails a commit that leaves a relative link unresolved.

## [0.2.0] - 2026-11-09

### Added
- Wi-Fi mode: the headset reaches the laptop's services over the network instead of the USB cable. `./start-services.sh --wifi` binds the services to all interfaces and checks tokens (#115, ADR 0017), `tools/deploy-headset.sh --wifi <laptop-ip>` deploys for it (#117), the app reads the laptop address from `serviceHost` in `xrclaw.json` (#116), and `tools/check-wifi.sh` tests the path from the headset (#127). Decision: #109.
- The app version shows in the status window title and in the headset library, next to the app name (#135).
- The Model dropdown offers the models the gateway lists, and shows model and thinking changes made by another client (#110).
- Sequential turns toggle and a "Play waiting snippets" dropdown in the settings window (#136).
- Category-steered TTS: Qwen3-TTS 1.7B with temperature and seed steering, a prebuffer so Bluetooth output reads no silence into speech, and an evaluation suite (#132, #36).
- Faster headset iteration: development builds, incremental patch builds from the Editor menu or `--patch`, `--fastdeploy`, `--skip` and build timings (#129); `--build-only` and `--reinstall` for the deploy script (#135, #164).

### Changed
- The conversation runs as parallel stages joined by queues, with a status window for the pipeline; the pipeline logs every event, and failures at level ERROR (#136).
- Status icons follow the turn: stage names as status texts, grey at the end of a turn, failures stay until the next one (#124).
- All windows in a light, rounded look with dropdowns and section cards (#134); title bar and handle in Meta's look (#125).
- `interruptByVoice` is now `muteWhileSpeaking`, inverted and off by default (#136).
- The TTS and voice servers have unique file names; `tools/voice` is now `tools/voice_analysis` (#162), and the TTS server owns the emotion table and wording (#161).
- Prefabs live in `Assets/Prefabs` (#107).

### Removed
- The close confirmation dialog (#143).
- The serialized `llmModel` override of `OpenClawClient` (#110).

### Fixed
- Live TTS synthesis and emotion detection in `evaluate.py` (#132).
- The shortened end of every sentence from TTS time stretching (#132).
- Large uploads to the services got `401` before the request was read (#115).
- Tooling and build hygiene: merge driver in worktrees, build settings cleanup, shell checks, stoppable services (#153, #164).

## [0.1.0] - 2026-11-03

First release: launcher icon and app name "XR Claw" (#123), versioning from `git describe` (#122), and a downloadable Android APK for the Meta Quest 3S.

[0.5.1]: https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/compare/v0.5.0...v0.5.1
[0.5.0]: https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/compare/v0.4.0...v0.5.0
[0.4.0]: https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/compare/v0.3.0...v0.4.0
[0.3.0]: https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/compare/v0.2.0...v0.3.0
[0.2.0]: https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/compare/v0.1.0...v0.2.0
[0.1.0]: https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/releases/v0.1.0
