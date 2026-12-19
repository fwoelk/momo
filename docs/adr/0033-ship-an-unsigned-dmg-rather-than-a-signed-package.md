# ADR 0033: Ship the XR Claw Installer as an unsigned DMG, not as a signed package

* Status: Proposed; amended by ADR 0034 and ADR 0035
* Date: 2026-12-16

## Context

Setting up XR Claw on a Mac took a long manual procedure (#149): a virtual machine, Podman and OpenClaw, an SSH key, two packages and the headset scripts. One download should do it, upgrade it later and be removable.

Facts:
* We have no Apple Developer ID, so nothing we ship can be signed by a known developer or notarized.
* macOS blocks a downloaded app without a Developer ID once; the user allows it under System Settings > Privacy & Security ("Open Anyway"). A downloaded script that is opened is blocked too, one that `bash` reads is not.
* The setup asks questions (LLM endpoint, key, model, folder), needs the user's password at some steps and takes many minutes.
* Third-party parts (multipass, `adb`, Ubuntu, OpenClaw, Python packages, models) are several GB and have their own licences.

Requirements:
* One download, without a clone or developer tools.
* Upgrade and uninstall that keep what the user wants to keep.
* The logic stays in the scripts that exist and are tested.

## Decision

Releases carry `XRClaw-<version>.dmg` in place of the XR Claw Server package. It holds `XR Claw.app`, signed ad hoc, with everything XR Claw builds: the XR Claw Server files, the OpenClaw Server package and the APK of the same version. The user drags the app to Applications and allows it once. The app holds no install logic: until an install of its own version is recorded it runs the installer script in Terminal, else it is the XR Claw Tray. The script copies the files into the install folder (default `~/XRClaw`), calls the existing scripts, and downloads the third-party parts. A later version replaces the earlier one; a tray that still runs opens the new app anew, so macOS checks it. One uninstaller asks per group.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| A signed and notarized `.pkg` | Needs a Developer ID (yearly fee, identity check); a package installer runs as root without a terminal, so the questions would need a UI of their own |
| An unsigned `.pkg` | Blocked the same way as the app, and runs as root; no place for the questions |
| Homebrew cask or tap | Needs a public tap and release hosting to maintain, and the setup still needs a script that asks |
| A shell script to download and run (`curl \| bash`) | No place for the app and the APK, and the user has to use Terminal from the start |
| A DMG with all third-party parts, for offline installs | Several GB per release, and we would redistribute other parties' software |

## Consequences
* Good: no certificate and no yearly fee; the same scripts serve developers and users; drag and drop as for any Mac app.
* Bad: each downloaded version has to be allowed under Privacy & Security; the installer needs internet access and Homebrew; a site with its own OpenClaw Server is not covered yet.

Amendment (2026-12-17, #416, ADR 0034): the interactive install-folder prompt (default `~/XRClaw`) is replaced by a fixed machine-wide root at `/Library/Application Support/XRClaw/` split into `install`, `server/`, `config/`, `data/`, `models/`, and `cache/`. Upgrades atomically swap `server/` while preserving `config/`, `data/`, `models/`, and `cache/`. Opening an upgraded `XR Claw.app` from a non-admin macOS account before an administrator has run it refuses cleanly and instructs an administrator to open the app once. The uninstaller (`uninstall-xr-claw-server.sh`) runs with administrator privileges to remove the machine-wide tray LaunchAgent, `XR Claw.app`, and selected machine-wide groups while leaving other macOS accounts' home directories untouched.

## When to revisit
* When the project gets a Developer ID: sign and notarize the app.
* When Apple removes "Open Anyway" for apps that are not notarized.
