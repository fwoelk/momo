# Operations

The XR Claw Server runs four components on a laptop: the OpenClaw Server tunnel, whisper for speech-to-text, the voice analysis server for emotion and voiceprints, and the TTS server for the voice. This page is the overview; each service has its own page with install, startup and test.

## Start everything

```sh
./start-xr-claw-services.sh
```

The script starts the SSH tunnel to the OpenClaw Server, whisper, the voice analysis server and the TTS server (after whisper and uv are installed). Once all of them answer, it prints `The XR Claw Server is up and running`; `Ctrl+C` stops all of them. Server address, model paths, language and ports are set at the top of the script.

`./xr-claw-autostart.sh enable [--cable] [--voiceprints <path>]` starts it at login instead, with a LaunchAgent that launchd restarts until it runs; `disable`, `start`, `stop` and `status` control it. Wi-Fi mode is its default. See the [installation guide](../Installation.md#3-start-it-at-login-optional).

The start script supervises what it starts, by hand or at login (not the Remote Browser). It probes each service over HTTP every 10 s:

- A service that exits, or does not answer 6 times in a row, is restarted on its own, at most once every 30 s, for as long as the script runs. A service that has not answered yet gets 10 minutes first, since a first run downloads models.
- A dropped tunnel is opened again without prompts (`BatchMode`), so the SSH key must be in the agent or keychain.
- An OpenClaw Server that does not answer for 3 minutes gets `systemctl --user restart openclaw-gateway` over SSH, at most once every 10 minutes.
- When the OpenClaw Server is the Multipass VM `openclaw` on the same machine, the script starts the VM, and restarts it if SSH does not answer either.

| Service | Port | Page |
| --- | --- | --- |
| OpenClaw Server tunnel | 18789 | [openclaw-server.md](openclaw-server.md) |
| whisper-server | 8080 | [speech-to-text.md](speech-to-text.md) |
| Voice analysis server | 8090 | [voice-analysis.md](voice-analysis.md) |
| TTS server | 8100 | [text-to-speech.md](text-to-speech.md) |

Website items render on the headset itself with the Headset Browser by default (ADR 0023), so in cable mode the script starts only the four components above. For debugging, `./start-xr-claw-services.sh --remote-browser` also starts the Remote Browser: headless Chrome with the debugging port 9222 on localhost, bridged to the headset with `adb reverse tcp:9222`, using the `Scripts~/start-remote-browser.sh` of the `de.haw-kiel.de.xrwebview` package in `Library/PackageCache`. It uses Unity's adb, so the adb server is not restarted. Without the package (Unity has not resolved it yet) the script warns and skips it.

Voice analysis and TTS need a few seconds to load their models before the client's health check passes.

## Wi-Fi mode

`./start-xr-claw-services.sh --voiceprints <path>` gives the voice analysis server another voiceprints file, for example a separate set of users for a demo (#203); without it the server keeps `~/.xrclaw/voiceprints.json`. Both environments share the one running server and its file.

By default the XR Claw Server listens on loopback only, which is enough for cable mode. `./start-xr-claw-services.sh --wifi` opens it to the demo network ([ADR 0017](../adr/0017-open-the-laptop-services-to-the-demo-network-in-wi-fi-mode.md)):

* whisper-server, the voice analysis server and the TTS server listen on `0.0.0.0`, and so does the tunnel to the OpenClaw Server (port 18789).
* The voice analysis server and the TTS server then answer `401` unless a request carries the OpenClaw Server's token as `Authorization: Bearer <token>` (`OPENCLAW_GATEWAY_TOKEN` or `UserSettings/OpenClawToken.txt`; the script stops without one). `VoiceAnalysisServer` and `QwenTtsServerTTS` send it when they have one.
* The Remote Browser cannot start in Wi-Fi mode: `--remote-browser` is refused, so its debugging port stays off the network.
* whisper-server is third-party and stays open to everyone on the network.
* The script prints what is exposed and warns when the route to the Wi-Fi router runs through another interface: a VPN that routes the local subnet breaks the connection to the headset without any message, so turn it off or exclude the subnet.

Without `--wifi` nothing changes: loopback only, no token. The servers take the same option themselves (`--require-token`). The headset side is `tools/deploy-headset.sh --wifi <xr-claw-server-ip>`; see [headset-deploy](../agents/headset-deploy.md).

## Health checks

When the Unity client starts, `ServiceCheck` checks that the OpenClaw Server, whisper, the voice analysis server and the TTS server are reachable at the URLs set on `OpenClawClient`, `WhisperServerSTT`, `VoiceAnalysisServer` and `QwenTtsServerTTS`. If one is not, it logs an error naming the missing services and quits (leaves Play mode in the Editor).

`GET /` is the health endpoint of the voice analysis server and the TTS server: it answers 200 without the token and is not logged. `start-xr-claw-services.sh` and `ServiceCheck` probe it.

The headset scene (`XRScene`) has `ServiceRecovery` instead: it does not quit, but shows a window in front of the user that names each missing service and how to start it, and checks again every 5 seconds until all answer.

## Deployment

Deploying the agent's persona and the OpenClaw plugin is part of the OpenClaw Server runbook: `./tools/deploy-agent.sh` ([openclaw-server.md](openclaw-server.md)). A new OpenClaw Server on a server, a VM or a Docker container: the [installation guide](../Installation.md). Building and installing the headset app, and releases, are in [docs/agents/headset-deploy.md](../agents/headset-deploy.md) and [docs/agents/release.md](../agents/release.md).
