# Getting started

Once XR Claw is [installed](../Installation.md) and the server are running, you only put on the headset and open the app.

## Before you start

You need the **XR Claw client** on the headset (the [installer](../Installation.md#headset) puts it there; developers use `tools/deploy-headset.sh`) and the **XR Claw Server** running on the Mac.

<table><tr>
<td><img src="img/menubar-icon.png" alt="The XR Claw icon in the menu bar with its green dot" width="49"></td>
<td>The XR Claw icon in the Mac's menu bar must show a <b>green</b> dot before you start; after a start this takes a few minutes. If it stays yellow or red, choose <b>Open Log</b> for the part in question in the icon's menu.</td>
</tr></table>

### Wi-Fi mode or cable mode

The headset reaches the XR Claw Server in one of two ways:

| | Wi-Fi mode | Cable mode |
| --- | --- | --- |
| Connection | same Wi-Fi network as the Mac | USB-C cable to the Mac |
| Set up by | the installer (default) | `tools/deploy-headset.sh` (default for developers) |
| Menu shows | `Mode: Wi-Fi (HTTPS :18443)` | `Mode: Cable (loopback only)` |
| Headset install from the menu | **Headset → Install on Headset…** | not available |
| Use when | you move freely; the normal setup | Wi-Fi is unreliable, or you develop |
| Switch to the other | headset plugged in: tray menu **Switch to Cable Mode…** | headset plugged in: tray menu **Switch to Wi-Fi Mode…** |

The switch changes the XR Claw Server and the headset together and asks first. In Wi-Fi mode all traffic is encrypted and needs the token; in cable mode it never touches the network. Details: [Operations](../operations/README.md#cable-mode-and-wi-fi-mode).

## Start

1. Put the headset on and unlock it.
2. Open **Library → Unknown Sources → XR Claw** (it is not from the Meta store).
3. Momo appears in front of you, the chat window on your right, the status window below her face; the gear opens the settings window on her left. Passthrough keeps the room visible.

![Momo with the settings window on her left, the chat window on her right and the status window below her face](img/overview.png)

- **Status window**, below her face, always visible: what Momo is doing, and the buttons muting/unmuting the microphone and opening/and hiding the settings  and the chat window ([below](#the-status-window)).
- **Chat window**, on her right: the conversation; on the desktop also a text field. **Text/Voice** switches modes (visible only in Unity editor, not in headset): switching waits until the pipeline is empty and the last reply is spoken (at most 30 s, then the rest is dropped). The headset has voice mode only. **Clear** empties the panel; Momo's memory stays.
- **Settings window**, on her left, closed at start: General, Speaker, STT, TTS, VAD and Affect tabs ([Settings window](settings.md)).
- **Title bar**, below the status window: a short line that only widens to "XR Claw" with the version and the close button when you point at it.
- **Handle**, a thin bar with a dot on the left below the title bar: moves Momo and all windows ([Move the windows](#move-the-windows)).

Point at any control for a second to see a hint.

> [!TIP]
> **A window names a missing service?** The client cannot work without it. Start the XR Claw Server from the menu bar icon (or ask whoever runs it); the window checks every 5 s and closes once the service answers.

## The status window

<img src="img/status-window.png" alt="The status window: gear, microphone and chat buttons above, five icons below" width="400">

| | Element | What it does |
| --- | --- | --- |
| <img src="img/status/gear.png" alt="gear" width="24"> | settings | Opens and closes the [settings window](settings.md). |
| <img src="img/status/mic.png" alt="microphone" width="24"> | microphone | Mutes the microphone until you press it again, for side conversations or noise; crossed out while muted. The bar shows how loud you are; red while Momo hears an utterance. |
| <img src="img/status/chat.png" alt="chat" width="24"> | chat | Opens and closes the chat window. |
| | status line | In red, what failed; dim, what waits. Empty while all is well. |
| <img src="img/status/listen.png" alt="waveform" width="24"> | listen | Pulses while you speak. |
| <img src="img/status/stt.png" alt="lines" width="24"> | speech-to-text | Turns your words into text. |
| <img src="img/status/analysis.png" alt="face" width="24"> | voice analysis | Finds who speaks and how, at the same time as speech-to-text. |
| <img src="img/status/agent.png" alt="head" width="24"> | Momo thinks | Changes while she looks something up, remembers or looks through the headset camera. |
| <img src="img/status/tts.png" alt="loudspeaker" width="24"> | speak | Pulses while Momo answers. |
| <img src="img/status/queue.png" alt="›" width="24"> | queue | Feeds the icon after it; a number on it counts what waits. |

Each icon is grey while idle, pulses while it works and turns red after a failure. Point at any element for its hint.

## Move the windows

The **handle**, the thin bar with a dot below the status window, moves Momo and all her windows together. Point the controller at it, hold the **grip button** (the side button under your middle finger), move, and let go. A window Momo opens has its own handle below its title bar.

## Talk

Momo opens the conversation. Speak normally; there is no push-to-talk, and a pause of about 1 s ends what you said. The chat window shows what was said. A new voice gets an introduction first: Momo asks who you are and whether she may remember you.

### One turn at a time (the default)

What you say travels left to right through the five icons of the [status window](#the-status-window): listen, speech-to-text and voice analysis, Momo thinks, speak.

With **Sequential workflow** on ([General tab](settings.md#general) of the settings window, the default), a turn runs from your first word to the last word of Momo's reply:

1. You finish speaking: the microphone closes and typing is refused.
2. Your words pass the stages.
3. Momo speaks her reply while it is still coming in.
4. After her last word the microphone opens for your next turn.

Anything you say before she finishes is not heard. With Sequential workflow off, you can talk on while she thinks: your utterances queue up (a number on a `›` counts them) and she answers them in order.

More: [Using Momo](using-momo.md), [Settings window](settings.md).

## Websites and notes

Momo can open **workspace items** beside her: **websites** and **notes** she writes. You ask, she opens, scrolls and closes them; you can do the same with the controller.

<img src="img/website-item.png" alt="A website item showing the Wikipedia start page, with Back, Forward and Reload above and the title bar line and handle below" width="320">

| To… | Ask Momo | With the controller |
| --- | --- | --- |
| open | "Open the Wikipedia start page." / "Write a note with today's plan." | point at a link in a note: it opens as a website |
| scroll | "Scroll down." / "Back to the top." | point at the item and push the thumbstick up or down |
| close | "Close the website." | point at the thin line below the item, then ✕ |
| move | | hold the grip button on the handle below it ([Move the windows](#move-the-windows)) |

The title bar of an item also cycles its size and pins it to the room ([where items stay](using-momo.md#where-things-stay)).

## Stop

Take the headset off, or point at the thin line below the status window: it widens to the title bar with the version, and its close button (✕) quits the app. The XR Claw Server keeps running until you stop it in the menu bar (or with `Ctrl+C` if started in a terminal).

<img src="img/title-bar.png" alt="The status window with its title bar widened under the pointer: XR Claw, the version and the close button; below it the handle" width="500">
