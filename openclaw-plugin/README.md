# openclaw-plugin

The OpenClaw plugin `xrclaw`: tools and HTTP routes for the `xrclaw` agent and XR Claw shared workspace (ADR 0014, ADR 0021).
XR Claw reads tool signals from the agent session over the OpenClaw Server's WebSocket (`SessionEvents`) and syncs workspace
items and files over gateway-authenticated HTTP routes.

## Direct-only tools

| Tool | Purpose |
|---|---|
| `report_user(name, consent)` | Tell XR Claw who is speaking at the end of an introduction (`agent/AGENTS.md`, "Introductions") |
| `report_emotion(category, intensity)` | Tell XR Claw how Momo feels before the spoken reply, so that face, posture and voice change together (`agent/AGENTS.md`, "Emotions"; #247) |
| `report_lesson(state, language, level)` | Tell XR Claw that a language lesson starts (`{state: "start", language, level}`) or ends (`{state: "end"}`); XR Claw then states the lesson in every cue (`agent/AGENTS.md`, "Lessons"; #351) |
| `gesture(name)` | Make a one-off head movement in XR Claw: `nod`, `shake` or `doubt`; only the agent triggers it, and the client ignores it while Emotional reaction is Off (`agent/AGENTS.md`, "Emotions"; #7) |
| `look()` | Wait for XR Claw on the headset to post one still picture of the real room, and return it as image content, or "camera off" (ADR 0025) |
| `open_workspace_item(title, kind, source)` | Validate a workspace file or `https://` URL and open a new workspace item (`revision: 1`) |
| `update_workspace_item(id, title?, source?)` | Increment `revision` on an open item (in-place file edit or updated title/source) |
| `close_workspace_item(id)` | Remove an item from the workspace manifest |
| `list_workspace_items()` | Return full manifest entries (`id`, `title`, `kind`, `source`, `revision`) after pruning deleted local files |

## Gateway-authenticated HTTP routes

| Route | Purpose |
|---|---|
| `GET /xrclaw/workspace` | Fetch the pruned workspace manifest (`{ items: [...] }`) on connect or reconnect |
| `POST /xrclaw/workspace/items` | Open an `https://` URL as a website item from `{title, source}`, for a link the user clicked in a note (#341) |
| `DELETE /xrclaw/workspace/items/:id` | Silently remove an item closed by the user in XR without triggering an agent run |
| `POST /xrclaw/workspace/items/:id/tasks/:index` | Tick or untick a task item of a markdown note clicked by the user in XR, body `{ checked, revision }`; `409` when the note changed (#342) |
| `GET /xrclaw/workspace/files/<path>` | Serve workspace files with `Content-Type`, path-traversal protection, and HTTP `Range` support |
| `POST /xrclaw/look/<toolCallId>` | Answer a waiting `look` tool with a `image/jpeg` body, or JSON `{"state":"off"}`; larger bodies are refused (the cap is `LOOK_MAX_BYTES` in `src/tools.ts`, ADR 0025) |

## Testing locally

```sh
cd openclaw-plugin
npm install --omit=peer --legacy-peer-deps
npm test
```

## Deploying & installing on the OpenClaw Server

`tools/deploy-agent.sh` (see its header for when) copies this folder to `~/openclaw-plugins/xrclaw` on the OpenClaw Server,
builds and tests it there against OpenClaw on the OpenClaw Server, and reloads the plugin with `--accept-capabilities`, so new
routes need no reload by hand. Keep `openclaw.plugin.json` in sync when changing the plugin's id, name, or tools.

### Installing or updating the tool allowlist on the OpenClaw Server

This changes the OpenClaw Server's configuration. After the first `./tools/deploy-agent.sh --plugin openclaw/xrclaw-dev`, on the OpenClaw Server
(`PATH` needs `~/.npm-global/bin`):

```sh
openclaw plugins install --link --force --accept-capabilities ~/openclaw-plugins/xrclaw
# The tool profiles and sandbox policies of both agents admit only the tools they name:
for a in xrclaw xrclaw-dev; do
  openclaw config set agents.entries.$a.tools.alsoAllow '["group:web","group:runtime","report_user","report_emotion","report_lesson","gesture","open_workspace_item","update_workspace_item","close_workspace_item","list_workspace_items","look"]' --strict-json
  openclaw config set agents.entries.$a.tools.sandbox.tools.alsoAllow '["group:web","report_user","report_emotion","report_lesson","gesture","open_workspace_item","update_workspace_item","close_workspace_item","list_workspace_items","look"]' --strict-json
done
openclaw plugins inspect xrclaw --runtime
```
