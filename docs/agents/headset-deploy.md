# Deploying to the headset (cable mode)

`tools/deploy-headset.sh` builds the headset app (`XRScene` as an Android APK for the Quest 3S), installs it and prepares the **cable mode** (see `GLOSSARY.md`): the headset reaches the XR Claw Server over the USB-C cable, through `adb reverse`. The XR Claw Server's components keep their `127.0.0.1` URLs and stay bound to loopback; no credentials are added to them. Wi-Fi mode (`./start-xr-claw-services.sh --wifi`, ADR 0032) also keeps all four backends on `127.0.0.1` and serves them through Caddy over HTTPS/WSS on port `18443` (`XRCLAW_HTTPS_PORT`) with a persistent local CA and Bearer token auth on all four services; see [the operations overview](../operations/README.md).

## Steps

1. **Laptop:** start the XR Claw Server, with its tunnel to the OpenClaw Server, with `./start-xr-claw-services.sh`. Add `--remote-browser` only when you test the Remote Browser: the build must also set `remoteBrowser` on the `WebPanel` prefab, and both are opt-in (ADR 0023); the Headset Browser needs nothing extra.
2. **Headset:** developer mode on, switched on and awake, USB-C cable in. Close Quest Link / the Meta Horizon app on the Mac if it holds the cable. The first time, accept "Allow USB debugging" in the headset. If the dialog never comes, reset the Mac's adb key (`~/.android/adbkey`, rename it and run `tools/adb.sh kill-server`). Check that the headset is there with `tools/adb.sh devices`: adb is not on the PATH, and `tools/adb.sh` runs the one from Unity's Android SDK with any adb arguments.
3. **`tools/deploy-headset.sh`.** It:
   - checks that exactly one headset is on adb (several: set `ANDROID_SERIAL`),
   - before it builds, stops when an Editor has the project open (it names the process ID and what started it: Unity Hub's Editor holds the project too) or when the XR Claw Server does not answer; a build takes minutes, so `--skip` is the way past the second check,
   - builds `Builds/XRClaw-dev-<version>.apk` in a Unity batch run (`HeadsetBuild.BuildDev`, the default; `--release` builds `Builds/XRClaw-<version>.apk` with `HeadsetBuild.Build`; about 6 minutes cold: run the script in the background), with `XRScene` as the only scene; the Build Settings still list `DesktopScene` for the Editor and the tests,
   - installs it with `adb install -r -g` (`-g` grants `RECORD_AUDIO`, which is otherwise missing on the first run), and raises the logcat buffer to 4 MiB (`adb logcat -G 4M`),
   - maps the headset's `127.0.0.1` ports `8080` (whisper), `8090` (voice analysis server), `8100` (TTS) and `18789` (OpenClaw Server) to the same ports on the XR Claw Server (`adb reverse`),
   - pushes the OpenClaw Server's token to `/sdcard/Android/data/de.hawkiel.xrclaw.dev/files/OpenClawToken.txt`, the app's `Application.persistentDataPath` (the folder of the app whose APK was installed, read from that APK: see "Package ids" below). The token is read from `OPENCLAW_GATEWAY_TOKEN` or `UserSettings/OpenClawToken.txt` and goes through a temporary file, not through a command line. `OpenClawClient.LoadToken` reads that file as its third source,
   - pushes `UserSettings/xrclaw.json` (see Settings file below) to the same folder, if the file exists,
   - checks every port twice: from the laptop (`curl`), and from the headset (a raw `GET /` through `nc` on the headset, so the answer proves the cable carries the whole way); then `GET /v1/models` with the token on the OpenClaw Server (HTTP 200). `404` on `:8090` and `501` on `:8100` are normal: both answer, neither has a `/` route. The script exits 1 when something does not answer,
   - starts the app, if the headset is awake.
4. **Headset:** if the script could not start the app (headset asleep, or the start timed out), put the headset on and open Library > Unknown Sources > XR Claw. `adb shell monkey` hangs while the headset is off, so the script does not try then.

Options: `tools/deploy-headset.sh --help` lists them; `--wifi <xr-claw-server-ip>` is described in the next sections. `--reinstall` deletes the app's data folder, so a headset-only `xrclaw.json` is lost, and the script stops when the uninstall fails (#135). `--release` builds the release APK, and `--package <id>` names the app when no APK is installed (see "Package ids").

## Package ids (#229)

The Android package id lives in one place, `Assets/Scripts/Editor/HeadsetBuild.cs`, and has two forms:

| Build | Package id | APK | Library tile | Agent (ADR 0026) |
|---|---|---|---|---|
| dev (default, `--dev`, `--patch`) | `de.hawkiel.xrclaw.dev` | `Builds/XRClaw-dev-<version>.apk` | `XR Claw dev <version>` | `openclaw/xrclaw-dev` |
| release (`--release`) | `de.hawkiel.xrclaw.v<major>_<minor>_<patch>` | `Builds/XRClaw-<version>.apk` | `XR Claw <version>` | `openclaw/xrclaw` |
| release v0.3.0, before #229 | `de.hawkiel.xrclaw` | — | `XR Claw v0.3.0` | `openclaw/xrclaw` |

- The dev id is what the tools use when no APK is installed: `--no-install`, `--patch`, and `tools/check-wifi.sh`. The APK's file name carries the full version, the one in the title bar and the library tile, so each version leaves its own file in `Builds/`; delete old ones by hand. `--no-build` installs the newest dev APK.
- A release build needs a `v<major>.<minor>.<patch>` version; without one it stops and says to tag the release first. One release line (`v0.4.0-rc1`, `v0.4.0`) keeps one install on the headset, so two releases can sit next to each other and next to the dev app.
- When a run installs an APK (a build, `--no-build`, or `--apk <file>`), the script reads the id from that APK with `aapt2 dump packagename`, not from the source. `aapt2` comes from the same Android SDK as adb (`tools/unity-env.sh` sets `AAPT2`; a missing binary or an unreadable APK stops the script).
- With no APK installed, `--package <id>` names the app; it is the way to push a token to a release app. `--apk` and `--package` together are rejected, and so is `--package` with an install step.
- The release `de.hawkiel.xrclaw` (v0.3.0) that was installed before #229 stays on the headset. Nothing rebuilds or uninstalls it; the first versioned id is `de.hawkiel.xrclaw.v0_4_0`.
- A patch carries the dev id, so it reaches the dev install only. To change a release app, build and install the release again.

## Fast iteration and development builds (#129)

Full IL2CPP batchmode builds take several minutes. Once an initial APK is installed on the headset, use incremental patching as the default for all C# script and minor asset changes:

1. **CLI / batchmode patching (default iteration command)**:
   - Run `tools/deploy-headset.sh --patch`.
   - Unity builds the patch with `HeadsetBuild.BuildPatch` (`BuildOptions.Development | BuildOptions.PatchPackage`, `Il2CppCodeGeneration.OptimizeSize`) and streams it directly to the attached headset.
   - Takes ~90–100s (versus ~165–300s cold build). Full APK reinstall is skipped, while `adb reverse` port mappings, OpenClaw Server tokens, and config checks are refreshed.

2. **Patching from an open Editor**:
   - Keep the project open in the Editor and choose **XR Claw > Patch headset APK (fast dev)**.
   - Then run `tools/deploy-headset.sh --no-build --no-install` to ensure reverse ports and tokens are refreshed.

3. **When to do a full APK build**:
   - Only on the very first install to a headset, after clean uninstalls (`--reinstall`), or after modifying Android package settings or native manifests.
   - For fast development full builds: `tools/deploy-headset.sh` (or `--dev` explicitly; IL2CPP size optimization).
   - For release builds: `tools/deploy-headset.sh --release` (or Editor menu **XR Claw > Build headset APK**), at a `vX.Y.Z` tag.
   - **App stops at `XR_SESSION_STATE_READY`:** a stale `Library/Bee/Android` cache (after a `PatchPackage` build, or after a branch merge or a long time since the last build, #275) can make a full `HeadsetBuild.BuildDev` APK hang there, before `XRScene` scripts run (`adb logcat -d -s Unity:I` ends at that line). After a launch, `tools/deploy-headset.sh` waits up to 20 s for the app's line `the scene has started` and fails with this fix when the log stops at `XR_SESSION_STATE_READY`. Clear `Library/Bee/Android` and the APK in `Builds/`, then run `tools/deploy-headset.sh --reinstall`. A copy of the main checkout's cache did the same in a new worktree, so `tools/worktree.sh` leaves it out: the first headset build of a worktree is cold (about 4 minutes).

## Starting a build from the terminal

`unity command editor invoke_menu --path "XR Claw/Patch headset APK (fast dev)"` runs the build inside the Pipeline server's request, which then waits for the main thread and gives up after 30 s: the Console gets `Failed to handle /api/exec request: Main thread operation timed out after 30000ms` (the build itself goes on and succeeds, in about 160 s for a patch). Every command sent while the build blocks the Editor times out with the same error, so do not poll `editor status` or `console` meanwhile; watch `Logs/Editor.log` for `[HeadsetBuild] Succeeded`. To avoid the error, schedule the build and return at once:

```
unity command script eval --code 'UnityEditor.EditorApplication.delayCall += HeadsetBuild.BuildPatch; return "scheduled";' --project-path "$PWD"
```

A patch build streams the patch to the headset by itself and leaves no APK; follow it with `tools/deploy-headset.sh --no-build --no-install`.

## Wi-Fi mode (#117, #339, #406)

`tools/deploy-headset.sh --wifi [<xr-claw-server-ip>]` prepares the headset for Wi-Fi mode (ADR 0032): the headset reaches the XR Claw Server over HTTPS/WSS on the network, with no cable needed after the install. First start the XR Claw Server in Wi-Fi mode on the laptop (`./start-xr-claw-services.sh --wifi`), so Caddy creates its persistent local CA under `~/.xrclaw/tls` (`XRCLAW_TLS_DIR`); the XR Claw Server address is the one of the laptop's Wi-Fi interface (`ipconfig getifaddr en0`), which the script reads itself when `--wifi` has no address (it stops with exit 2 when the laptop has no Wi-Fi address).

For a headset that already has its app, `tools/switch-mode.sh wifi|cable` (the XR Claw Tray's **Switch to … Mode…**, #456) switches the XR Claw Server and the XR Claw clients on the headset together, without a build; its header says what it changes.

Compared with cable mode the script:

- rejects an address that is not a dotted IPv4 address (`192.168.1.20`; no port, no hostname) before it calls adb or pushes anything,
- fails fast if the local CA certificate (`${XRCLAW_TLS_DIR:-$HOME/.xrclaw/tls}/caddy/pki/authorities/local/root.crt`, overridable via `XRCLAW_CA_FILE`) does not exist yet, telling you to start `./start-xr-claw-services.sh --wifi` first,
- skips `adb reverse`,
- writes `serviceHost` (and `httpsPort` when `XRCLAW_HTTPS_PORT` is non-default) into the `xrclaw.json` it pushes (see Settings file below): a copy of `UserSettings/xrclaw.json` with those keys set, or just those keys when the file does not exist. `UserSettings/xrclaw.json` itself stays as it is, so the Editor keeps `127.0.0.1`,
- pushes the local CA certificate to `/sdcard/Android/data/<package>/files/xrclaw-ca.crt` alongside `OpenClawToken.txt` and `xrclaw.json`,
- checks HTTPS + TLS trust from the laptop (`curl --cacert`) against `https://<ip>:<port>` (default `18443`) on all four Caddy prefixes (`/openclaw/v1/models` expecting `200`, plus `/whisper/`, `/voice/`, `/tts/` expecting a non-`401` HTTP answer with the Bearer token, and confirming unauthenticated `/whisper/` returns `401`), plus TCP reachability from the headset via `adb shell nc -z <ip> <port>`. The token is passed via a temporary header file, never on a command line. When a check fails, the script exits 1 and names `tools/check-wifi.sh --host <ip>` ([headset-debugging.md](headset-debugging.md), "Checking the Wi-Fi"), which tells why: not the same Wi-Fi, missing CA, Caddy not running, firewall, client isolation, or a VPN that hides the headset's subnet. The deploy script has no VPN guard of its own.

**The demo network** is HITLabNZ, with the laptop's VPN off (the VPN routes the headset's subnet into its tunnel and breaks the connection without a message, #109); a travel router is the fallback. Both devices must be on it before the script runs.

`--wifi --skip` pushes `serviceHost` (and `xrclaw-ca.crt`) and runs no network checks at all. Without `--wifi` the script is unchanged. The headset keeps the `serviceHost` of the last Wi-Fi deploy until a cable deploy pushes an `xrclaw.json` without it: with a `UserSettings/xrclaw.json` that has no `serviceHost`, the cable deploy does that; without that file, delete the key by hand or push an empty `{}`.

`tools/test/deploy-headset-wifi-test.sh` runs the script against a fake adb and fake curl. The script takes the token from `OPENCLAW_GATEWAY_TOKEN` before the token file: any harness that runs it sets that variable to a dummy, or the real token ends up in its logs.

## Building while an Editor has the project open

Unity batch mode cannot open a project that an Editor holds, which is the usual case in the main checkout. Build in the Editor with **XR Claw > Build development headset APK** (writes `Builds/XRClaw-dev-<version>.apk`; `--no-build` installs the newest one by default) or **XR Claw > Build headset APK** (the release, `Builds/XRClaw-<version>.apk`, which needs `--apk`), or **Patch headset APK (fast dev)**, then run `tools/deploy-headset.sh --no-build` (plus `--no-install` if patched). An agent builds in its worktree (`docs/agents/unity-tests.md`, "Branches and worktrees") with no Editor open on it.

The build sets the Android settings of #77 and #80 each time: the package id of the build (`de.hawkiel.xrclaw.dev`, or `de.hawkiel.xrclaw.vX_Y_Z` for a release, see "Package ids"), minimum API 32, IL2CPP, ARM64, Vulkan, HDR off on `Mobile_RPAsset`. Global cleartext HTTP permissions are not needed: Wi-Fi mode uses HTTPS/WSS with the pushed local CA (`xrclaw-ca.crt`, ADR 0032), and both cable mode (`127.0.0.1`) and the Headset Browser's workspace bridge use loopback. The build restores the previous package id, product name, bundle version and IL2CPP code generation afterwards; `ProjectSettings.asset` keeps the code generation as `Android: 0` (Optimize Speed). The build also rewrites some prefilter flags in `Mobile_RPAsset.asset` and a few other settings assets; leave them out of commits.

## Version (#122, #135)

Release by tagging a commit `v<major>.<minor>.<patch>`; until such a tag exists the version is the bare commit (`HeadsetBuild.GitVersion` has the details), and a release build stops because its package id needs the version. The build writes the version to `Assets/Resources/BuildVersion.json` (git ignores it, and the build deletes it afterwards), sets the Android package's `bundleVersion` (`versionName`), and sets the app's name (`productName`) in the headset's library tile: `XR Claw dev <version>` for a dev build, `XR Claw <version>` for a release. The status window's header, "XR Claw v0.2.0", reads it (`AppVersion`); in the Editor it asks git itself (`AppVersion.GitVersion`), so a dirty tree shows `-dirty`. No tracked project setting changes, so a build does not make the tree dirty. If Quest's launcher keeps showing the old tile name after an update, `--reinstall` may refresh it (not verified on the headset).

## Watching the app

- `tools/adb.sh <arguments>` runs adb from the Unity Android SDK (adb is not on the PATH), e.g. `tools/adb.sh devices`.
- `tools/headset-frame-stats.py [seconds]` records the compositor's per-second VrApi lines (90 s by default, the log goes to `tmp/headset-logs/`) and prints FPS, stale frames, tears and frame time as min, mean and max; `--from-file <log>` summarizes a saved log. Start the scenario first and keep the app in the foreground with the control bar closed: the compositor logs nothing otherwise, and the tool then says so. The headset runs at 72 Hz, which is enough for XR Claw (#212).
- The frame-stats tool ends with one line and exit code 1 when the headset is lost or the app is not running; the details (timeouts, which process is counted) are in the script's docstring (#345).
- Frame-rate check (#345): restart the headset first (an old session skews the numbers), open XR Claw and keep it in the foreground with the control bar closed. Record 30 s with no workspace item open, then 30 s with one item open and still, nothing else changed. Compare with the baseline in ADR 0020 and with the no-item run. `app ms` far below `frame ms` points at the GPU or the compositor, not the scripts. The drop with any open item is known, see #343.
- `adb logcat -s Unity:I` shows the app's log. The ring buffer is 256 KiB until the script has raised it, and the `VrApi` lines fill it every second, hence the filter.
- `adb reverse --list` shows the mappings; `adb reverse --remove-all` removes them. `adb` is in `/Applications/Unity/Hub/Editor/<version>/PlaybackEngines/AndroidPlayer/SDK/platform-tools/`, the version being the one in `ProjectSettings/ProjectVersion.txt` (`tools/unity-env.sh` finds it for the tools; `ADB` overrides).
- The mappings last until the cable is unplugged or the adb server restarts; run the script (`--no-build --no-launch`) again then.
- Nothing listens on the network in cable mode: it opens no port on the laptop's network interfaces. In Wi-Fi mode, only Caddy listens on the network (ADR 0032).

## Screenshots for a merge request

`tools/headset-screenshot.sh [count [seconds between shots]]` takes screenshots through Meta's capture service (`com.oculus.metacam`, intent `TAKE_SCREENSHOT`) and pulls them to `tmp/headset-screenshots/`. The headset must be worn and awake. A shot is the view the user has when it fires, with the passthrough room behind the windows, so:

- the user looks at the windows to show; `tools/headset-screenshot.sh 3 5` takes three shots five seconds apart, one per window or angle, and the best one is picked afterwards;
- the room, and anything readable on a screen in it, ends up in the picture: look at the shot before it leaves the machine (#212);
- `tools/mr-upload.sh <file>` uploads it and prints the Markdown for the merge request description (`docs/agents/issue-tracker.md`).

The Quest keeps the shots in `/sdcard/Oculus/Screenshots/` too.

## Not covered

- A device token limited to `operator.read` and `operator.write` (#109).
- Meta's hand-tracking features: they need their own feature setup, which the build does not do.

## Settings file (#130)

The XR Claw client reads `xrclaw.json` once at startup: on the headset from `/sdcard/Android/data/de.hawkiel.xrclaw.dev/files/` (where `tools/deploy-headset.sh` pushes `UserSettings/xrclaw.json`, which git does not track), in the Editor from `UserSettings/xrclaw.json`. Without the file, or with a broken one (one warning), the defaults apply.

```json
{ "logLevel": "LOG", "recordAudio": false, "serviceHost": "192.168.1.20" }
```

| Key | Values | Default | Effect |
|---|---|---|---|
| `logLevel` | `ERROR`, `WARN`, `LOG` | `WARN` | What `AppLog` writes: errors only, warnings too, or everything. The debugging output of #130 (microphone timings, state changes of the microphone and the turn) is at `LOG`. |
| `recordAudio` | `true`, `false` | `false` | Saves the microphone signal around a sleep and a wake as `mic-HHmmss-<reason>.wav` in the data folder (when and how many: summary of `MicrophoneTrace`). The files hold the user's voice and stay when the setting is turned off: leave it off unless debugging, and delete them afterwards. The XR Claw client warns at startup while it is on. |
| `environment` | `dev`, `demo` | the inspector's, Dev | The agent the client talks to: `openclaw/xrclaw-dev` or `openclaw/xrclaw` (#202, ADR 0026). Ignoring case; anything else (one warning): the default. A headset build writes its own environment into the build (a release `demo`, a dev build or patch `dev`, #203), which comes first, so the key changes the agent in the Editor only. |
| `serviceHost` | IPv4 address, digits and dots only | none (`127.0.0.1`) | The XR Claw Server address in Wi-Fi mode (#116, ADR 0032): rewrites the four loopback URLs to `https://` / `wss://` on `httpsPort` (default `18443`) under `/openclaw`, `/whisper`, `/voice`, `/tts`. Trimmed; no port, no hostname. Missing or invalid (one warning): cable mode, `127.0.0.1`. The recovery message of #103 names the address it tried. The deploy script sets it in Wi-Fi mode (`--wifi`, above). |
| `httpsPort` | integer `1`..`65535` | `18443` | HTTPS/WSS port of the XR Claw Server's Caddy reverse proxy in Wi-Fi mode (ADR 0032). Written automatically by `tools/deploy-headset.sh --wifi` and `tools/install-xr-claw-headset.sh` when `XRCLAW_HTTPS_PORT` is non-default. |

Application code logs through `AppLog.Error`, `AppLog.Warn` and `AppLog.Log`, not `Debug.Log`, so the level applies. Check `AppLog.LogEnabled` before building an expensive message.
