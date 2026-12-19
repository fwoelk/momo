# XR Claw

XR Claw is the XR interface to the OpenClaw agent. This glossary covers how the project describes emotions, users, speech input and the agent's character.

## Language

**PAD point**:
An emotion as three numbers: pleasure, arousal and dominance, in this order, each from −1 to 1.
_Avoid_: VAD (that is voice activity detection), valence, emotion vector

**Pleasure**:
The first axis of a PAD point: how pleasant (1) or unpleasant (−1) the emotion is.
_Avoid_: Valence

**Arousal**:
The second axis of a PAD point: how activated (1) or calm (−1) the emotion is.
_Avoid_: Activation, energy

**Dominance**:
The third axis of a PAD point: how much in control (1) or controlled (−1) one feels.
_Avoid_: Control, power

**Neutral**:
The PAD point (0, 0, 0), and the emotion category that has it as its typical point in every emotion model.

**Emotion category**:
One of the named emotions of an emotion model, such as "anger" in Plutchik's or "relaxed" in Russell's.
_Avoid_: Emotion label, label, word, emotion (for a category), class

**Emotion model**:
A set of emotion categories from one author, with a place in PAD space for each: Plutchik or Russell. It names an emotion and brings the reference faces that show it; it does not change the emotion. Russell's model has no dominance: with it the dominance is 0.

**Typical point**:
The PAD point that stands for an emotion category in an emotion model.
_Avoid_: Anchor, cluster centre

**Reference face**:
A smiley face designed by hand for one direction from neutral, or for neutral itself; the face of any PAD point is a blend of reference faces. Each emotion model has its own reference faces, so the face of an emotion depends on its PAD point and on the emotion model.

**Corner face**:
A reference face of Plutchik's emotion model at a corner of the PAD cube, for a direction far from all of his emotion categories. It stands for a direction, not an emotion, and is named by its position, such as "corner +P −A −D".

**Posture**:
How the agent holds and moves itself apart from its face: where it floats, how it is tilted, its size, and its continuous motion. It shows the same emotion as the face, as a subtle undertone. The posture of any PAD point is a blend of reference postures.
_Avoid_: Pose, body language, gesture, facial expression

**Reference posture**:
The posture designed by hand together with a reference face, for the same direction from neutral. Each emotion model has its own reference postures, as it has its own reference faces.

**Facial expression**:
The face the smiley shows for the current emotion. Together with the posture it is the agent's lasting emotional signal: it moves ahead of the reply's first sentence, as soon as the agent reports its emotion, and does not wait for the voice.
_Avoid_: Expression (alone), gesture

**Head gesture**:
A one-off head movement of the agent, as opposed to the lasting facial expression and posture: a nod (agreement), a shake (disagreement) or a doubt (unsure). It belongs to the spoken reply: it is played when the voice of that reply starts, not when the agent calls for it. A new head gesture replaces one that is still playing.
_Avoid_: Gesture (alone: it also means hand gestures), animation, emote

**Virtual embodiment**:
What the user sees and hears of the agent in the scene: its face, its posture and its voice. All three show the same emotion.
_Avoid_: Avatar, embodiment (alone), smiley, sphere, body

**Intensity**:
How far a PAD point is from neutral. The further, the stronger the face.
_Avoid_: Strength, magnitude

**Style instruction**:
The sentence that tells the text-to-speech model how the voice sounds, such as "Slightly sad and quiet." It words the emotion category and the intensity of a reply.
_Avoid_: Instruct, prompt, instruction (alone)

**User**:
A person who talks with the agent through XR Claw: whoever wears a headset or sits at the laptop. Each headset has one user at a time, and everything its microphone hears counts as theirs; users change when the headset is passed on. Several users take part at once only in a group conversation, each with their own headset.
_Avoid_: Speaker (except in speaker recognition, where the speaker is the user an utterance is taken to come from, and in the cue field `speaker`), player, wearer, participant

