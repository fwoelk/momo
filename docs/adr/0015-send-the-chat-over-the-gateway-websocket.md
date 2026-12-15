# ADR 0015: Send the chat over the OpenClaw Server WebSocket

* Status: Accepted (supersedes "The chat stays on `POST /v1/chat/completions`" of ADR 0014)
* Date: 2026-10-20

## Context
Since ADR 0014, the XR Claw client talks to the OpenClaw Server on two connections: the chat goes over `POST /v1/chat/completions` with a streamed reply, and a WebSocket subscription to the agent session reports what the agent does and the `report_user` calls. A run started over HTTP cannot be reached while it runs, but overlapping input (#46) and interrupts (#44) need to reach it.

Probed on 2026-10-20 (OpenClaw 2026.9.8, sessions `xrclaw-probe-46` and `xrclaw-probe-49`, details in #49):
* `chat.send` with `queueMode: "steer"` never reaches an HTTP run: it waits until the run has ended, then the OpenClaw Server answers it in a new run, over the WebSocket only. `interrupt` against an HTTP run makes the OpenClaw Server repeat the whole old answer.
* Against a `chat.send` run, a steered message during a tool is seen by the next model call of the same run, and `interrupt` aborts it cleanly.
* `chat.send {sessionKey, message, idempotencyKey}` needs `operator.write`. The id becomes the `runId` of the run, which the acknowledgement returns and every `chat` and `agent` event of the run carries. The reply arrives as `chat` deltas when it is written: the text before a tool call, the holding remark, arrived 0.6 s before the tool started and 16 s before the final message.
* `chat.send` has no model field. `sessions.patch {key, model}` sets the LLM of the session (`operator.write`). It stays on the session for every client, and a model that cannot be reached makes its runs fail instead of falling back.
* `chat.history` (`operator.read`) returns the messages of the session in the shape of `sessions_history`.
* Slash commands in a message are run by the OpenClaw Server: an inline `/model …` after the cue line set the session's model, over `chat.send` and over the HTTP chat alike. `suppressCommandInterpretation`, which turns that off, needs `operator.admin`.

Requirements:
* A run of the agent can be reached while it runs (#44, #46).
* The holding remark is spoken while the tool runs, as fast as over HTTP.
* The turn stages, the streamed speech, the cue line and the restored last messages work as before.

## Decision
**The whole chat goes over the OpenClaw Server WebSocket.** `OpenClawAgentSession` connects as a local backend client with `operator.read` and `operator.write`, subscribes to the agent session, and keeps the connection while the application runs. The HTTP chat is removed.

**A message is a run of its own.** It is sent with `chat.send` and a new id, which is the run's id. Its reply streams into an `AgentReply` from that run's `chat` events (a delta appends, unless it brings the whole message or replaces the text; the final message, an error or an abort ends it) and its `agent` events (the run started, which tools run). Events of other runs don't change it.

**Only the new message is sent.** The OpenClaw Server keeps the agent session, so the XR Claw client keeps no history of its own; Clear only empties the chat panel.

**The last messages come from `chat.history`, and the LLM of the menu is set with `sessions.patch`**, at the start for the preselected model and whenever the menu changes.

**Slash commands stay as they were.** Turning them off needs `operator.admin`, which is far more than the chat needs, and the HTTP chat ran them too.

**Without the connection nothing can be sent.** A message waits while the connection is first made, and fails at once while it is lost; a reply that streams when the connection is lost fails. The connection is made again every 5 s.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Keep the chat on HTTP and only steer over the WebSocket | Steering never reaches an HTTP run, and an interrupt repeats the old answer. |
| Connect with `operator.admin` to turn off slash commands | Gives the XR Claw client every admin right on the OpenClaw Server, for a behaviour the HTTP chat had too. |
| Choose the LLM with `/model` in front of each message | Mixes commands into what the user said, and is stored in the session with every message. |
| Follow the reply in the `agent` assistant events | The docs make `chat` the display stream; using both would duplicate the text. The client asks the OpenClaw Server to leave the assistant text out of `agent` events (`chat-only-assistant-text`). |

## Consequences
* Good: a run can be reached while it runs, the base for #46 and #44.
* Good: one connection to the OpenClaw Server instead of two; the turn stages follow the run of the message itself, not any run that starts meanwhile.
* Good: no SSE parser and no history list in the client.
* Bad: the chat needs the WebSocket; without it the agent cannot be reached at all, while before only the Working stage was off.
* Bad: the client writes on the OpenClaw Server (`operator.write`), and the LLM choice of the menu now stays on the agent session for every client.
* Bad: a typed `/model …` or `/reset` in text mode is still run as a command.

## When to revisit
* The OpenClaw Server lets `operator.write` clients turn off slash commands, or the XR Claw client needs `operator.admin` anyway: set `suppressCommandInterpretation`.
* `chat.send` gets a model field: choose the LLM per message instead of on the session.
