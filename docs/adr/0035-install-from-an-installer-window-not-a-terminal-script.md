# ADR 0035: Install from an installer window in the DMG, not from a Terminal script on the app's first launch

* Status: Proposed
* Date: 2026-12-18

## Context

ADR 0033 ships `XR Claw.app` in an unsigned DMG; the user drags it to Applications and, on its first launch, it runs the installer script in Terminal. That has two flaws (#425): the install happens at a later, unexpected moment (the first launch, not the drag), and the user sees a scrolling Terminal instead of a list of what is done and what comes next, as a `.pkg` shows. Since ADR 0034 the install is machine-wide and needs administrator rights.

Facts:
* We still have no Developer ID, so neither a signed app nor a signed `.pkg` is possible (ADR 0033).
* macOS runs an unsigned app opened from a DMG from a random read-only copy (App Translocation): files next to the app in the DMG are out of reach.
* Homebrew refuses to run as root; `brew install --cask multipass` runs multipass's own package and asks for a password through `sudo`, which without a terminal works only with `SUDO_ASKPASS`.
* `osascript … with administrator privileges` shows the system's own password dialog and runs one command as root.

Requirements:
* The install happens when the user acts, and shows every step and its state.
* All questions come before any change; the steps then run unattended.
* The scripts stay the only place of install logic and still run without a window.

## Decision

The DMG holds only `Install XR Claw.app`, a Tauri window separate from `XR Claw.app` (the XR Claw Tray), signed ad hoc. The installer carries the tray, the scripts and the payload inside its bundle. It runs a system check, asks the configuration, then runs one script unattended with the answers as `XRCLAW_*` variables (the API key never on a command line); the script prints a line when a step starts, ends or fails, and the window draws its step list from those lines. Steps: system check, configuration, prerequisites with Homebrew, install XR Claw (administrator), create the OpenClaw VM, install OpenClaw in the VM, speech models, start the XR Claw Server, the headset (optional). The prerequisites step installs multipass with Homebrew too, through an askpass dialog for the password its package needs; the administrator step runs one root script through `osascript` for everything else that needs root (the app in Applications, shared folders, autostart, the XR Claw Server's plist of root's, firewall rule, VM passphrase file; the plist amended 2026-12-18, #445, so that starting the XR Claw Server needs no `sudo`, which the window cannot answer). Both steps are marked as needing an administrator. An existing installation is offered Update or Re-install by version; a newer one, or one of the per-account layout of 0.5.x, has to be uninstalled first. Update keeps the VM: it takes a multipass snapshot, updates OpenClaw in place and restores the snapshot if that fails. The tray no longer starts the installer; uninstalling moves to a menu entry of the tray (#407), and the installer has no Uninstall mode. After Cancel or a failure the script starts again from the first step, and every step skips what is already done.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Keep the Terminal script on first launch (ADR 0033) | Installs at an unexpected moment; no step list |
| A signed and notarized installer app or `.pkg` | Needs a Developer ID |
| `XR Claw.app` that is also the installer | The tray would carry the installer and payload forever, and a dragged app would still install at its first launch |
| Uninstall in the installer window, from the DMG or a copy kept on the Mac | Needs the DMG again, or a second copy of the installer (Spotlight lists apps in `/Library/Application Support`) |
| Back up OpenClaw's state, renew the VM and restore the backup on Update | Backup and restore code of our own; a snapshot rolls back the whole VM with multipass's own commands |
| Resume at the failed step (`--from-step`) | Run state to keep; the steps skip finished work anyway |
| One password field in the window for `sudo -A` | Asks for the password in a field of our own, which looks like phishing and holds a secret |
| multipass from Canonical's package, installed by the root script | One dialog only, but multipass would no longer be updated by Homebrew |

## Consequences
* Good: the install runs when the user opens the installer and shows every step; the tray stays small and holds no install logic; the scripts stay testable without the window.
* Bad: two password dialogs on a Mac without multipass (Homebrew's in the prerequisites step, the system's in the administrator step); "Open Anyway" stays necessary for the installer; two Tauri bundles to build.

## When to revisit
* When the project gets a Developer ID: sign and notarize the installer, or move to a `.pkg`.
* When multipass can be installed without a password.