**Group conversation**:
A conversation in which more than one headset is joined to the same agent session, worn by users in the same room who also talk to each other, not only to the agent. A person without a headset never makes a group. The agent answers only when it is addressed or has something worth adding, as a sensible person would, and otherwise stays silent.
_Avoid_: Mode, group mode, multi-user mode, party mode

**Agent session**:
The one conversation the agent keeps with all users, and what it remembers of it. It outlives the application.
_Avoid_: Chat, history, conversation

**Persona**:
The character the agent plays: its name, traits, likes and moods. It is a sociable companion first, and brief only when the user asks for something to be done. Its core is fixed by the project; the agent may only add to it what it learns about itself.
_Avoid_: Personality, soul, system prompt

**Conversation start**:
A moment at which the agent opens the conversation itself instead of only answering: the application starts, another user takes over, or the user speaks again after a long silence.
_Avoid_: Session start, greeting

**Lesson**:
A bounded part of the conversation, asked for by the user, in which the agent teaches the user a language they select, at their level. It teaches and does not assess what the user has learned; outside a lesson the agent is the companion of its persona.
_Avoid_: Teaching mode, tutoring session, course, student or learner (the person taught is the user)

**Conversation language**:
The language in which the user and the agent speak to each other at a given moment, for speech-to-text and the voice alike. During a lesson it is the language being taught.
_Avoid_: TTS language, locale, lang

**Auto**:
A choice of language, for speech-to-text or for the voice, that is not a language. For speech-to-text, Auto means Whisper detects the language the user speaks, utterance by utterance. For the voice, Auto means it follows the speech-to-text language.
_Avoid_: Automatic language, detect mode

**Waiting snippet**:
A short prerecorded sound in the agent's voice, such as "Hmm." or "Let me think.", that it makes right after a message while it works on the reply.
_Avoid_: Filler, thinking sound

**Holding remark**:
Something the agent says while it works on a reply, to tell the user why they are waiting, e.g. that it is checking something online. It is part of the reply: shown and spoken as soon as it has arrived, before the rest of the reply.
_Avoid_: Tool feedback, status message, filler

**Look**:
A single still picture of the real room that the agent takes through the headset camera when it decides it needs to see what the user sees. It shows only the real room, never the agent, the app's windows or workspace items, and there is none off the headset or in text mode.
_Avoid_: Camera feed, snapshot, screenshot (that is a picture of what the headset shows), photo, frame

**Camera**:
The setting, On or Off (default On), that lets the agent take looks. The agent is told the camera is on only on the headset, in voice mode, with this setting On; otherwise it is told the camera is off.
_Avoid_: Vision, camera access, camera mode

**Cue**:
Something XR Claw tells the agent besides what the user said, such as who is speaking or that a conversation starts. Nobody said it, and it is never shown or spoken.
_Avoid_: System instruction, system message, marker, prefix

**Signal**:
Something the agent tells XR Claw besides what it says, such as who the user turned out to be after an introduction, or what it is doing. It is never shown or spoken.
_Avoid_: System instruction, marker, status message

**Speech report**:
A cue that tells the agent how one of its earlier replies was spoken: in full, cut off by the user, or failed. It names what was spoken when the reply was not spoken in full. A reply that is followed by no speech report was not necessarily heard in full, e.g. because the app was shut down while it was spoken.
_Avoid_: Feedback, feedback cycle, TTS status

**Introduction**:
The part of a conversation in which the agent asks a voice it does not know for a name, and for consent to remember the voice, and tells them that it remembers what everybody says to it. With consent, the voice becomes a user with a voiceprint. When the introduction finishes, the agent offers a brief overview of what it can do.

**Guest**:
Someone the agent keeps no user memory of: they did not consent to having their voice remembered, or they type in text mode, where nobody is recognized. A guest is not recognized next time; the agent keeps no user memory of them, but what they said stays in the agent session like everyone else's.

