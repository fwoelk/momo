# ADR 0032: Encrypt Wi-Fi mode with Caddy HTTPS, a local CA, and a Headset Browser loopback bridge

* Status: Accepted (supersedes the plaintext Wi-Fi transport and open speech-to-text trade-off of [ADR 0017](0017-open-the-laptop-services-to-the-demo-network-in-wi-fi-mode.md))
* Date: 2026-12-15

## Context

In Wi-Fi mode ([ADR 0017](0017-open-the-laptop-services-to-the-demo-network-in-wi-fi-mode.md)), the XR Claw client on the headset talks to the XR Claw Server over plain HTTP and unencrypted WebSockets across the demo network. Every utterance, transcript, voiceprint call, text-to-speech reply, workspace file, and the OpenClaw Server's operator Bearer token travels in cleartext over Wi-Fi. In addition, `whisper-server` listens on `0.0.0.0` without credentials, and the headset build globally allows cleartext HTTP for both `UnityWebRequest` (`insecureHttpOption: AlwaysAllowed`) and the Headset Browser (`usesCleartextTraffic="true"`).

Facts from #339:
* The XR Claw Server runs on a macOS laptop as a normal user (by hand or via `xr-claw-autostart.sh` and the XR Claw Tray, [ADR 0031](0031-one-autostart-switch-the-login-item-of-xr-claw-app.md)). It must work completely offline at demos with no domain registration, no DNS setup, and no root privileges.
* The laptop's Wi-Fi IP changes from network to network (lab Wi-Fi, conference Wi-Fi, travel router).
* Prebuilt GitHub release APKs ([ADR 0030](0030-hand-the-gateway-to-other-sites-as-install-script-and-config-template.md)) cannot bake a per-laptop CA certificate into the Android manifest at build time, and the Headset Browser (Android WebView) does not trust an app-local CA file without manual Quest certificate installation.
* Android allows cleartext HTTP to `127.0.0.1` without global cleartext permissions, so Cable mode (`adb reverse` on `127.0.0.1`) and an in-app loopback bridge need no global cleartext allowance.

Requirements:
* Encrypt all Wi-Fi mode traffic (HTTP and WebSockets) between the XR Claw client and the XR Claw Server with TLS, failing closed on any certificate error.
* Keep speech-to-text, the voice analysis server, the TTS server, and the OpenClaw Server SSH tunnel bound strictly to `127.0.0.1`, even in Wi-Fi mode, and enforce the OpenClaw Server Bearer token on speech-to-text as well.
* Keep one stable local CA per XR Claw Server installation while automatically issuing leaf certificates for the laptop's current Wi-Fi IP when the IP changes.
* Keep Cable mode and Unity Editor Play Mode on plain loopback HTTP unchanged.
* Remove global cleartext HTTP allowances from headset builds while keeping workspace `.html` website items working in the Headset Browser.

## Decision

In Wi-Fi mode, `start-xr-claw-services.sh --wifi` keeps all four components (the OpenClaw Server SSH tunnel on `18789`, `whisper-server` on `8080`, the voice analysis server on `8090`, and the TTS server on `8100`) bound strictly to `127.0.0.1`, and supervises **Caddy** as a single HTTPS/WSS reverse proxy running as a normal user on default port `18443` (overridable via `XRCLAW_HTTPS_PORT` on the XR Claw Server and `httpsPort` in the Settings file on the XR Claw client).

Caddy uses its built-in internal PKI (`tls internal`) with a dedicated data directory (`XRCLAW_TLS_DIR`, default `~/.xrclaw/tls`) so each XR Claw Server installation has a persistent local CA (`~/.xrclaw/tls/caddy/pki/authorities/local/root.crt`) isolated from any other Caddy instance on the machine. Caddy's admin API and HTTP redirect listener are disabled (`admin off`, `auto_https disable_redirects`) so it never needs privileged ports or collides on port `2019`. In the supervision loop, `start-xr-claw-services.sh` restarts Caddy if it exits or stops answering, and detects Wi-Fi IP changes, regenerating the Caddyfile and restarting Caddy so the leaf certificate's IP SAN updates for the new address.

