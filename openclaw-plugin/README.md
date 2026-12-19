# openclaw-plugin

The OpenClaw plugin `xrclaw`: the tools and HTTP routes that let Momo act in XR Claw ([ADR 0014](../docs/adr/0014-pass-cues-in-a-cue-line-and-signals-as-gateway-tool-calls.md), [ADR 0021](../docs/adr/0021-communicate-shared-workspace-through-gateway-plugin-and-cues.md)).

```mermaid
flowchart LR
    Agent[agent] -- tool calls --> Plugin[plugin xrclaw]
    Plugin -. calls appear in the session .-> WS[OpenClaw WebSocket] --> Client[XR Claw client]
    Client -- HTTPS in Wi-Fi mode, with the gateway token --> Plugin
    Plugin --- Files[(agent workspace files)]
```

The client reads tool calls from the agent session over the WebSocket (`OpenClawAgentSession`) and syncs workspace items and files over the routes.

## Tools

How and when the agent uses each: `agent/AGENTS.md`.

| Tool | Purpose |
| --- | --- |
| `report_user(name, consent)` | end an introduction: who is speaking, and whether to remember them |
| `report_emotion(category, intensity)` | how Momo feels before she speaks, so face, posture and voice change together |
| `report_lesson(state, language, level)` | a language lesson starts (`{state: "start", language, level}`) or ends (`{state: "end"}`); the client then names it in every cue |
| `gesture(name)` | a one-off head movement: `nod`, `shake`, `doubt`. Ignored while Emotional reaction is off. |
| `look()` | wait for the headset to post one still picture of the room; returns the image or "camera off" ([ADR 0025](../docs/adr/0025-take-looks-with-a-plugin-tool-that-waits-for-the-headset.md)) |
| `open_workspace_item(title, kind, source)` | check a workspace file or `https://` URL and open a new item (`revision: 1`) |
| `update_workspace_item(id, title?, source?)` | bump `revision` of an open item (file edited in place, or new title or source) |
| `close_workspace_item(id)` | remove an item from the manifest |
| `scroll_workspace_item(id, direction)` | scroll a note, code, text or web item up, down, to the top or bottom |
| `get_workspace_item_scroll(id)` | ask the client for an item's scroll position (at top, at bottom, progress) |
| `list_workspace_items()` | the manifest (`id`, `title`, `kind`, `source`, `revision`), after pruning deleted files |

## Routes

All but `/xrclaw/workspace/web/` need the OpenClaw Server's token.

| Route | Purpose |
| --- | --- |
| `GET /xrclaw/workspace` | the pruned manifest (`{ items: [...] }`), on connect and reconnect |
| `POST /xrclaw/workspace/items` | open an `https://` link the user clicked in a note as a website item, from `{title, source}` |
| `DELETE /xrclaw/workspace/items/:id` | remove an item the user closed, without starting an agent run |
| `POST /xrclaw/workspace/items/:id/tasks/:index` | tick or untick a task in a note, body `{ checked, revision }`; `409` when the note changed |
| `GET /xrclaw/workspace/files/<path>` | serve workspace files with `Content-Type`, `Range` support and path-traversal protection |
| `GET /xrclaw/workspace/web/<webKey>/<path>` | serve web items to the Remote Browser, which cannot send the token: the `webKey` in the path is the capability |
| `POST /xrclaw/workspace/scroll/<toolCallId>` | answer a waiting `get_workspace_item_scroll` with the item's scroll position |
| `POST /xrclaw/look/<toolCallId>` | answer a waiting `look`: an `image/jpeg` body or `{"state":"off"}`; size capped by `LOOK_MAX_BYTES` in `src/tools.ts` |

## Develop

```sh
cd openclaw-plugin
npm install --omit=peer --legacy-peer-deps
npm test
```

Keep `openclaw.plugin.json` in sync when you change the plugin's id, name or tools.

## Deploy

`tools/deploy-agent.sh` (see its header) copies this folder to `~/openclaw-plugins/xrclaw` on the OpenClaw Server, builds and tests it there against the installed OpenClaw, and reloads it with `--accept-capabilities`, so new routes need no manual reload.

### Installing or updating the tool allowlist on the OpenClaw Server

This changes the OpenClaw Server's configuration. Once, after the first `./tools/deploy-agent.sh --plugin openclaw/xrclaw-dev`, and whenever a tool is added. On the OpenClaw Server, with `~/.npm-global/bin` on `PATH`:

```sh
openclaw plugins install --link --force --accept-capabilities ~/openclaw-plugins/xrclaw
# Both agents' tool profiles and sandbox policies admit only the tools they name; the plugin's tools come from its manifest:
tools=$(node -p "JSON.stringify(require('$HOME/openclaw-plugins/xrclaw/openclaw.plugin.json').contracts.tools)")
for a in xrclaw xrclaw-dev; do
  openclaw config set agents.entries.$a.tools.alsoAllow "$(node -p "JSON.stringify(['group:web','group:runtime',...$tools])")" --strict-json
  openclaw config set agents.entries.$a.tools.sandbox.tools.alsoAllow "$(node -p "JSON.stringify(['group:web',...$tools])")" --strict-json
done
openclaw plugins inspect xrclaw --runtime    # Status: loaded, and the tools
```

The OpenClaw Server package's `install.sh` does this for you.
