# ADR 0016: Let the agent decide how to react to overlapping input

* Status: Accepted; amended 2026-10-21: worker sub-agents for long tools (#58) are dropped
* Date: 2026-10-21

## Context
With #46 the agent hears about overlapping input: a start cue, then the user's words. It is told to carry on unchanged. But the user may want something else now: stop, change the task, or ask something in between (#44). What they want depends on what they said and on what the agent is doing.

From the OpenClaw Server probe of 2026-10-20 (#49):
* A message steered into a `chat.send` run reaches the agent at its next model call, so only after a running tool has finished.
* Steered while the agent writes without a tool, it makes the agent write its answer a second time.
* `interrupt` aborts a run cleanly, but the text written so far is not stored in the agent session.

Requirements:
* The agent reacts to what the user said during its work, as a person would.
* Nothing the agent has written gets lost, and it does not repeat what was already spoken.
* A turn does not get slower when nobody speaks in between.

## Decision
**The agent decides by itself.** `agent/AGENTS.md` tells it how to react to the words of overlapping input, which it sees with the task and the results it has so far:
* carry on, adjusting the task to the words;
* drop the task and answer the new input;
* answer the new input first, then finish the task in the same reply;
* ask the user how to go on when unsure.

It ignores the start cue alone, and words that are not a request (backchannels like "mhm", talk to someone else, noise transcribed as words). When it changes course it says so briefly first; when it carries on it says nothing.

**The client never aborts a run because of overlapping input.**
* Words ready while a tool runs are steered into the run (#46).
* Words ready while the agent writes without a tool wait until the run ends, then go out as a normal message with `interrupted_after`, and are answered. The agent decides whether to drop the unspoken rest of its reply, say it later, or ask, and never repeats what was spoken.

Long tools that keep steered words waiting are to be moved to worker sub-agents (#58); then the agent itself decides whether to stop them.

**Amended 2026-10-21: no sub-agents for long tools (#58).** Probed on 2026-10-21 (OpenClaw 2026.9.8, probe sessions `xrclaw-probe-58`, `-58b`): `sessions_spawn` works without a config change, but a lookup through a sub-agent needs at least two more model calls than a direct one (the sub-agent calls the tool and sums up its result), and the answer comes back in a run the client did not start. That makes a lookup turn more than 1 s slower even when nobody speaks in between. It would gain little: `web_search` itself took 1.9 to 2.2 s, most of the silence is the model writing the answer after it. So steered words during a lookup wait only for the tool, about 2 s for `web_search`.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| A separate judging agent decides (#47) | A model call more before any reaction, and it knows less than the agent doing the work. |
| Always abort the run | Loses the written text, which is not stored, and a backchannel would cancel the work. |
| Abort the run when the words arrive without a tool | Same loss; the run usually ends within seconds once it writes. |
| Buffer the words until the next user message (#46 as designed) | The user is not answered until they speak again. |
| Pause and resume as a client mechanism | Everything stays in the agent session, so the agent can resume in the same or a later run by itself. |

## Consequences
* Good: the reaction fits what was said and what the agent was doing, in the agent's own words.
* Good: no new part in the client or on the OpenClaw Server; the rules live in `AGENTS.md`.
* Good: nothing written is lost, since no run is aborted.
* Bad: whether the agent reacts well depends on it following `AGENTS.md`.
* Bad: during a tool the words wait until it has finished, about 2 s for `web_search` (sub-agents, #58, were dropped in the amendment).
* Bad: words said while the agent writes are answered only after its reply has been written.

## When to revisit
* A tool often runs longer than about 5 s (e.g. `web_fetch`, not measured yet) and the wait annoys users: abort mid-tool, if the tool results of an aborted run stay in the session.
* The OpenClaw Server lets a steered message reach the run while it writes, without a second answer.
