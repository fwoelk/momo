# ADR 0023: Render website items on the headset by default

* Status: Accepted (amended 2026-12-15 by [ADR 0032](0032-encrypt-wi-fi-mode-with-caddy-https-and-a-local-ca.md))
* Date: 2026-11-25

## Context

XRClaw pinned XRWebview `v0.2.0`, whose Panel had one backend: the Remote Browser, headless Chrome on the laptop reached through `adb reverse`. A website item therefore needed the USB cable and could not load in Wi-Fi mode (#214, #215).

XRWebview `v0.3.0` adds the Headset Browser, an Android WebView on the Quest, and selects it on the headset when `remoteBrowser` is false. In Unity Editor Play Mode the Panel still uses CDP.

## Decision

A website item renders with the Headset Browser by default, in cable mode and in Wi-Fi mode. The Remote Browser stays as an opt-in cable-mode fallback for debugging: a build sets `remoteBrowser` on XRClaw's `WebPanel` prefab, and `start-xr-claw-services.sh --remote-browser` starts Chrome. Without the flag the script does not start it, and in Wi-Fi mode the flag stops with a message because the debugging port must stay off the LAN (ADR 0017). The laptop is no longer part of the web path.

The `webKey` route stays unchanged (ADR 0021): a headset WebView also cannot send the OpenClaw Server bearer token on a navigation.

## Alternatives considered

| Option | Why not chosen |
|---|---|
| Keep the Remote Browser as the only backend (`v0.2.0`) | Website items need the cable and a running Chrome, and cannot work in Wi-Fi mode. |
| Headset Browser only, remove the Remote Browser path | Loses the laptop-side debugging view and removes a working package feature; keeping the fallback costs one prefab flag. |
| Choose the backend per website item | XRClaw shows one website item at a time and has one `WebPanel` prefab; a per-item switch adds UI with no use. |

## Consequences

* Good: a website item works in both modes without laptop Chrome, and the package renders the page at 1280 px/m instead of 720, which matches the Quest display density.
* Good: each Headset Browser Panel owns its own Android WebView, so multiple website items can stay open simultaneously on the headset; the Remote Browser remains single-item locally because its CDP backend shares one Chrome tab (amended 2026-12-04, #310).
* Good: Editor Play Mode is unchanged; the PlayMode tests keep using CDP with `useEditorChrome` off.
* Bad: originally the app needed broad cleartext HTTP (`usesCleartextTraffic`) for Wi-Fi WebView pages (`http://<xr-claw-server-ip>:18789`). [ADR 0032](0032-encrypt-wi-fi-mode-with-caddy-https-and-a-local-ca.md) replaces this: Wi-Fi mode now routes workspace HTML items through an in-app `127.0.0.1` loopback bridge that speaks verified HTTPS to Caddy on port `18443`, and `network_security_config.xml` restricts cleartext strictly to `127.0.0.1` / `localhost` (also used by cable mode `http://127.0.0.1:18789`).
* Bad: the Panel's default `maxViewport` (1920×1080) clamps the large website item at 1280 px/m, so `WebPanel` raises it to 1280×1280.
* Bad: page layout, text size and WebView behaviour differ from Chrome and need a check on the headset for every item size; the Remote Browser's device scale factor also changed (1.5), so the fallback needs the same check.
* Bad: the Headset Browser never reports `ConnectionState.Lost`, so the "start the Remote Browser" hint can only appear with the Remote Browser; a page load error is shown by the WebView.

## When to revisit

* The Headset Browser cannot render a page that matters (input, media, TLS, cleartext) on the Quest.
* XRClaw ships outside demos and the broad cleartext allowance becomes a risk.
* A second browser backend or a per-item backend choice gets a real use.
