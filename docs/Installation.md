# Installation

The **XR Claw Installer** sets up everything on one Mac: the OpenClaw Server in a virtual machine, the XR Claw Server and, if you like, the XR Claw client on the headset. The same download updates an installation.

```mermaid
flowchart LR
    DMG[XRClaw dmg] --> Inst[Install XR Claw app]
    Inst --> VM[OpenClaw Server in the VM openclaw]
    Inst --> Srv[XR Claw Server and XR Claw app]
    Inst -. optional .-> HS[XR Claw client on the Quest]
    Srv --> Tray[XR Claw icon in the menu bar]
```

## Requirements

| | |
| --- | --- |
| Mac | Apple silicon, 16 GB RAM, 25 GB free disk (tested: macOS 27.2.1, M2 Max, 32 GB). Less: the installer warns and lets you go on. |
| Account | an administrator |
| Software | [Homebrew](https://brew.sh), installed beforehand |
| LLM | an endpoint with tool calling (OpenAI-compatible, Anthropic or Ollama): base URL, API key, model. Tested with DeepSeek v4.1. |
| Network | internet during the install (several GB) |
| Headset (optional, also later) | Meta Quest 3S in [developer mode](https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/), a USB-C cable, the same trusted Wi-Fi as the Mac |

## Install

1. Download `XRClaw-<version>.dmg` from the [releases page](https://github.com/fwoelk/momo/releases/latest) and open it. There is nothing to drag.
2. Double-click **Install XR Claw**. It is not signed with an Apple Developer ID, so macOS blocks it once:
   choose **Done** (not "Move to Trash"), then **System Settings > Privacy & Security > Open Anyway**, and confirm with your password. The DMG window shows the same steps.
3. The installer checks the Mac (macOS, administrator, Homebrew, disk, internet, an existing installation). Steps with a shield ask for an administrator password.
4. **Configuration** asks everything at once: the LLM endpoint's URL and key, a model from the list the endpoint returns (a wrong key is named there), autostart at login for every account, and the headset.
   For a model on this Mac, give the Mac's network address, not `localhost`: the VM cannot reach that.
5. Choose **Install**. Only if multipass is missing does Homebrew install it, with a password dialog; then asks once for the password to copy `XR Claw.app` to Applications and create `/Library/Application Support/XRClaw/` for all accounts. **Show details** shows each step's log.
6. It finishes when both servers answer. The first start downloads more models and can take many minutes. Choose **Close**; the XR Claw icon is in the menu bar.

> [!TIP]
> **A step failed?** The window names it and why. Fix the cause and choose **Start again**: it resumes from step 3 and skips what is done. **Cancel** (or closing the window) stops at the next safe point; nothing done is undone. Cancelling a password dialog returns to the Configuration.

## Headset

With the headset ticked, the last step installs the client on the Quest connected by cable. If none is ready, the window asks you to connect it and allow USB debugging (**Show details** names the missing step) and looks again every 2 s; **Retry** looks at once, **Skip** finishes without it. Other XR Claw versions on the headset stay.

Later, or on another headset: open the installer and choose **Re-install**, use **Headset > Install on Headset…** in the menu bar (Wi-Fi mode; it opens this command in Terminal), or run

```sh
cd "/Library/Application Support/XRClaw/server" && bash install-xr-claw-headset.sh --wait
```

**Headset > Uninstall from Headset…** removes chosen versions (`dev` is a development build) with their data, through `bash uninstall-xr-claw-headset.sh <version|dev>`.

Then unplug the cable, put the headset **on**, and open **Library → Unknown Sources → XR Claw**. Momo greets you after a moment. Started on a headset nobody wears, she can stay silent. Next: [Getting started](users/getting-started.md).

## Day to day

The menu bar icon (`XR Claw.app`) shows the state of the servers and starts, pauses or stops them.

| Task | How |
| --- | --- |
| Start at login | the installer's switch; it adds `/Library/LaunchAgents/de.haw-kiel.xr-claw-tray.plist` (System Settings > General > Login Items > Allow in the Background). Off: nothing starts until you open `XR Claw.app`. |
| See what answers | `./xr-claw-autostart.sh status` in `/Library/Application Support/XRClaw/server` |
| Stop until next start / remove the job | `./xr-claw-autostart.sh stop` / `disable` |
| Switch between Wi-Fi mode and cable mode | headset plugged in: tray menu **Switch to Cable Mode…** or **Switch to Wi-Fi Mode…** (`tools/switch-mode.sh cable\|wifi`). Server and headset switch together; on a failure both stay in the old mode. |
| Only this Mac, no Wi-Fi, without the headset | `./xr-claw-autostart.sh enable --cable`; `enable` returns to Wi-Fi mode |
| Firewall rule missing (`status` says so, e.g. after a `caddy` upgrade) | `./xr-claw-autostart.sh enable` |
| Mac nobody logs in to | turn on automatic login in System Settings |
| Log | `/Library/Application Support/XRClaw/data/xrclaw-server.log` |

A service that exits or stops answering is restarted on its own ([Operations](operations/README.md)). In cable mode the menu maps the ports through the cable again each time you plug in the headset.

> [!WARNING]
> In Wi-Fi mode the XR Claw Server is reachable on every network the Mac joins, protected by the OpenClaw Server's token. Use networks you trust.

## Update

In the menu, **About XR Claw > Check for Updates…** compares with the latest release on GitHub and downloads and opens its DMG. Or download the DMG yourself and open its **Install XR Claw**. The check offers what fits the installed version:

| Installed | Offered |
| --- | --- |
| older | **Update**. The Configuration is filled in; an empty API key keeps the installed one. |
| same | **Re-install**, to repair or change the configuration |
| newer | nothing: OpenClaw in the VM may be too new to go back. Uninstall first: `sudo "/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh"` ([below](#uninstall)). |
| 0.5.x for one account | the command of its own uninstaller, with **Copy**. Run it, keep the VM `openclaw`, open the installer again and choose **Use this VM**. |
| only a VM `openclaw` | **Use this VM**: snapshot, then install or update OpenClaw in it. |

Update and Re-install keep your configuration, voiceprints, cable mode, and the VM with Momo's memory and chats. Before updating OpenClaw, the plugin and the persona, the installer snapshots the VM (only the latest snapshot is kept) and rolls back to it if the update fails. A Re-install with nothing to repair asks for no password. With the headset ticked, it installs this version's client; in cable mode it prints the commands for that instead, and the way back to cable mode. The installer never deletes a VM. To keep an old one untouched, rename it first (multipass has no rename):

```sh
multipass stop openclaw
multipass clone openclaw -n openclaw-old
multipass delete --purge openclaw
```

## Uninstall

In the menu: **About XR Claw > Uninstall XR Claw…**. Tick what to remove besides the app (voiceprints and logs, speech models, the VM with Momo's memory, `whisper-cpp`, `uv` and `caddy`; nothing is ticked), confirm and enter an administrator's password. A dialog lists what was removed and kept, then the menu quits. On the headset: App Library > Unknown Sources > ⋯ > Uninstall.

Without the menu, stop any server you started by hand, then, as an administrator:

```sh
sudo "/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh"
```

It asks per group: models, voiceprints, the Wi-Fi certificate, settings, `whisper-cpp`, `uv` and `caddy`, the client on a connected headset, the VM's SSH key, `XR Claw.app` and the install folder. Every question defaults to no; deleting the VM, with Momo's memory, is a question of its own. multipass, `adb` and Homebrew stay; Homebrew removes only the formulae named. A running menu bar app quits.

`--unattended` asks nothing and leaves the headset alone. It always removes the app, install folder, autostart, firewall rule, installation record, Wi-Fi certificate authority, token, SSH target, passphrase and SSH key; the rest only by flag:

| Flag | Also removes |
| --- | --- |
| `--voiceprints` | voiceprints and logs |
| `--speech-models` | speech models |
| `--vm` | the VM, with Momo's memory |
| `--homebrew` | `whisper-cpp`, `uv`, `caddy` |
| `--user <name>` | (the account whose VM, Homebrew and held markers are meant; default: the one that ran `sudo`) |

```sh
sudo "/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh" --unattended --voiceprints --vm
```

It prints `removed: …`, `kept: …` or `failed: …` per group and changes nothing while a server started by hand runs.

## Your own OpenClaw Server

For an OpenClaw Server elsewhere (Ubuntu 24.04+, 3 GB free disk) set both parts up by hand. There is no menu bar app and nothing starts at login.

```sh
# 1. On the Mac: the SSH target, reachable with a key and no password
export OPENCLAW_SSH=user@host            # or user@host:port
ssh ssh://$OPENCLAW_SSH true

# 2. On the server: Podman and OpenClaw
sudo apt install -y podman
curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version 2026.10.10 --no-prompt --no-onboard

# 3. From the Mac: the OpenClaw Server package (release asset); it asks for the LLM endpoint
scp xr-claw-openclaw-server-*.tar.gz scp://$OPENCLAW_SSH/
ssh -t ssh://$OPENCLAW_SSH "tar -xzf xr-claw-openclaw-server-*.tar.gz && cd xr-claw-openclaw-server-*/ && OPENCLAW_SSH=$OPENCLAW_SSH ./install.sh"

# 4. The XR Claw Server from the mounted DMG (do not run the installer: it would create a VM)
cp -R "/Volumes/XR Claw <version>/Install XR Claw.app/Contents/Resources/payload/files/." ~/XRClaw-manual/
xattr -dr com.apple.quarantine ~/XRClaw-manual
cd ~/XRClaw-manual && ./install-xr-claw-server.sh && ./start-xr-claw-services.sh --wifi

# 5. The headset, in a second terminal while the server runs
cd ~/XRClaw-manual && bash install-xr-claw-headset.sh --wait
```

Step 3 ends with `Installation successful`. Endpoint options: [OpenClaw Server package](../openclaw-server-package/README.md#model-endpoint).

## Next

- [Getting started](users/getting-started.md) on the headset
- [Developer setup](developers/setup.md): the Unity project, development builds
- [Headset deploy](agents/headset-deploy.md): build the headset app yourself, or use it over Wi-Fi
- [Operations](operations/README.md): how the servers run
