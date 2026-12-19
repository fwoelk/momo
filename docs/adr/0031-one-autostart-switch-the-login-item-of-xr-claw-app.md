# ADR 0031: Start everything at login through one switch, the Login Item of XR Claw.app

* Status: Proposed
* Date: 2026-12-16

## Context

`xr-claw-autostart.sh` (#392) installs a LaunchAgent with `RunAtLoad` and `KeepAlive` that starts `start-xr-claw-services.sh` at login. The XR Claw Tray (#394, `XR Claw.app`) adds an app that must start at login exactly when the services do, and that can pause and resume them.

Facts:
* macOS shows an app's Login Item under System Settings > General > Login Items; a LaunchAgent with `RunAtLoad` is a second, separate switch that the user cannot see there.
* launchd restarts a crashed start script because of `KeepAlive`; the start script supervises the services (#393).
* `xr-claw-autostart.sh enable` needs `sudo` for the firewall rules in Wi-Fi mode, so it runs in a Terminal.

Requirements:
* One place where the user decides whether XR Claw starts at login.
* The tray lives exactly as long as the intended session: from login or launch until Quit.
* A hand-started server (scripts, tests, parallel environments, ADR 0026) must not start a tray.

## Decision

The Login Item of `XR Claw.app` is the only autostart. At login the app starts, shows the tray and starts the services with `xr-claw-autostart.sh start`. launchd stays the owner of the start script and keeps `KeepAlive`, but the job loses `RunAtLoad`: it runs only when the app starts it. `xr-claw-autostart.sh enable` only installs the job and the firewall rules. Pause all and Quit stop the job, the Gateway and the VM; a pause is not saved, so the next login or launch starts everything. The scripts never start the tray; the tray adopts a server started by hand and does not control it.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Keep the LaunchAgent with `RunAtLoad` and add a Login Item for the tray | Two switches that can disagree: services at login with no tray, or the reverse |
| The app spawns the start script as a child, with no LaunchAgent | A crashed script is not restarted, and two owners compete when the server was started by hand |
| The start script opens the tray | Every test, worktree and second environment would open a tray; it would need a `--no-tray` flag |

## Consequences
* Good: One native switch in System Settings; launchd still supervises; scripts and tests stay free of UI.
* Bad: Existing users run `enable` once more to drop `RunAtLoad`; without the app, nothing starts at login; the app must show up under Login Items (checked 2026-12-16, amended: the installer adds the entry with System Events, so it is a plain Login Item; the app never registers itself, since a switch the user turned off in System Settings would come back at the next launch, and `install-xr-claw-server.sh` offers it instead of setting it silently; no Tauri autostart plugin).

Amendment (2026-12-16, #410): installed by the XR Claw Installer, `XR Claw.app` lies in Applications and the Login Item points there, not into a package folder. The app finds the scripts through the install folder that the installer records in `~/.xrclaw/install` (version, folder, app; one per line). Amendment (2026-12-16, #411): until the installer has set up both servers, the first line reads `installing <version>`, so the app opens the installer again after a setup that stopped.

Amendment (2026-12-17, #416, ADR 0034): for machine-wide installations, the per-account System Events Login Item is replaced by a machine-wide LaunchAgent at `/Library/LaunchAgents/de.haw-kiel.xr-claw-tray.plist` (`RunAtLoad: true`, `LimitLoadToSessionType: Aqua`) that opens `/Applications/XR Claw.app` for every macOS account at login. The `de.haw-kiel.xrclaw-server` service LaunchAgent (still without `RunAtLoad` and keeping `KeepAlive`) is generated once inside `/Library/Application Support/XRClaw/server/de.haw-kiel.xrclaw-server.plist` with zero per-account paths and bootstrapped/booted out per logged-in macOS account in `gui/$(id -u)` without `sudo`. The fixed install record moves to `/Library/Application Support/XRClaw/install`. Standalone and developer checkouts keep the per-account Login Item and `~/Library/LaunchAgents/` plist. Amendment (2026-12-18, #416): the shared plist belongs to `root:wheel`, since launchd refuses a plist of another account's; `enable` gives it to root with `sudo`. Amendment (2026-12-18, #445): the installer's administrator step gives it to root, and `enable` needs `sudo` only when the plist changes outside the installer. Amendment (2026-12-18, #456): `enable` asks for root once, before it changes anything (the firewall rules and the plist's owner together); with `XRCLAW_ADMIN_DIALOG=1` it asks in one macOS administrator dialog instead of `sudo`, so the XR Claw Tray's mode switch (`tools/switch-mode.sh`) runs it without a Terminal. The tray's first `enable` still opens Terminal.

## When to revisit
* When a Windows port needs another autostart mechanism.