All four components are routed behind the single HTTPS port by path prefix, stripping each prefix before forwarding to loopback, with `404` for unmatched paths:
* `/openclaw` and `/openclaw/*` -> `127.0.0.1:18789` (HTTP and WebSocket upgrades)
* `/whisper` and `/whisper/*` -> `127.0.0.1:8080` (Caddy enforces `Authorization: Bearer <token>` on every request via environment placeholder, returning `401` when missing or invalid)
* `/voice` and `/voice/*` -> `127.0.0.1:8090` (voice analysis server also keeps `--require-token` as defense-in-depth)
* `/tts` and `/tts/*` -> `127.0.0.1:8100` (TTS server also keeps `--require-token` as defense-in-depth)

Because only Caddy listens on non-loopback in Wi-Fi mode, `xr-claw-autostart.sh` authorizes only `caddy` in the macOS firewall, and `install-xr-claw-server.sh` installs `caddy` via Homebrew alongside `whisper-cpp` and `uv`.

On the headset side, `tools/deploy-headset.sh --wifi` and `tools/install-xr-claw-headset.sh` push the local CA certificate (`xrclaw-ca.crt`) to the app's persistent data directory alongside `OpenClawToken.txt` and `xrclaw.json`. The XR Claw client validates server certificates in C# (for both `UnityWebRequest` and `ClientWebSocket`) against `xrclaw-ca.crt` as well as standard system CAs, failing closed on any mismatch. For workspace `.html` website items in Wi-Fi mode, the XR Claw client runs a lightweight in-app loopback HTTP bridge on `127.0.0.1` that forwards only workspace web routes over the client's pinned HTTPS stack, allowing the Headset Browser to load pages and relative assets while removing global cleartext HTTP permissions (`AndroidCleartextManifest.cs` and `insecureHttpOption: AlwaysAllowed`) from headset builds.

Cable mode (`start-xr-claw-services.sh` without `--wifi`) starts no Caddy and remains unchanged.

## Alternatives considered

| Option | Why not chosen |
|---|---|
| Public CA (Let's Encrypt) with dynamic DNS | Requires internet access, a domain, and DNS setup; breaks offline demos and self-contained release packages. |
| VPN overlay (Tailscale / WireGuard) | Requires installing and logging into a third-party VPN app on the Quest headset and breaks offline lab demos. |
| Bind Caddy to port 443 or 8443 | Port 443 needs root privileges on macOS; port 8443 frequently collides with local developer tools. Port 18443 is non-privileged, low-collision, and configurable. |
| Bake the CA into the APK via `network_security_config` | Breaks prebuilt release APKs: every laptop installation has its own CA, so users would have to rebuild the APK per laptop. |
| Manual Quest system/user CA installation for the Headset Browser | Extra manual headset steps per laptop and fragile across Quest OS updates; the in-app loopback bridge keeps deployment one command. |
| Four separate TLS ports instead of path prefixes | Requires four firewall/port checks and four listener blocks; a single port with path prefixes is simpler to configure behind restrictive VLANs. |

## Consequences

* Good: All Wi-Fi mode traffic (audio, transcripts, voiceprints, TTS, workspace files, and the OpenClaw Server token) is encrypted in transit with TLS/WSS.
* Good: `whisper-server` is no longer exposed unauthenticated on the network, and all four backends bind strictly to `127.0.0.1`.
* Good: Changing Wi-Fi networks does not require rebuilding the APK or re-pushing the CA: Caddy automatically issues a leaf certificate for the new IP under the same local CA.
* Good: Headset builds no longer allow global cleartext HTTP traffic.
* Good: Supporting standard system CAs alongside `xrclaw-ca.crt` keeps the client forward-compatible with a future public-CA deployment.
* Bad: Wi-Fi mode adds `caddy` as a Homebrew dependency on the laptop.
* Bad: The OpenClaw Server token is still a shared operator token (per-device scoped tokens remain separate).

## When to revisit

* When browser or smartphone clients connect directly to the XR Claw Server over a public domain with a publicly trusted CA.
* When the OpenClaw Server issues per-device scoped tokens instead of a shared operator token.
