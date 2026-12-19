# Operations

The **XR Claw Server** runs on a Mac: the SSH tunnel to the OpenClaw Server, speech-to-text, voice analysis and text-to-speech. One script starts, supervises and stops all of them.

| Component | Port (loopback) | Page |
| --- | --- | --- |
| OpenClaw Server tunnel | 18789 | [OpenClaw Server](openclaw-server.md) |
| whisper-server | 8080 | [Speech-to-text](speech-to-text.md) |
| voice analysis server | 8090 | [Voice analysis](voice-analysis.md) |
| TTS server | 8100 | [Text-to-speech](text-to-speech.md) |
| Caddy (Wi-Fi mode only) | 18443, all interfaces | [below](#cable-mode-and-wi-fi-mode) |

Installing the servers without the installer window: [OpenClaw Server package](../../openclaw-server-package/README.md) (model endpoint, update, what leaves the server) and [XR Claw Server package](../../xr-claw-server-package/README.md).

## Start and stop

> [!NOTE]
> Paths under `~/.xrclaw` on these pages are those of a clone. An installation keeps the same files in `/Library/Application Support/XRClaw/data/` (`XRCLAW_DATA_DIR`, `tools/xrclaw-paths.sh`); the held markers stay in `~/.xrclaw/held`.

```sh
./start-xr-claw-services.sh            # cable mode: loopback only
./start-xr-claw-services.sh --wifi     # Wi-Fi mode: HTTPS for the headset on the network
```

It is ready when it prints `The XR Claw Server is up and running`; `Ctrl+C` stops everything. Voice analysis and TTS need a few seconds for their models; a first run downloads them. The OpenClaw Server comes from `OPENCLAW_SSH` or `OpenClawSsh.txt`, the models folder from `XRCLAW_MODELS_DIR`; ports can be changed with `XRCLAW_*_PORT`.

| Option | Effect |
| --- | --- |
| `--wifi` | [Wi-Fi mode](#cable-mode-and-wi-fi-mode) |
| `--voiceprints <path>` | another voiceprints file, e.g. separate users for a demo (default `~/.xrclaw/voiceprints.json`); demo and development share the one running server and its file |
| `--remote-browser` | debugging only, cable mode only: headless Chrome on port 9222, bridged to the headset with `adb reverse`, by `Scripts~/start-remote-browser.sh` of the `de.haw-kiel.de.xrwebview` package in `Library/PackageCache` (warned and skipped while Unity has not resolved it). Uses Unity's adb, so the adb server is not restarted; not supervised. Website items normally render on the headset itself ([ADR 0023](../adr/0023-render-website-items-on-the-headset-by-default.md)). |

## Supervision

The script probes every component over HTTP every 10 s and repairs what fails, whether started by hand or at login:

| Failure | Response |
| --- | --- |
| a component exits, or misses 6 probes in a row | restart, at most once per 30 s (a component that never answered gets 10 min first: model downloads) |
| the tunnel drops | reopen without prompts (`BatchMode`): the SSH key must be in the agent or keychain |
| the OpenClaw Server is silent for 3 min | `systemctl --user restart openclaw-gateway` over SSH, at most once per 10 min |
| the OpenClaw Server is the local multipass VM `openclaw` | start it; restart it if SSH fails too |

**Held markers** stop supervision for a part you stopped on purpose. The menu bar app writes them on **Stop** and removes them on **Start** or **Restart**:

| Marker | Stops |
| --- | --- |
| `~/.xrclaw/held/gateway` | the `openclaw-gateway` restart |
| `~/.xrclaw/held/vm` | VM start and restart, and with it the tunnel and gateway repair (Stop of the VM writes both markers; Start of the VM leaves the gateway held) |

The script reads them every round (by hand: `mkdir -p ~/.xrclaw/held; touch ~/.xrclaw/held/<gateway|vm>`). A fresh start of the script deletes both, so it supervises everything again.

## Autostart

```mermaid
flowchart LR
    Login[macOS login] --> LA[LaunchAgent de.haw-kiel.xr-claw-tray]
    LA --> Tray[XR Claw app in the menu bar]
    Tray -- start --> Job[autostart job de.haw-kiel.xrclaw-server]
    Job --> Script[start-xr-claw-services.sh]
```

One switch decides what starts at login: the LaunchAgent that opens `XR Claw.app` ([ADR 0031](../adr/0031-one-autostart-switch-the-login-item-of-xr-claw-app.md)). The app then starts the autostart job, which launchd keeps alive until it is stopped; the job itself has no `RunAtLoad`.

```sh
./xr-claw-autostart.sh enable [--keep] [--cable] [--voiceprints <path>]   # --keep: keep the installed job's mode and voiceprints
./xr-claw-autostart.sh start | stop | status | disable
```

| Install | Login item | Job plist, log |
| --- | --- | --- |
| XR Claw Installer (machine-wide, [ADR 0034](../adr/0034-install-xr-claw-machine-wide-for-all-macos-accounts.md)) | `/Library/LaunchAgents/de.haw-kiel.xr-claw-tray.plist` (`RunAtLoad`, `Aqua`) for every account | `/Library/Application Support/XRClaw/server/de.haw-kiel.xrclaw-server.plist`, log in `…/XRClaw/data/xrclaw-server.log` |
| XR Claw Server package or a clone | a per-account Login Item `XR Claw` (System Settings > General > Login Items > Open at Login) pointing at `XR Claw.app` beside the scripts | per account |

`enable` needs `sudo` in Wi-Fi mode (for the firewall rule), so the menu bar app opens a Terminal for it. Run it again after moving or upgrading the folder, which must not be in `Downloads`, `Desktop` or `Documents`.

Only the installer adds the login item, after asking; the app never does, so a user who turned it off keeps it off. An old job with `RunAtLoad` loses it on the next `enable`.

## Cable mode and Wi-Fi mode

```mermaid
flowchart LR
    subgraph Cable mode
        H1[Headset] -- USB cable, adb reverse --> L1[loopback ports 18789 8080 8090 8100]
    end
    subgraph Wi-Fi mode
        H2[Headset] -- HTTPS with token, port 18443 --> C[Caddy]
        C -- /openclaw --> P1[18789]
        C -- /whisper --> P2[8080]
        C -- /voice --> P3[8090]
        C -- /tts --> P4[8100]
    end
```

Cable mode needs nothing: every component listens on `127.0.0.1`. Wi-Fi mode (`--wifi`, [ADR 0032](../adr/0032-encrypt-wi-fi-mode-with-caddy-https-and-a-local-ca.md)) keeps them there and adds Caddy in front:

- **HTTPS** on port 18443 (`XRCLAW_HTTPS_PORT`), from Caddy's local CA in `~/.xrclaw/tls` (`XRCLAW_TLS_DIR`); the CA is `…/caddy/pki/authorities/local/root.crt`. The certificate follows the Mac's Wi-Fi IP.
- **Routes** strip their prefix; anything else is `404`.
- **Token** on every route: `Authorization: Bearer <token>`, the OpenClaw Server's token (`OPENCLAW_GATEWAY_TOKEN` or `UserSettings/OpenClawToken.txt`; the script stops without one). Caddy checks it for `/whisper` (`401`); `/voice` and `/tts` are checked by their servers (`--require-token`), `/openclaw` by the OpenClaw Server.
- **Firewall**: `xr-claw-autostart.sh enable` allows only `caddy`.
- **Remote Browser** is refused, so port 9222 stays off the network.

The headset side: `tools/deploy-headset.sh --wifi <xr-claw-server-ip>` ([headset deploy](../agents/headset-deploy.md)).

## Health checks

`GET /` on the voice analysis and TTS servers answers 200 without a token and is not logged; the script and the client probe it.

| Client | Missing component |
| --- | --- |
| Editor (`DesktopScene`, `ServiceCheck`) | logs which components are missing and leaves Play mode |
| Headset (`XRScene`, `ServiceRecovery`) | a window in front of you names each missing component and how to start it; it checks every 5 s, also later, so it comes back when a component stops. Move it by its handle; recentring brings it back. |

The URLs are set on `OpenClawClient`, `WhisperServerSTT`, `VoiceAnalysisServer` and `QwenTtsServerTTS`.

## Troubleshooting

| Symptom | Likely cause |
| --- | --- |
| headset says "Cannot connect", agent session lost | the servers run in cable mode: restart with `--wifi` |
| `status` names a missing firewall rule | `caddy` was upgraded: `./xr-claw-autostart.sh enable` |
| the tunnel keeps reopening | the SSH key is not in the agent or keychain |
| a component never comes up | first run: wait for the model download; then see its page |

Headset-side debugging (passthrough, microphone, Wi-Fi): [headset debugging](../agents/headset-debugging.md).

## How the installer lays out files

`tools/build-xr-claw-installer.sh` builds the DMG ([ADR 0033](../adr/0033-ship-an-unsigned-dmg-rather-than-a-signed-package.md), [ADR 0035](../adr/0035-install-from-an-installer-window-not-a-terminal-script.md)). It holds only `Install XR Claw.app`: a window (`tray/installer/`, over `tray/installer-model.mjs`) that drives `install-xr-claw.sh` and draws its steps from that script's step lines.

```mermaid
flowchart LR
    W[Installer window] -- check --> S[install-xr-claw.sh]
    W -- models --> S
    W -- install --> S
    S --> App[Applications XR Claw app]
    S --> Root[Library Application Support XRClaw]
    S --> VM[VM openclaw]
    S -. optional .-> HS[headset]
```

| Folder in `/Library/Application Support/XRClaw/` | Holds | On update |
| --- | --- | --- |
| `server/` | the scripts | replaced atomically (after stopping the job and quitting the app) |
| `config/`, `data/`, `models/`, `cache/` | settings, mutable data, models, caches | kept |
| `install` | the record: install folder, OpenClaw endpoint and model, never the API key | rewritten; `check` reads it to fill in an Update |

The XR Claw Server starts in Wi-Fi mode unless the existing job runs in cable mode. The menu bar app never starts the installer; it and the shared LaunchAgent read the record. `XR Claw.app` is built into the XR Claw Server package by `tools/build-xr-claw-server-package.sh` (needs cargo; without it the package has no app). A menu bar app still running when its app is replaced opens the new one on its next launch.

## Deployment

- Persona and plugin: `./tools/deploy-agent.sh` ([OpenClaw Server](openclaw-server.md#persona)).
- A new OpenClaw Server: [Installation](../Installation.md#your-own-openclaw-server).
- Headset app and releases: [headset deploy](../agents/headset-deploy.md), [release](../agents/release.md).
