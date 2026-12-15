# Getting started

XR Claw runs on a Meta Quest 3S. Someone has to prepare two things once (the app on the headset, the XR Claw Server on a laptop); after that, wearing the headset and opening the app is all you do.

## Before you start

* The **XR Claw app** is installed on the headset. If it is not, ask the operator: they install it from a release APK or with `tools/deploy-headset.sh` (see [headset-deploy](../agents/headset-deploy.md)).
* A **laptop** runs the XR Claw Server: speech-to-text, voice analysis and text-to-speech, plus the tunnel to the OpenClaw Server. The operator starts it with `./start-xr-claw-services.sh` ([operations overview](../operations/README.md)).
* The headset reaches the XR Claw Server in **cable mode** (the USB-C cable, the default) or **Wi-Fi mode** (the same network, opened by the operator; [operations](../operations/README.md), [ADR 0017](../adr/0017-open-the-laptop-services-to-the-demo-network-in-wi-fi-mode.md)).

## Start the app

1. Switch the headset on and unlock it.
2. Open **Library → Unknown Sources → XR Claw**. (The app is not in the Meta store, so it appears under Unknown Sources.)
3. Momo appears in front of you with the chat window on your right and the status window below her face. Look around: the room stays visible through passthrough.

If a service is missing, a window in front of you names it and how to start it, and keeps checking until it answers. Tell the operator which one is named — the XR Claw client cannot work without it.

## First conversation

Momo opens the conversation by herself. Talk normally: the microphone is always open. The status window shows what she is doing, and the chat window shows what was said. [Using Momo](using-momo.md) describes the windows, voice and text mode, and what the smiley shows.

## When you are done

Take the headset off, or use the close button on the title bar below the status window to quit the app. The XR Claw Server keeps running until the operator stops it with `Ctrl+C`.
