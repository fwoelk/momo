# Using Momo

Momo is the agent XR Claw puts in front of you: a floating face that listens, thinks on the XR Claw Server and the OpenClaw Server, and answers with a voice. She is not a command interface. Talk to her the way you would talk to a person.

## Talking to her

The microphone is always open; there is no button to start or stop speaking ([ADR 0009](../adr/0009-detect-utterances-with-voice-activity-detection-in-unity.md)). Momo cuts what she hears into utterances at the pauses and answers them in the order they were spoken. You can keep talking while she is still thinking about something earlier.

* **Mute**: the microphone button in the status window silences the input; the bar next to it shows the level.
* **Interrupting**: by default you can talk while she speaks, and she does not stop for it. With speakers, the XR Claw client can ignore the microphone while she speaks, so she does not hear herself.
* **One utterance at a time**: the Sequential workflow setting (on by default) makes the conversation stricter: the microphone closes as soon as you finish an utterance and typing is refused until the reply has been spoken.

## The three windows

The windows float around Momo and face you ([chat-windows](../developers/chat-windows.md) has the class-level detail).

**Chat window**, on your right. It shows the conversation and, on the desktop, takes typed messages. A **Text/Voice** button switches between voice mode, the default, in which Momo listens and speaks, and text mode, in which you only type and she only writes. The modes exclude each other: switching closes the microphone and disables typing until the pipeline has run empty and the last reply has been spoken (30 seconds at most, then the rest is dropped). The headset has no text mode. **Clear** empties the chat panel; what Momo remembers is not cleared.

**Status window**, below her face. It is always visible while Momo is. Five component icons show what the conversation is doing: the VAD (hearing you), speech-to-text and voice analysis, the agent run (thinking, looking something up, remembering), and the TTS (speaking). Each icon is grey, pulses while it works, or turns red after a failure, and several can work at once. A `›` in front of a component stands for the queue that feeds it, with a number while entries wait. The status line reports a failure in red, or a backlog; otherwise it is blank, apart from what the microphone is doing in voice mode. Its buttons open and close the chat window, mute the microphone, and open the settings window.

**Settings window**, on Momo's left, closed at start. Its buttons and tabs:

* **Settings**: the model Momo thinks with and its thinking level (shared by every client of the agent session), the sequential workflow and waiting-snippet choices, who is speaking, and the stored users.
* **TTS**: the TTS model, preset voice, language, speaking style, pace and temperature.
* **VAD**: what the microphone heard and why an utterance was or was not detected — a level meter, a timeline with the speech threshold and the background-noise window, the numbers behind them, and the last utterances with the start of their transcript and a play button for the audio that was sent to whisper.
* **Affect**: how Momo's emotion moves. A PAD cube and a trajectory chart show her temperament (T), mood (M) and current emotion (C), their past and where they go next. Below them: the emotion of the last utterance, an artificial impulse you can fire by hand, the temperament, the two half-lives, the simulation speed, and the **Emotional reaction** switch that turns the whole engine off. The **Log** button opens the affect log window.

Below the status window hangs its title bar: at rest a short white line, which widens to a pill with "XR Claw" and the app's version while you point at it, together with the close button. Below the title bar is the handle that moves Momo and all three windows, drawn as a short thin bar with a white dot at its left (`HandleLook`). Keep pointing at an icon or a button for a second and a hint explains it.

## Where things stay

A pinned workspace item stays where you put it in the room. An unpinned one keeps its place beside the status window and moves with Momo.

The headset remembers these places, also after a restart or when it was asleep: Momo, the items, their sizes and their pins. It remembers one room. In another room Momo starts beside you and the pinned items on your left, and as soon as you move something there, that room is the remembered one. Recentring the view brings Momo and the unpinned items to you; pinned items stay where they are. Closing an item forgets its place.

## What she looks like

Momo's face is a smiley on a sphere. It shows a point in the PAD emotion space — pleasure, arousal and dominance, each from −1 to 1, with 0 as neutral — as a blend of reference faces: the direction of the point decides the face, its distance from neutral how strong the expression is ([ADR 0007](../adr/0007-draw-the-smiley-from-reference-faces-by-direction-and-distance.md)). She also leans and moves into a posture that goes with the face ([ADR 0013](../adr/0013-every-reference-face-gets-a-posture.md)), and her voice speaks in the tone of the same emotion ([text-to-speech](../developers/tts.md)).

Several emotion models are available, each with its own faces and categories (Plutchik's eight primary emotions by default, and Russell's pleasure–arousal model). The Affect tab lets you pick a category, as an artificial impulse or as her temperament, which sends the face to that category's typical point.

The emotion shown is set by hand for now, with the sliders in the Affect tab or from code. She does not yet take her own emotion from the conversation.

## Introductions

Momo recognizes people by their voice ([ADR 0010](../adr/0010-recognize-users-by-voice-and-leave-user-memory-to-the-agent.md)): a stored voiceprint matches surely or perhaps, or the voice is unknown. For an unknown voice Momo starts an introduction and asks who you are. She settles it with her `report_user` tool: with your consent she keeps your voiceprint and remembers you, without it you are a guest and nothing is stored. The Speaker tab of the settings window shows who she thinks she talks to and how sure she is, lets you make the voice unknown by hand, set the two thresholds, and delete a stored user.

## Holding remarks

Before a step that reaches outside — a web search, for example — Momo says a short holding remark ("Let me look up the weather in Kiel.") so you know why she is quiet. It is the first sentence of her reply, not a separate sound ([ADR 0012](../adr/0012-announce-tool-use-with-a-holding-remark-marked-in-the-streamed-reply.md)). While she works, short waiting snippets ("Hmm.", "Let me think.") fill the silence.

## What she remembers

What you say stays in the agent session and in her memory files on the OpenClaw Server, and she is not told when a user is deleted from the voiceprint store. [Privacy](privacy.md) describes what is stored where.