**Interaction mode**:
How the user talks with the agent: **voice**, where the agent listens, recognizes who speaks and how they feel, and speaks its replies (typing still works); or **text**, where the user only types, is always a guest, and replies are only shown in the chat window. The agent is not told the mode, but a camera that is on implies voice (see **Camera**).
_Avoid_: Input mode, chat mode, typing mode

**Chat window**:
The window beside the virtual embodiment that shows what the user and the agent say.
_Avoid_: Billboard, chat (alone), log

**Handle**:
The part of the agent the user grabs to move the whole app: the agent and all three windows. It hangs below the status window's title bar and is always visible, drawn as a short thin bar with a white dot at its left (the dot is decorative); the grab area is larger than the bar.
_Avoid_: Grip, grab bar, pill bar

**Title bar**:
The bar between the status window and the handle. At rest it is only a short white line; while the user points at it, it widens to a pill with the app's name and version and the close button, and it collapses shortly after the pointer leaves. Its place is fixed, so the handle does not move when the pill appears. Only the status window has one.
_Avoid_: Header, window bar, minimize bar

**Settings window**:
The window on the agent's left, opposite the chat window, with four tabs: Settings, to choose how the agent works and manage the stored users, TTS, to configure speech output, VAD, to watch the voice activity detection (#196), set the pause that ends an utterance (#373) and reset the microphone (#237), and Affect, to watch, trace and steer Momo's temperament, mood and current emotion (#252, #255). The user opens it on purpose.
_Avoid_: Wing, settings panel, side panel, menu

**Status window**:
The small window below the agent's face, above its handle if it has one, that shows what the conversation is doing right now, and how loud the microphone hears the user. Five icons, the component icons, name the components of the pipeline, grouped by stage — VAD (Input), speech-to-text and voice analysis (Analysis), agent run (Agent), TTS (Output) — each grey, pulsing while it works, or red after a failure; a `›` in front of a component stands for its queue, with a number on it while entries wait. The status line, left-aligned like the icons, says what failed, in red, with its cause in brackets, otherwise a backlog (a queue with more than one entry: "2 waiting for Momo"); it is blank otherwise, apart from a muted or missing microphone. Its buttons open and close the chat window and the settings window and mute the microphone; the close button of its title bar closes the app. It stays with the agent, faces the user, and is always visible while the agent is.
_Avoid_: Status display, status bar, pill, stage row, stage icons (say component icons)

**Shared workspace**:
The space around the user where the agent and the user both place, change and arrange workspace items. It belongs to the conversation, not to the app: the status, chat and settings windows are not part of it.
_Avoid_: Canvas, desk, scene, workspace (alone, for the agent's files on the OpenClaw Server)

**Workspace item**:
One thing in the shared workspace, such as a document, an image, a video, a website or a 3D model. The agent creates and changes its content; the user places, resizes, closes and points at it, and asks for changes by talking, and ticks the task items of a note by clicking them.
_Avoid_: Artifact, object, window (for the app's own windows)

**Conversation hub**:
The part of XR Claw that connects a conversation to the services, without anything the user sees: the agent session on the OpenClaw Server, the microphone, speech-to-text and the voice analysis server (the `OpenClawChat` prefab). The chat window shows a conversation hub's conversation.

**Voice analysis server**:
The component of the XR Claw Server that analyses the voice, not the words: the emotion, who is speaking, and the stored voiceprints. Not the speech-to-text server and not the TTS server, its neighbours in the XR Claw Server.

**Voice emotion**:
The emotion that the voice analysis server recognizes in an utterance from the user's voice alone, as a PAD point.
_Avoid_: Speech emotion, user emotion, audio emotion

**Temperament**:
The PAD point Momo's mood returns to when nothing happens; part of her persona (after Mehrabian's PAD temperament model). It is the typical point of `trust` unless the researcher sets another.
_Avoid_: Persona baseline, baseline personality, personality, default emotion, neutral point, resting emotion

**Mood**:
Momo's slowly changing PAD point. It decays to the temperament with a half-life of 10 minutes by default, and each impulse pulls it a little.
_Avoid_: Emotional state, long-term emotion

**Current emotion**:
Momo's short-lived PAD point. It moves on an impulse and decays to the mood with a half-life of 20 seconds by default. The smiley shows it, and so do posture and voice.
_Avoid_: Acute emotion, effective emotion, display emotion, emotion (alone), reaction

**Impulse**:
An emotional push towards a target PAD point with a weight from 0 to 1: it moves the current emotion that part of the way from where it is towards the target, and pulls the mood a little.
_Avoid_: Stimulus, trigger, event

**Automatic emotion impulse**:
An impulse Momo gives herself by reporting an emotion (`report_emotion`) while she replies, weighted by the reported intensity.
_Avoid_: Report impulse, agent emotion

**Artificial impulse**:
An impulse the researcher fires by hand in the Affect tab, to test the affect engine.
_Avoid_: Manual impulse, test impulse, fake emotion

**Resonance**:
The impulse from the user's voice emotion, weighted 0.30 on pleasure and arousal and 0.15 on dominance, ignored near neutral.
_Avoid_: Mirroring, contagion, empathy

**Affect engine**:
The plain C# module that holds the temperament, the mood and the current emotion, and decays them over time. The pipeline owns it, and the smiley is its only output.
_Avoid_: Emotion engine, emotion model (that is the set of categories, see ADR 0006)

**Emotional reaction**:
The setting, On or Off, that switches all of Momo's emotional reactions to what happens in the conversation, for the non-empathic control condition of a user study.
_Avoid_: Empathy mode, emotion switch

**Affect tab**:
The tab of the settings window where the researcher watches, traces and steers the affect engine: the PAD cube, the trajectory chart, Emotional reaction, the engine clock, impulses, the temperament and the half-lives.
_Avoid_: Emotion tab (its former name), Diagnostics tab (its earlier name), emotion panel

**General tab**:
The first tab of the settings window: the model, the thinking level, the sequential workflow, the waiting snippets, the camera and, on the headset, how Momo moves. Called the Settings tab until #206.
_Avoid_: Settings tab (its former name)

**Speaker tab**:
The tab of the settings window for speaker recognition (#206), second after the General tab: who Momo thinks she talks to (with Force unknown), the matches of the last utterance with their zones, the two thresholds Sure from and Unknown below (saved in the settings file), the stored users, and on the desktop the introduction by hand.
_Avoid_: User tab, recognition tab, Who is speaking (its former section in the General tab, then called Settings)

**Affect log**:
The structured JSONL log of the affect engine's discrete events (impulses, resonance, resets, settings and clock changes, each with the resulting temperament, mood and current emotion), written per run to `affect-<time>.jsonl` in the app's data folder and kept in memory for the Affect log window (#255, #256).
_Avoid_: Emotion log, affect history (that is History)

**Affect log window**:
The window that lists the affect log, newest first, each event with its UTC time and the temperament, mood and current emotion after it. It opens from the Log button of the Affect tab, has the framing and handling of a workspace item but is not a shared workspace document, and follows new events while it is open.
_Avoid_: Emotion log window, log window (alone)

**Engine clock**:
The affect engine's own time in seconds. It runs at the simulation speed (1× to 60× real time, 1× at start, not saved) unless paused, and also while Emotional reaction is Off.
_Avoid_: Game time, sim time, time scale

**History**:
The affect engine's record of its states (temperament, mood, current emotion, Emotional reaction) on the engine clock, kept for an hour of engine time: the past that the PAD cube and the trajectory chart draw.
_Avoid_: Log (that is the affect log), trace, recording

**Prediction**:
Where the mood and the current emotion go from now without further impulses, in closed form; drawn dashed.
_Avoid_: Forecast, projection, extrapolation

**PAD cube**:
The 3D view in the Affect tab of the temperament (T), mood (M) and current emotion (C) as dots in PAD space, with their trails, predictions and Plutchik's categories.
_Avoid_: PAD plot, 3D chart, emotion space

**Trajectory chart**:
The chart in the Affect tab of the mood and the current emotion over time, as their distance from the temperament (Distance) or their pleasure (Pleasure): the past left of the now line, the prediction right of it.
_Avoid_: Timeline, emotion graph, history chart

**Cable mode**:
How the XR Claw client on the headset reaches the XR Claw Server while a USB-C cable connects the headset to the laptop it runs on: the cable carries the client's traffic to the laptop. The first way to run XR Claw on the headset.
_Avoid_: Link mode, Quest Link (Meta's streaming from a Windows PC, which XR Claw does not use), tethered mode

**Wi-Fi mode**:
How the XR Claw client on the headset reaches the XR Claw Server over a wireless network, without a cable: the client connects to the XR Claw Server address. For demos where the user moves freely; cable mode stays the default for development. `tools/deploy-headset.sh --wifi <xr-claw-server-ip>` deploys for it.
_Avoid_: Wireless mode, link mode

**XR Claw Server address**:
The network address of the XR Claw Server that the XR Claw client on the headset connects to in Wi-Fi mode (`serviceHost`). In cable mode the client needs none.
_Avoid_: Laptop address, server address (alone), host IP

**Environment**:
Which setup of XR Claw a client talks to: **demo**, the fixed release that stays ready for presentations, or **development**, where new work and experiments happen.
_Avoid_: Profile, flavor, mode, target

**Demo version**:
A tagged release of XR Claw, with its own agent on the OpenClaw Server (`xrclaw`) and its own package on the headset, kept untouched by daily development so it can be demonstrated at any time.

**Development version**:
A build of XR Claw made from current work, with its own agent on the OpenClaw Server (`xrclaw-dev`) and its own package on the headset, used for testing and debugging without disturbing the demo version.

**Diagnostics**:
What XR Claw shows to examine how it works rather than to use it, such as how loud the microphone hears the user or how sure it is who is speaking. The user opens it on purpose.
_Avoid_: Debug panel, debug info

**Settings file**:
The file `xrclaw.json` on the headset (in the Editor `UserSettings/xrclaw.json`) that holds developer startup settings (log level, microphone recording, laptop address, and environment) alongside persisted text-to-speech choices saved from the Settings window's TTS tab the speaker recognition thresholds of its Speaker tab, and the pause that ends an utterance of its VAD tab.
_Avoid_: Config, preferences

**User memory**:
What the agent remembers about one user beyond their agent session. Only the agent's own care keeps it apart from other users' memory: like a person, it can mix up who told it what.

**Voiceprint**:
What XR Claw keeps of a user's voice to recognize them in later utterances.
_Avoid_: Voice profile, speaker embedding

**Storing check**:
The check every voiceprint of an utterance passes before it is added to a user's voiceprint (#206): it matches that user at Sure from or higher, and no other user better. For a new user it only must not be a sure match of another user. It applies to the voiceprints collected before an introduction too; the rejected ones are dropped.
_Avoid_: Outlier check, filter

**Utterance**:
What the user says from the detected start to the detected end of speech. It normally goes to the agent as one message; in overlapping input its words go as a cue. Its emotion is recognized as a whole.
_Avoid_: Recording, speech recording, segment

**Utterance log**:
The file on the laptop (`~/.xrclaw/utterances.jsonl`) in which the voice analysis server keeps, for each utterance of a known user, its voiceprint, the match scores, the speaker XR Claw took it to come from and its words, to evaluate speaker recognition (#236, #206). Unlike the voiceprint of a user, which is one running mean, it keeps every utterance. Records of an unknown voice are held back until that person consents, and are never written otherwise. A store record says which voiceprints were added to a user's voiceprint and which the storing check rejected.
_Avoid_: Voice log, history, recording

**Empty transcript**:
The transcript of an utterance that has no text ("" or "[BLANK_AUDIO]"). Nothing is sent to the agent; the app keeps the utterance on the device for examination (#167).

**Pipeline**:
How the conversation runs, in four stages as in the paper (#299): Input, Analysis, Agent and Output. Each stage is made of components that work at their own pace: the VAD (Input), speech-to-text and voice analysis side by side (Analysis), the agent run (Agent) and the TTS (Output). Four queues join them, named after the component that reads them: the stt queue, the analysis queue, the message queue and the TTS queue. The oldest entry goes first. The user can keep talking while earlier utterances are still being transcribed, thought about or spoken. The message queue is where the transcript and the analysis of an utterance meet: an utterance reserves its place there when it is finished, and the agent takes the oldest message once both results are in. A component that fails turns red for a few seconds and drops its entry; a failed analysis does not hold anything up, the message goes on without it. The agent opening the conversation by itself at a conversation start goes through the pipeline too.
_Avoid_: Turn, turn-taking, round, exchange, speech queue (say TTS queue); Listening, Transcribing, Analysing, Speaking as names of stages

**Stage**:
One of the four steps of the pipeline: Input, Analysis, Agent, Output. A stage is made of one or two pipeline components.

**Pipeline component**:
A part of the pipeline that works, waits and fails on its own, with one component icon in the status window: the VAD, speech-to-text, voice analysis, the agent run and the TTS (`PipelineComponent`).
_Avoid_: stage (for one of these five)

**Overlapping input**:
The user speaking or typing while the agent works on a reply or speaks it. The agent is told that the user has started, and what they said, and decides by itself how to go on: carry on, change or drop what it is doing, or ask.
_Avoid_: Barge-in, interruption

**Voice activity detection**:
Deciding from the microphone signal when the user starts and stops speaking. Written out in prose; the abbreviation **VAD** is allowed for it, in code names (`VadTab`, `VadHistory`), the label of the settings window's VAD tab (#196) and the log. VAD means nothing else in the app: never the PAD point (pleasure, arousal, dominance; not valence).
_Avoid_: speech detection

**Background noise level**:
The estimated level of the background noise: the level of the quietest 20 ms frame (RMS) in the background noise detection window. Every frame goes into the window, speech included, so the background noise level follows a rising noise within the window length, and a single quiet frame (e.g. digital silence) lowers it for that long.
_Avoid_: noise floor, noise level, room noise (`MicrophoneReport` uses that for the quietest second before the headset sleeps, #114)

**Background noise detection window**:
The last 5 s of frame levels that the background noise level is taken from. It starts empty when the app starts and is kept when the microphone is muted or opened again.
_Avoid_: noise window, noise detection window, sliding window

**Speech threshold**:
The level (RMS of one 20 ms frame) that a frame must exceed to count as speech: the background noise level × the speech threshold factor, never below 0.002 (about −54 dBFS), so that digital silence does not make every sound speech. The same speech threshold starts and continues an utterance. Before the first frame it is infinite.
_Avoid_: threshold, detection threshold, VAD threshold

**Speech threshold factor**:
How many times louder than the background noise level a frame must be to count as speech: 4 (12 dB).

## Shared Workspace

**Headset Browser**:
The browser the xrwebview Panel runs on the headset itself (an Android WebView on the Quest). It needs no laptop, so a website item renders in cable mode and Wi-Fi mode alike; it is the default (#251).
_Avoid_: on-device browser, local browser, device browser

**Remote Browser**:
Headless Chrome on the laptop, with its debugging port (9222) reachable only on localhost and bridged to the headset by `adb reverse`; the xrwebview Panel shows its pages. The Panel uses it only when a build opts in (`remoteBrowser`), as a cable-mode fallback for debugging; the Headset Browser is the default (#215, #251).
_Avoid_: Chrome server, web view service

**Markdown note**:
A note in a workspace item whose source is a Markdown file, shown as formatted text: headings, lists, code, tables and links instead of the raw characters.
_Avoid_: Rich text item, formatted document

**Left flank**:
The default spatial spawn location for a new workspace item, placed at a −25° horizontal gaze offset from the user's forward view at 1.30m distance and eye/chest level, mirroring Momo's Intelligent Mode resting position on the right (+25°, 1.30m).
_Avoid_: Wing, sidecar, offside

**Title bar**:
The collapsible control bar in a fixed 44px slot below a window, showing a dimmed line at rest and expanding into a rounded pill on pointer hover to reveal window controls (size, pin, close).
_Avoid_: Window header, control pill, footer bar

**Hint**:
The short explanation shown below a UI element after the pointer has rested on it for the hint delay, which is shorter while the user skims from one hint to the next. It disappears when the pointer leaves or the element is used.
_Avoid_: Tooltip (that is where its text is written, not what the user sees), popover, help text

**Top bar**:
The dark bar along the top edge of a workspace item's window. It shows the item's title and type; a website item shows its Back, Forward and Reload buttons, the page address and the type `WEB`.
_Avoid_: Header, header bar, accent bar

**Website item**:
A workspace item of the kind `web` that shows a page through the xrwebview Panel. The source is an `https://` URL or a `.html` file in the agent's workspace. Multiple website items may be open at once with the Headset Browser; with the Remote Browser (including Editor Play Mode), only one website item is shown locally at a time (#310).
_Avoid_: Browser window, web view, web item

**Grab handle**:
The compact Meta-style grip bar and dot anchored below a window and its title bar, used to move or reposition the window with hand tracking or controllers.
_Avoid_: Drag handle, move bar, handlebar

**World pinned**:
A workspace item anchored to a fixed coordinate in room space, staying where it was placed regardless of where the user or Momo moves.
_Avoid_: Anchored, static, locked

**Following**:
A workspace item that is not world pinned: it keeps its place beside the status window, so it moves and turns with Momo.
_Avoid_: Floating, attached, unlocked

**Placement**:
Where Momo or a workspace item is, kept across restarts of the app: for Momo the pose, for an item the pose, the size, and whether it is world pinned or following.
_Avoid_: Layout state, transform, saved position

**Saved room**:
The one room whose placements are kept. Moving something in another room makes that one the saved room.
_Avoid_: Home, space, scene

**XR Claw client**:
The XR Claw app the user talks to Momo through: on the headset (a demo or development build) or in the Unity Editor. It sends audio to the XR Claw Server and chats with the agent on the OpenClaw Server through the XR Claw Server's SSH tunnel.
_Avoid_: App (alone, where the XR Claw Server could be meant), frontend, headset app (when the Editor is meant too)

**XR Claw Server**:
XR Claw's backend: speech-to-text, the voice analysis server, TTS and, when a build opts in, the Remote Browser, plus the SSH tunnel that carries the XR Claw client's connection to the OpenClaw Server. It relays that connection without processing the chat. Started by `start-xr-claw-services.sh`; it needs the OpenClaw Server. Runs on the laptop today; cable mode needs it on the machine the headset's cable is plugged into.
_Avoid_: Local server, laptop services, services (alone), laptop tools, backend (alone)

**OpenClaw Server**:
The umbrella for everything that runs OpenClaw with Momo's agents: the Gateway and, when it is local, the VM it runs in. The XR Claw client reaches it through the XR Claw Server's SSH tunnel. A server of its own has a Gateway and no VM.
_Avoid_: Gateway host, host, Ubuntu host, virtual cloud server, cloud server

**Gateway**:
OpenClaw's program on the OpenClaw Server (`openclaw gateway`, the `openclaw-gateway` service) that hosts Momo's agents and takes the chat. The word also stays in OpenClaw's own names (`gateway.auth.token`, `OPENCLAW_GATEWAY_TOKEN`) and in XR Claw's settings that follow them (`OPENCLAW_SSH`, `UserSettings/OpenClawSsh.txt`).
_Avoid_: OpenClaw Server (when only the program is meant), gateway plugin

**VM**:
The virtual machine with Ubuntu (a local Multipass VM) that runs the Gateway when the OpenClaw Server is local. Not every OpenClaw Server has one.
_Avoid_: OpenClaw Server (when only the machine is meant), virtual cloud server

**XR Claw Tray**:
The small desktop app (`XR Claw.app`) in the menu bar or system tray that shows the state of the XR Claw Server, the Gateway and the VM, and starts, stops and restarts them. While the headset is plugged in, it switches the XR Claw Server and the XR Claw client between cable mode and Wi-Fi mode together, and in cable mode it keeps the cable's connection working. It shows from its launch (at login or by hand) until the user quits it, and is greyed out while the user has paused all services. Its About submenu also offers Uninstall and a check for a newer release, which leads to an Update. It runs the existing scripts and owns no service logic of its own. Where the XR Claw client could be meant, do not call it just "XR Claw".
_Avoid_: Launcher, dashboard, manager, tray icon (for the app)

**Paused**:
The state in which the user has stopped the XR Claw Server, the Gateway and the VM together from the XR Claw Tray. The tray stays, greyed out, and only offers Resume all. A pause ends at the next login or launch of the tray, which starts everything. Quitting the tray stops them too, but also closes the tray.
_Avoid_: Stopped (for the whole), suspended, disabled

**OpenClaw plugin**:
XR Claw's extension inside OpenClaw on the OpenClaw Server that gives the agent its XR Claw tools, serves workspace files to the headset, and holds the workspace manifest (`openclaw-plugin/`).
_Avoid_: Gateway plugin, server plugin, backend, bridge

**XR Claw Installer**:
What a user downloads to set up XR Claw on their Mac: a DMG with `Install XR Claw.app`, a window that lists every step and runs them when the user starts it. It installs the XR Claw Tray, the XR Claw Server and a local OpenClaw Server, and optionally the XR Claw client on the headset; on an existing installation it offers Update or Re-install.
_Avoid_: XR Claw Server package (for the whole download), installer package, setup script

**Existing installation**:
What an earlier run of the XR Claw Installer left on the Mac, with its version. The XR Claw Installer offers one action for all of it, chosen by comparing versions: Update for an older one, Re-install for the same; a newer one has to be uninstalled first (no downgrade), as has one of the earlier layout per account, with its own uninstaller. An external OpenClaw Server is not part of it.
_Avoid_: Old install, previous setup

**Update**:
Replacing an older existing installation with this version while keeping the user's data: voiceprints, configuration, and the OpenClaw Server's state. The VM stays and OpenClaw in it is updated in place, after a VM snapshot.
_Avoid_: Upgrade

**Re-install**:
An update to the same version, to repair an existing installation.

**Uninstall**:
Removing XR Claw from the Mac, from the XR Claw Tray's menu: the app and program files always, and whichever of the user's data and the VM the user chooses.
_Avoid_: Remove (alone), wipe

**VM snapshot**:
A multipass snapshot of the VM taken before an update and restored if the update fails. Only the latest is kept.

**OpenClaw Server package**:
What another site installs to run XR Claw on an OpenClaw Server of its own: OpenClaw with the OpenClaw plugin and the persona core, set up as one unit (`dist/xr-claw-openclaw-server-<version>.tar.gz`).
_Avoid_: Gateway package, gateway image, gateway container

**Workspace manifest**:
The shared list of workspace items currently open in the agent session — their identities, titles, content types, references, and revisions — kept by the OpenClaw plugin independently of any single headset's spatial layout.
_Avoid_: Workspace state, item registry, scene graph
