# ADR 0021: Communicate the shared workspace through the OpenClaw plugin and cues

* Status: Accepted
* Date: 2026-11-19

## Context
As part of the shared workspace (#174), the `xrclaw` agent (Momo, running on the OpenClaw Server) and the XR Claw client (Unity, running on the headset) need a protocol to open, update, and close workspace items, transfer their files, and let the agent know what is currently in the shared workspace and which item the user points at or looks at (#178).

Prior decisions establish the channel constraints:
* Cues travel in a `cue:` JSON line at the top of each user message, and signals travel as `direct-only` tools of our OpenClaw plugin (`openclaw-plugin/`) read over the OpenClaw Server WebSocket (ADR 0014, ADR 0015).
* Both cable mode and Wi-Fi mode reach the OpenClaw Server through port 18789 with the OpenClaw Server bearer token (ADR 0017).
* Research in #176 showed that OpenClaw's built-in `MEDIA:` lines mix items into chat messages and fail for SVG and 3D (`.glb`) files, while `agents.workspace.get` is limited to small text (256 KiB) and raster images (5 MiB).
* The shared workspace belongs to the agent session (`GLOSSARY.md`), and the first version targets one headset while keeping a multi-headset shared workspace possible later (#174).

Requirements:
* Workspace items stay separate from chat messages and cover all content types (`markdown`, `code`, `text`, `image`, `video`, `audio`, `web`, `model3d`), even though v0.3.0 renders only a subset.
* The logical state of the shared workspace has one source of truth that can survive restarts and later be shared across headsets.
* User attention (pointing and looking) reflects what the user targeted while speaking, without adding tool round-trips or stale sensor reads.
* Closing an item in XR does not trigger an unsolicited spoken reply from the agent.

## Decision
**The OpenClaw plugin owns the workspace manifest.** `openclaw-plugin/` maintains the logical list of open workspace items (`id`, `title`, `kind`, `source`, `revision`) and persists it as a JSON file on the OpenClaw Server, pruning entries whose backing local file no longer exists on read. The XR Claw client owns per-headset spatial and ephemeral state (3D pose, size, world-pinned vs following, pointing and gaze). No 3D coordinates are sent to the `xrclaw` agent.

**Agent → XR Claw client actions are `direct-only` plugin tools read as WebSocket signals (ADR 0014).** `openclaw-plugin/` registers six tools:
* `open_workspace_item(title, kind, source)` — validates `source` (a workspace-relative path inside the `xrclaw` agent's workspace that exists on disk, or an `https://` URL) and rejects kinds not yet rendered by the XR Claw client with a clear error listing supported kinds; generates a unique readable slug `id` from `title` (e.g. `project-notes`, `project-notes-2`), sets `revision: 1`, persists the manifest, and returns the item record.
* `update_workspace_item(id, title?, source?)` — both `title` and `source` are optional so in-place file edits only need `id`; validates `source` if provided, increments `revision`, persists the manifest, and returns the updated record so the XR Claw client reloads the content.
* `close_workspace_item(id)` — removes the item from the manifest and acknowledges.
* `list_workspace_items()` — returns full manifest entries (including `kind` and backing `source` path/URL) so the agent can look up which file on disk to edit.
* `scroll_workspace_item(id, direction, pages?)` (amended 2026-12-04, #310) — fire-and-forget signal tool targeting any scrollable workspace item (`markdown`, `code`, `text`, `web`); validates `id` against the manifest and scrollable kinds, takes `direction` (`"up" | "down" | "top" | "bottom"`) and optional positive viewport-fraction `pages` (default `0.8`, ignored for `"top"`/`"bottom"`). XR Claw observes the tool call on `session.message` and scrolls the matching open item.
* `get_workspace_item_scroll(id)` (amended 2026-12-04, #310) — waiting tool following ADR 0025's wait-for-client pattern; validates `id` against the manifest and waits (~3 s) for a connected XR Claw client that has `id` open locally to POST `{ id, scrollable, atTop, atBottom, progress, scrollOffset, viewportHeight, contentHeight }` to `POST /xrclaw/workspace/scroll/<toolCallId>` (first POST wins; clients without `id` open stay silent; falls back to `"scroll position unavailable"` on timeout).

Every workspace item is backed by a reference (`source`: workspace file path or `https://` URL); tool calls never carry inline content blobs.

**Live synchronization trigger (amended 2026-11-20 — OpenClaw WebSocket wire behavior):** OpenClaw does not broadcast `session.message` frames for `role: "toolResult"`; instead it emits `agent` events on `stream: "item"` with `data.kind: "tool"`, `data.phase: "end"`, and `data.status: "completed"` (carrying `name` and `toolCallId`, without the tool's return payload). XR Claw listens for completed `open_workspace_item`, `update_workspace_item`, and `close_workspace_item` items on the subscribed agent session (regardless of which client started the run) and reconciles against `GET /xrclaw/workspace`. As a safety net when the agent deletes or moves a backing file via `exec` without calling `close_workspace_item`, XR Claw also reconciles on completed `exec` items whenever at least one workspace item is open, so the OpenClaw plugin's read-pruning closes orphaned items immediately.

```mermaid
sequenceDiagram
    participant User
    participant XRClaw
    participant Gateway as OpenClaw Server
    participant Agent
    participant Plugin

    User->>XRClaw: Speaks request with workspace item open
    XRClaw->>Gateway: Sends chat message with workspace cue
    Gateway->>Agent: Delivers user message and cue
    Agent->>Plugin: Calls workspace tool or exec
    Plugin->>Plugin: Validates and updates workspace manifest
    Gateway->>XRClaw: Emits agent item end completed signal
    XRClaw->>Plugin: Requests GET workspace manifest
    Plugin->>Plugin: Prunes missing local files
    Plugin-->>XRClaw: Returns authoritative manifest items
    XRClaw->>XRClaw: Opens reloads or closes local workspace items
```

**XR Claw client ↔ OpenClaw Server sync and file transfer use OpenClaw Server-authenticated HTTP routes in `openclaw-plugin/`.**
* `GET /xrclaw/workspace` — fetches the current workspace manifest on connect or reconnect.
* `DELETE /xrclaw/workspace/items/:id` — called when the user closes an item via its title bar; updates the manifest silently without triggering an agent run.
* `GET /xrclaw/workspace/files/<path>` — serves workspace files with OpenClaw Server token authentication and Range support (public `https://` URLs may also be fetched directly by the XR Claw client when appropriate).
* `GET /xrclaw/workspace/web/<webKey>/<path>` — serves the folder of a website item's `.html` file to the Panel's browser, Headset Browser or Remote Browser (amended 2026-11-24, #214; amended 2026-11-25, #251). No browser can send the OpenClaw Server token on a navigation, and the OpenClaw Server rejects it as a `?token=` query (checked: 401), so this route uses plugin authentication and the item's `webKey` is the capability: a random 128-bit value that the plugin creates when a `kind: "web"` item is backed by a workspace file, and that `GET /xrclaw/workspace` returns with that item (not to the agent). The key reaches only the folder of that `.html` file (the page's own relative links work), not the rest of the workspace, and stops working when the item is closed. A website item with an `https://` source needs no key. Multiple website items may coexist in the manifest (amended 2026-12-04, #310): XR Claw opens all of them on the Headset Browser and enforces a local-only single-item fallback (without deleting older items from the manifest) when using the Remote Browser.
* `POST /xrclaw/workspace/scroll/<toolCallId>` — OpenClaw Server-authenticated callback route for `get_workspace_item_scroll` (amended 2026-12-04, #310); accepts a client's scroll-state JSON payload for a pending query (first POST wins).
* `POST /xrclaw/workspace/items/:id/tasks/:index` (amended 2026-12-07, #342) — the user ticks or unticks a task item (`- [ ] text`) of a `markdown` item by clicking it. Body `{ "checked": boolean, "revision": number }`; `:index` is the zero-based position among the file's task items in document order, found by a line scanner (`openclaw-plugin/src/tasks.ts`) that skips fenced and indented code and is kept in line with the headset's Markdig by a shared fixture (`openclaw-plugin/test/fixtures/markdown-tasks.json`, asserted on both sides). The plugin rewrites only the character between the brackets of the workspace file (line endings untouched, written through a temporary file and a rename), increments `revision` and answers `{ "item": <record> }`; the client adopts the new revision without downloading the file again. It answers `409` when `revision` is not the manifest's (the client reloads the note and tells the user it was outdated), `404` for an unknown item or index and `400` for a body that is not as above, a URL source or a kind other than `markdown`. Like the close route it runs silently: no cue, no agent run; the agent sees the new state when it next reads the file. **This is the first route through which the plugin changes a workspace file on the user's behalf**; the agent was the only writer before. Alternatives: a visual-only toggle (lost when the note reloads, invisible to the agent) and a cue that makes the agent edit the file (the box flips only after the agent answers).

**XR Claw client → agent awareness travels in the `cue:` line (ADR 0014).** The XR Claw client adds three optional fields to the cue JSON of user messages (each omitted when empty/none):
* `workspace`: compact `[{"id":"...","title":"..."}]` list of currently open items.
* `pointing_at`: `id` of the workspace item the user pointed at (ray or poke) during the utterance.
* `looking_at`: `id` of the workspace item the user looked at (gaze) during the utterance.

The XR Claw client captures `pointing_at` and `looking_at` while speech is active, latching a target once it dwells continuously for at least 0.25 s (amended 2026-11-20, #224) so brief sweeps do not latch while deliberate targets survive hand-drop or gaze shift before transcription finishes. Pointing takes precedence over looking when both are present.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Built-in `MEDIA:` lines in replies | Mixes workspace items into chat messages and fails for SVG and `.glb` (#176). |
| Built-in `agents.workspace.get` over WebSocket | Limited to 256 KiB text and 5 MiB raster images; no video, audio, or 3D models (#176). |
| Unity as sole source of truth with stateless plugin tools | Duplicates state across future headsets, cannot validate item IDs at the OpenClaw Server, and loses manifest state on app restart. |
| Single upsert tool (`show_workspace_item`) | Blurs spawning a new item vs refreshing an existing one and risks silently creating duplicates on a mistyped ID. |
| Inline `content` strings in tool calls | Bloats session history and tool-call JSON, splits text from binary delivery, and leaves no file on disk for later edits. |
| On-demand tool for pointing/gaze instead of cue fields | Reads stale sensor state after the user has lowered their hand and adds an extra tool round-trip. |
| Sending 3D poses/coordinates to the agent | Unneeded complexity for v0.3.0; titles plus `pointing_at` / `looking_at` cover user references. |

## Consequences
* Good: One uniform reference-based model across all content types, with immediate server-side path and kind validation before any signal reaches the XR Claw client.
* Good: OpenClaw Server-owned manifest keeps a future multi-headset workspace and app-restart persistence straightforward.
* Good: Compact cue summary avoids extra tool calls for simple references, while `list_workspace_items` keeps file paths out of every cue line.
* Good: Capturing `pointing_at` and `looking_at` during the utterance matches natural pointing while speaking.
* Bad: Adds a small persistent JSON manifest and three HTTP routes to `openclaw-plugin/` to maintain and deploy via `tools/deploy-agent.sh`.
* Bad: Multi-headset real-time sync of user-initiated closes will still need a push/broadcast event later when multiple headsets join one agent session.

## When to revisit
* A second headset joins the same agent session: add an OpenClaw Server broadcast event when `DELETE /xrclaw/workspace/items/:id` runs so other headsets close the item immediately.
* Users ask the agent to reason about spatial layout (e.g. "the one on my left" without pointing): add a coarse relative direction label to `workspace` entries in the cue line.
