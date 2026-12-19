# ADR 0034: Install XR Claw machine-wide for all macOS accounts

* Status: Accepted
* Date: 2026-12-17

## Context

On a shared Mac (such as a lab or demo laptop), an administrator installs XR Claw once so that anyone logging into that Mac — including non-admin macOS accounts — can run demos and talk with Momo (#416). Previously, the XR Claw Installer (ADR 0033) placed scripts, configuration, secrets, the install record, voiceprints, the utterance log, the Caddy local CA (ADR 0032), downloaded models, caches, Multipass VM state, SSH keys, and login autostart (ADR 0031) inside the installing macOS account's home directory with single-user permissions. Switching to another macOS account broke autostart, could not read the Gateway token or models, failed Multipass and SSH authentication, lost voiceprints, and regenerated the Caddy local CA (breaking TLS verification on already-provisioned headsets).

Facts:
* Every local macOS account belongs to the `staff` group; macOS defaults new files to `umask 022` (not group-writable unless an inherited ACL grants write permission).
* OpenSSH refuses private keys that are readable by other accounts (mode must be `0600` inside the owning macOS account's `~/.ssh/`).
* Multipass authorizes client accounts via a shared passphrase (`multipass set local.passphrase` / `multipass authenticate`).
* On a shared lab or demo Mac, local macOS accounts are trusted with XR Claw's local secrets (Gateway token, Multipass passphrase, Caddy local CA), and only one macOS account is logged in at a time.

Requirements:
* An administrator installs or upgrades XR Claw once; any local macOS account (including non-admin accounts and accounts created later) can launch and control XR Claw from the menu bar without `sudo` or manual setup.
* Upgrades atomically replace versioned program files while preserving configuration, voiceprints, utterance log, TLS CA, models, and caches.
* Direct runs from a developer git checkout or worktree remain isolated in per-account home paths (`~/.xrclaw/`, `~/models/`, `UserSettings/`).

## Decision

Install XR Claw into a fixed machine-wide root (`/Library/Application Support/XRClaw/`, overridable via `XRCLAW_SYSTEM_DIR` for tests) split into six areas:

* `install` — fixed three-line install record (version, `server/` path, `XR Claw.app` path); admin-writable, world-readable (`0644`).
* `server/` — versioned scripts, helper tools, APK, OpenClaw Server package, and the shared service LaunchAgent (`de.haw-kiel.xrclaw-server.plist`); replaced atomically on every upgrade; admin-writable, world-readable.
* `config/` — `OpenClawSsh.txt`, `OpenClawToken.txt`, and `multipass-passphrase`; preserved on upgrade; admin-writable, `staff`-readable (`0640` for secrets).
* `data/` — `voiceprints.json`, `utterances.jsonl`, `tls/` (Caddy local CA and `Caddyfile`), `multipass-vm`, `held/`, and `xrclaw-server.log`; preserved on upgrade; `staff`-writable via inherited macOS ACLs.
* `models/` — downloaded Whisper and Silero VAD models; preserved on upgrade; admin-writable, `staff`-readable.
* `cache/` — shared `huggingface/`, `xrclaw-ecapa/`, and `uv/` (`UV_CACHE_DIR` and `UV_PYTHON_INSTALL_DIR`) caches; preserved on upgrade; `staff`-writable via inherited macOS ACLs.

Permissions and multi-account bootstrap:
* Assign shared directories to group `staff` and apply an inherited macOS ACL (`file_inherit,directory_inherit`) on `data/` and `cache/` during install and upgrade so files created under `umask 022` stay writable by any other macOS account.
* Generate a random Multipass passphrase once during install, configure it on Multipass, and store it in `config/multipass-passphrase` (preserved on upgrade). Before starting services, an idempotent per-account bootstrap (`tools/xrclaw-account-bootstrap.sh`) authenticates the current macOS account with Multipass, starts the `openclaw` VM if stopped, creates an owner-only `~/.ssh/xrclaw_ed25519` (`0600`), authorizes its public key in the VM via `multipass exec`, and writes `~/.ssh/config` and `~/.ssh/known_hosts`. For a remote OpenClaw Server without a local VM, it prints instructions to authorize the account's key remotely.
* Register login autostart via a machine-wide LaunchAgent (`/Library/LaunchAgents/de.haw-kiel.xr-claw-tray.plist`, `RunAtLoad: true`, `LimitLoadToSessionType: Aqua`, overridable via `XRCLAW_LAUNCH_AGENTS_DIR`) that opens `/Applications/XR Claw.app` for every macOS account. Generate the `de.haw-kiel.xrclaw-server` LaunchAgent once inside `server/` with zero per-account paths and no `RunAtLoad`; each logged-in macOS account bootstraps and boots out that shared plist in its own `gui/$(id -u)` domain without `sudo`.
* Resolve paths through a shared helper (`tools/xrclaw-paths.sh`) used by the server, installer, uninstaller, autostart, and headset scripts (and mirrored in XR Claw Tray and the Python servers): installed copies under `$XRCLAW_SYSTEM_DIR/server` resolve machine-wide paths, while developer checkouts keep per-account home defaults.
* Run `uninstall-xr-claw-server.sh` with administrator privileges to remove the machine-wide tray LaunchAgent, `XR Claw.app`, each selected machine-wide group, and the running administrator's own SSH entries while leaving other macOS accounts' home directories untouched.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Run the XR Claw Server as a root `LaunchDaemon` with a privileged IPC layer | Heavy security and architecture surface (IPC auth, root-owned Python/Caddy processes) to solve Fast User Switching, which is not needed on single-session demo Macs |
| Keep per-account `~/Library/LaunchAgents/` service plists generated silently by XR Claw Tray | Duplicates launchd definitions per account, complicates upgrades, and couples the tray state shell to plist generation |
| Share one SSH private key in `config/` with relaxed permissions | OpenSSH rejects private keys readable by other accounts |
| Prompt for an install folder and apply ACLs there | Arbitrary paths under `$HOME` are inaccessible to other macOS accounts and defeat predictable machine-wide discovery |

## Consequences
* Good: One administrator install serves every current and future macOS account without `sudo` at runtime; upgrades atomically swap `server/` without risking state; headsets stay paired across account switches; models and Python environments are downloaded once; developer checkouts remain isolated.
* Bad: Local macOS accounts share trust in local XR Claw secrets (Gateway token, Multipass passphrase, Caddy local CA); concurrent logged-in accounts (Fast User Switching) are not supported; uninstalling leaves per-account `~/.ssh/xrclaw_ed25519` keys in other macOS accounts (noted by the uninstaller).

Amendment (2026-12-18, #416, found on a real Mac): launchd loads a LaunchAgent only from a plist of root's or of the account's own, so `xr-claw-autostart.sh enable` gives the shared `server/de.haw-kiel.xrclaw-server.plist` to `root:wheel` (with `sudo`) and strips its ACL. "Admin-writable" means an inherited `group:admin` ACL on the install folder, `server/`, `config/` and `models/`, so every administrator, not only the one who installed XR Claw, can switch between cable and Wi-Fi mode and upgrade; the installer repeats a permission change with `sudo` where another account's files make it fail, and writes the token and SSH target beside the old ones and moves them. The account bootstrap waits up to a minute for macOS to allow its first connection to the VM (Local Network permission of `XR Claw.app`). The uninstaller, run with `sudo`, runs `brew` and `multipass` as the account that called `sudo`. Amended (2026-12-18, #445): the installer's administrator step (ADR 0035) writes that plist as `root:wheel`, mode 644, without the ACL, as `enable` would write it, so the installer needs no `sudo`; `enable` asks for `sudo` only when the plist it writes differs, as when the tray switches between cable and Wi-Fi mode (in Terminal). The machine-wide plist no longer carries `OPENCLAW_SSH`: the job reads `config/OpenClawSsh.txt`, so the plist does not depend on the VM, which comes after the administrator step.

## When to revisit
* When XR Claw must support concurrent logged-in macOS accounts (Fast User Switching) or untrusted local macOS accounts that may not share local secrets.

Amendment (2026-12-18, #445): the install record keeps its three lines and adds the answers that set up the OpenClaw Server, without the API key (`XRCLAW_MODEL_URL=<url>`, `XRCLAW_MODEL=<model>`), so the installer window fills in an Update or Re-install without the VM. Readers take lines 1 to 3 as before.
