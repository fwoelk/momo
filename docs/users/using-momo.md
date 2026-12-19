# Using Momo

Momo is a floating face that listens, thinks and answers aloud. Talk to her as to a person, not as to a command line.

## Talking

The basics are in Getting started: [talking](getting-started.md#talk) (no push-to-talk, one turn at a time) and [muting](getting-started.md#the-status-window).

| You want to… | Do |
| --- | --- |
| stop being cut off, or get faster answers | change the pause on the **VAD** tab |
| talk while she thinks or speaks | turn **Sequential workflow** off (General tab). Then she answers your utterances in order, and does not stop speaking when you talk. With speakers, the client can ignore the microphone while she speaks, so she does not hear herself. |
| type instead (desktop) | the **Text/Voice** button in the chat window |

Before a step that reaches outside, such as a web search, she says a holding remark first ("Let me look up the weather in Kiel."); with **Play waiting snippets** on, short sounds ("Hmm.") fill the silence while she works.

## Where things stay

The headset remembers where Momo and the workspace items are, their sizes and pins, across restarts and sleep, for one room.

- A **pinned** item stays where you put it in the room; an **unpinned** one stays beside the status window and moves with Momo.
- **Recentring** brings Momo and unpinned items to you; pinned ones stay.
- In **another room** Momo starts beside you and pinned items on your left; once you move something, that room is remembered instead.
- **Closing** an item forgets its place.

## Her face

![Face and posture for the nine emotion categories](../developers/img/momo-emotions.png)

Momo's emotion is a point in PAD space (pleasure, arousal, dominance, each −1 to 1). The face blends reference faces: the direction of the point picks the face, its distance from neutral the strength. Her posture and the tone of her voice follow the same point, and she nods, shakes her head or shows doubt.

Her emotion moves by itself: a clearly emotional voice pulls it towards yours, and before each reply she reports how she feels. It then fades back to her mood, and the mood to her temperament ([Emotions](../developers/emotions.md)). **Emotional reaction** on the Affect tab turns this off. The Affect tab uses Plutchik's eight emotions; there you can pick a category as an impulse or as her temperament.

## Introductions

Momo recognizes people by voice: a voice is surely someone, perhaps someone (she asks), or unknown. For an unknown voice she introduces herself and asks your name and consent. With consent she stores your voiceprint and remembers you; without, you are a guest and nothing is stored. A misheard name can be fixed: [renaming a user](../operations/voice-analysis.md#renaming-a-user).

## What she remembers

Everything said stays in the agent session and Momo's notes on the OpenClaw Server. Everyone shares one session, so what one person said can come up with another. Deleting a user removes their voiceprint and user memory, not what they said. Details: [Privacy](privacy.md).
