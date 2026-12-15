# ADR 0012: Announce tool use with a holding remark that the agent marks in its streamed reply

* Status: Accepted; amended 2026-10-16: a plain sentence before a pause counts as the remark; amended 2026-10-19: the pause rule is dropped, the reply and its holding remarks are shown and spoken as they arrive; the marker was replaced on 2026-10-19 by ADR 0014: the remark is plain reply text
* Date: 2026-10-15

## Context
When the agent searches the web, the user waits 8 to 12 s after the waiting snippet in silence, without knowing why (#25). A person would say "hang on, let me check that online". The agent should do the same: a **holding remark**, spoken before it uses a tool that reaches outside (`web_search`, `web_fetch`, `x_search`), once per reply.

The client calls the OpenClaw Server's `POST /v1/chat/completions` without streaming and gets only the text after the last tool call. Probed on 2026-10-15 (OpenClaw 2026.9.8):
* With `"stream": true` the endpoint streams content deltas. Text the agent writes before a tool call arrives about 4 to 5 s after the request, the answer several seconds later, in the same stream. Nothing marks the boundary: one chunk id, one role delta, one `finish_reason`; the `\n\n` between them is attached to the first token of the answer.
* The OpenClaw Server's own tool calls are not part of either HTTP API. `/v1/responses` is disabled on our OpenClaw Server and, according to its source, would also put all text into one output item.
* The session history shows a tool call 1.7 to 2.7 s before the reply, while the tool already runs.
* The OpenClaw Server's WebSocket protocol has tool start and end events for clients that declare the `tool-events` capability.

Requirements:
* The remark comes as soon as the agent decides to use the tool, not shortly before the reply.
* It is in character and says what the agent checks.
* It is spoken only: not shown on the chat billboard, not part of the reply.

## Decision
**The client streams the chat completion, and the agent marks the holding remark in its own text.** Before the first outside tool of a reply, the agent writes exactly one marker, `[holding: Let me look up the weather in Kiel.]`, and nothing else (`agent/AGENTS.md`). The client speaks the remark as soon as the closing bracket arrives, after the waiting snippet if one is playing, and removes every such marker from the reply and from the last messages shown at the start. Only the first remark of a reply is spoken. The reply itself is handled as before, once it is complete (speaking it while it streams is #30).

**Amended 2026-10-16: a pause marks the remark too.** Probed after deploying the instructions, the agent often writes its remark as a plain sentence ("I'll check the weather in Christchurch.") at 2.5 to 3 s, with or without the marker after it, and then nothing for 5 to 25 s while the tool runs; the answer streams in one burst at the end. Spoken only with the complete reply, the remark came just before the answer. Now the first remark of a reply is the first marker, or the text that arrived before the first pause of 1.5 s once it ends with a full sentence, whichever comes first (`StreamedReply`). The answer shown and spoken is the text after the last pause, without markers: what the endpoint returns without streaming, the text after the last tool call. This also drops what the agent writes between tool calls about their results.

**Amended 2026-10-19: everything but markers is shown and spoken as it arrives (#30).** The reply is now spoken sentence by sentence while it streams. Whether text is a remark, text between tool calls or the answer was decided by the pauses that follow it, so only at the end of the stream; by then the text has been spoken. So the pause rule is dropped: all streamed text except markers is shown and spoken as it arrives (`StreamedReply`). An unmarked remark is simply the start of the reply, and what the agent writes between tool calls reaches the user. The holding remark also becomes part of the reply, shown on the chat billboard like the rest of the conversation, which drops the requirement that it is spoken only: every `[holding: …]` marker is replaced by its remark, which is shown and spoken as soon as the closing bracket arrives, and the last messages shown at the start show it too. A `[user: …]` marker is held back from its `[` to its `]` and dropped.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| WebSocket protocol with tool events | Exact timing, but the client would be rewritten against a protocol we have not used, and the remark would have to be prerecorded or generated separately. |
| Poll the session history for tool calls during the request | The tool call shows up only 2 to 3 s before the reply. |
| `/v1/responses` with typed output items | Disabled on the OpenClaw Server, and it does not separate the text before a tool call from the answer either. |
| Prerecorded remarks played by the client | Always the same words, and the client still has to learn about the tool call (see above). |
| Treat streamed text before a pause as the remark, without a marker | Fragile; the client would know the remark has ended only when the answer starts. (Amended: with a timeout of 1.5 s it knows at the pause; now used next to the marker.) |
| A marker at the start of a line (`[holding] …`) | The line ends with the `\n\n` that comes with the answer, too late to speak the remark early. |

## Consequences
* Good: the remark comes when the agent decides to use the tool, in its own words.
* Good: no new protocol; the client only reads the same endpoint as a stream.
* Good: the marker is the same kind of line as `[conversation start: …]` and `[user: …]`.
* Bad: whether a remark comes depends on the agent following `AGENTS.md`; the client cannot check that a tool really ran.
* Bad: text the agent writes before a tool call without the marker now reaches the user at the start of the reply. Without streaming it was dropped.
* Bad: the remark stays in the agent session as the agent's own words, so every reader of the session history has to remove the marker.

* Bad (amendment): a reply that pauses for 1.5 s without a tool call, e.g. when the LLM stalls, loses its beginning: it is spoken early as a remark and not shown. (No longer applies since the amendment of 2026-10-19.)
* Bad (amendment 2026-10-19): what the agent writes between tool calls about their results is shown and spoken.
* Good (amendment 2026-10-19): marked or not, the remark is treated the same way, as the start of the reply.

## When to revisit
* The agent often forgets the marker or writes unmarked text before tools: use the WebSocket tool events.
* The OpenClaw Server starts to separate the rounds in its HTTP stream, or enables `/v1/responses` with separate items.
