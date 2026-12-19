# ADR 0017: Open the XR Claw Server to the demo network in Wi-Fi mode, protected by the OpenClaw Server token

* Status: Accepted, amended 2026-11-09: the voice server is now the voice analysis server (#158); amended 2026-11-25: the Headset Browser's WebView needs the cleartext allowance too (#251); plaintext Wi-Fi transport, `0.0.0.0` backend binds, open `whisper-server`, and global cleartext HTTP superseded 2026-12-15 by [ADR 0032](0032-encrypt-wi-fi-mode-with-caddy-https-and-a-local-ca.md) (#339)
* Date: 2026-11-02

## Context

The XR Claw client runs on the Quest 3S and the XR Claw Server stays on the laptop (ADR 0002). In cable mode the headset reaches it through `adb reverse` on `127.0.0.1`, and the XR Claw Server listens on loopback only. Wi-Fi mode (#109) lets the user move freely at demos, so the XR Claw Server has to be reachable on the network.

Facts from #109:
* whisper-server, the voice server and the TTS server listen on `127.0.0.1` by default; each has a `--host` option. None of them checks credentials.
* The voice server's `/users` endpoints list users, add voiceprints and delete a user's memory file on the OpenClaw Server over the tunnel's SSH connection.
* whisper-server is the third-party whisper.cpp binary and cannot check credentials; the voice server and the TTS server are our own code.
* The OpenClaw Server is reached through the XR Claw Server's SSH tunnel, bound to loopback; the OpenClaw Server sees every forwarded connection as coming from the XR Claw Server.
* HITLabNZ does not isolate clients. The laptop's VPN routes the headset's subnet into its tunnel and breaks the connection without any message.
* Android blocks cleartext traffic to anything but loopback.

Requirements:
* Cable mode and development keep working unchanged.
* A stranger on the demo network must not be able to read, add or delete users, or use the OpenClaw Server.

## Decision

In Wi-Fi mode, switched on by one option of `start-xr-claw-services.sh`, the three services start with `--host 0.0.0.0` and the SSH tunnel listens on `0.0.0.0:18789`. The voice server and the TTS server then require the OpenClaw Server token as a Bearer header. whisper-server stays open on the demo network. The XR Claw client on the headset connects directly to the XR Claw Server address, which the deploy script pushes as a file next to the token (`ServiceHost.txt`, default `127.0.0.1`). The headset build allows cleartext HTTP (`insecureHttpOption: AlwaysAllowed`). That option covers UnityWebRequest; the Headset Browser's WebView needs `usesCleartextTraffic` as well (amended 2026-11-25, #251). Without the option nothing changes: the XR Claw Server stays on loopback and needs no token.

The deploy script checks that the route to the headset runs through the Wi-Fi interface and stops otherwise; it does not change the laptop's routes.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Bind each service to the laptop's current Wi-Fi address | The address changes with every network; each demo would need a new setting. |
| Wireless adb with `adb reverse` | The mapping is lost when the connection drops, so the retry of #103 could not restore it. |
| Discovery by name (mDNS) | Whether Unity on the Quest resolves `.local` names is unverified. |
| A credential check on whisper-server too, through a proxy | New code and a new process for a service that only transcribes audio and stores nothing. |
| No credentials, rely on a network you control | The voice server's `/users` endpoints delete data; a mistake in the network choice would expose them. |
| A network security config limited to private address ranges | More configuration for a demo setup; can follow if the app ships outside demos. |

## Consequences
* Good: Cable mode and the tests are untouched; Wi-Fi mode is one option.
* Good: The users' data and the OpenClaw Server are behind the token, which is already on the headset.
* Bad: whisper-server is open to everyone on the demo network (accepted risk: someone can use its CPU).
* Bad: Binding to `0.0.0.0` also exposes the XR Claw Server on other interfaces of the laptop, such as a VPN.
* Bad: The headset build allows cleartext HTTP everywhere.
* Bad: The OpenClaw Server's shared token is a full operator token; anyone who has it and reaches the tunnel port gets operator access.

## When to revisit
* The app ships outside demos or runs on a network we do not control.
* The OpenClaw Server issues per-device tokens limited to `operator.read` and `operator.write` (#109).
* A service with data worth protecting joins the open ones.

**Amended 2026-11-09: renamed (#158).** The voice server is now called the voice analysis server (class `VoiceAnalysisServer`). The old wording in this record stays.
