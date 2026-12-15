# ADR 0014: Pass cues in a cue line and signals as OpenClaw Server tool calls read over the WebSocket

* Status: Accepted (replaces the holding-remark marker of ADR 0012); the chat over HTTP is superseded by ADR 0015
* Date: 2026-10-19

## Context
Besides what the user says and what the agent replies, the XR Claw client and the agent tell each other things nobody says: cues (who is speaking, that a conversation starts) and signals (who the user turned out to be after an introduction). Both travel as bracket markers inside the message text (#42):

* The client puts a prefix and a marker in front of the transcript: `[Anna] [conversation start: after 3 h] Hello`.
* The agent writes `[holding: …]` before an outside tool (ADR 0012) and ends an introduction with the line `[user: Anna, consent: yes]` (ADR 0010).
* The client filters the reply while it streams: text from a `[` is held back until its `]`, a holding marker is replaced by its remark, a user marker is parsed and dropped.

This is error-prone: after a session reset, `[conversation start: app started]` was shown and spoken (#40). Every reader of the session history has to remove markers, and whether a signal arrives depends on the agent writing exactly the right text. The agent's status (working, using a tool) is not available at all; the client sees only the streamed text.

Probed on 2026-10-19 (OpenClaw 2026.9.8, session `xrclaw-probe-42`):
* `/v1/chat/completions` honours client-defined `tools`: the agent calls them and continues once the client sends the result. But each round trip is a new agent turn, which the OpenClaw Server stores with a synthetic user message (`[Chat messages since your last reply - for context] …`).
* `system` and `developer` messages per request reach the agent for that request only; they are not stored in the session. Unknown request fields are silently dropped.
* The gateway WebSocket protocol (plain JSON frames, token auth; device identity can be left out on loopback, which our SSH tunnel is) has `agent` events with run status, lifecycle, tool start and end, and `sessions.messages.subscribe` for one session. It offers no custom event type a client could send into a session.
* An OpenClaw plugin can register tools that run on the OpenClaw Server (`api.registerTool`), add context to each prompt through hooks, and add gateway methods.

Requirements:
* Nothing the user sees or hears comes from filtering brackets out of text.
* Cues stay in the session history with the message they belong to: the agent's user memory depends on knowing who said what.
* Signals are structured and validated, not parsed from the agent's prose.
* The agent's status comes from what really happens, not from what the agent says it does.
* A turn must not get slower.

## Decision
**Cues go in a cue line.** The first line of every user message is `cue:` followed by one JSON object, e.g. `cue: {"speaker":"Anna","conversation_start":"after 3 h"}`, with the transcript on the next line. Only the client writes it, from its own data, so it is always well formed; it never shows or speaks it, and when it restores the last messages it strips exactly that first line. It is stored with the message, so the agent keeps knowing who said what. New cues are new fields.

**Signals are tool calls of an OpenClaw plugin, read over the WebSocket.** A plugin of ours (`openclaw-plugin/`, deployed by `tools/deploy-agent.sh`) adds the tool `report_user(name, consent)`, which runs on the OpenClaw Server and answers at once, so the turn goes on without a round trip to the client. Unity subscribes to the `xrclaw` session over the OpenClaw Server WebSocket and takes the report from the tool event.

**The agent's status comes from the OpenClaw Server's `agent` events** over the same subscription: a Working turn stage shows thinking (the run is active, no tool running), looking something up (an outside tool runs) or remembering (one of the agent's own tools runs).

**The holding remark loses its marker.** Since the amendment of ADR 0012 of 2026-10-19 everything the agent streams is shown and spoken as it arrives, so the marker only had to be unwrapped. The agent says its remark as plain text before the first outside tool.

**The chat stays on `POST /v1/chat/completions`** with streaming; the WebSocket is only read. It is optional for a turn: without it the Working stage is off and a missed user report means the person still arrives as unknown voice, so the agent reports again.

*Superseded on 2026-10-20 by [ADR 0015](0015-send-the-chat-over-the-gateway-websocket.md):* the whole chat goes over the WebSocket with `chat.send`, so the WebSocket is no longer optional. Cues and signals stay as decided here.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Client-defined tools on the HTTP API for signals | Every call costs a full extra agent turn and a synthetic user message in the session. |
| `system` messages per request for cues | Not stored in the session, so the agent forgets who said what. |
| Cues added by a plugin hook from state the client sets | Needs more OpenClaw Server code, and whether the cues land in the stored history is unverified. |
| WebSocket `system-event` for cues | Not kept across OpenClaw Server restarts; storage in the history is unverified. |
| A strict trailing signal line in the reply (`signal: {…}`) | The client would still parse the agent's prose. |
| The status as a signal written by the agent | An LLM can forget or misreport it; the OpenClaw Server knows it for certain. |
| The whole chat over the WebSocket (`chat.send`) | A bigger change than needed now; it pays off with interrupts (#44). |

## Consequences
* Good: no bracket filtering in the client; the cue line and the tool event are the only metadata, both in fixed formats.
* Good: the signal is validated against the tool's schema, and it does not slow down the turn.
* Good: the client shows what the agent is doing, from the OpenClaw Server.
* Good: the WebSocket subscription is the base for interrupts (#44); the cue line takes new cues such as the user's emotion without a new channel.
* Bad: two new parts to maintain: a TypeScript plugin on the OpenClaw Server and a WebSocket client in Unity. Enabling the plugin changes the OpenClaw Server's configuration.
* Bad: two connections to the OpenClaw Server, HTTP for the chat and the WebSocket for events, which can fail separately.
* Bad: whether a signal comes still depends on the agent calling the tool; and the cue line is still text the agent reads, so it can still repeat it.
* Bad: sessions from before the change contain the old markers.

## When to revisit
* The chat moves to the WebSocket (#44): send it with `chat.send` and drop the HTTP stream.
* The OpenClaw Server stores per-request system messages or offers custom session events: cues could leave the user message.
* Signals become frequent (e.g. the agent's emotion, #24): check that one plugin tool per signal still fits.
