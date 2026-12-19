# Browser

A **website item** is a [workspace item](../users/getting-started.md#websites-and-notes) that shows a web page. Its page is drawn by the Panel of the `de.haw-kiel.de.xrwebview` package, which has two backends:

| Backend | Where it runs | Used |
| --- | --- | --- |
| **Headset Browser** | an Android WebView per website item, on the Quest | on the headset, by default, in cable and Wi-Fi mode |
| **Remote Browser** | headless Chrome on the Mac, driven over the Chrome DevTools Protocol on port 9222 | in the editor's Play mode, and on the headset as an opt-in debugging fallback in cable mode |

Why the headset renders by default: [ADR 0023](../adr/0023-render-website-items-on-the-headset-by-default.md).

```mermaid
flowchart LR
    Agent[agent] -- open_workspace_item --> Plugin[plugin xrclaw]
    Plugin -- manifest --> Client[XR Claw Client]
    Client --> Item[website item]
    Item -- headset --> WV[Android WebView]
    Item -- editor --> CDP[headless Chrome on the Mac]
    WV --> Web[web page]
    CDP --> Web
```

## In the editor

Start the Remote Browser before Play mode; a website item connects when it is created, and shows a hint while Chrome is not reachable:

```sh
./start-xr-claw-services.sh --remote-browser     # with the other services, cable mode only
# or Chrome alone:
bash Library/PackageCache/de.haw-kiel.de.xrwebview@*/Scripts~/start-remote-browser.sh
```

The Remote Browser shares one Chrome tab, so the editor shows one website item at a time; the headset can keep several open. The port stays on `127.0.0.1` and is bridged to a headset only through `adb reverse`; in Wi-Fi mode the script refuses `--remote-browser`.

## Pages from the agent's workspace

An HTML file in the agent's workspace opens through the plugin route `/xrclaw/workspace/web/<webKey>/<path>`: the `webKey` is the capability, because a WebView cannot send the token on a navigation ([plugin](../../openclaw-plugin/README.md)). In Wi-Fi mode the Android WebView cannot trust XR Claw's local certificate authority, so `WorkspaceWebLoopbackBridge` serves those pages on `127.0.0.1` inside the app and fetches them over verified HTTPS.

## Code

| Class | Role |
| --- | --- |
| `WebContentView` | the Panel inside a website item: top bar (Back, Forward, Reload, address), title, the hint, scrolling for `scroll_workspace_item` |
| `WorkspaceSync` | opens, updates and closes items from the plugin's manifest; a link clicked in a note opens a new website item |
| `WorkspaceWebLoopbackBridge` | the Wi-Fi mode bridge for workspace pages |
| `WebPanel` prefab | the package Panel without its own toolbar and status bar; the item owns the pose |
