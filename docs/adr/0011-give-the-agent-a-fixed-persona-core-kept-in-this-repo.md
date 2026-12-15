# ADR 0011: Give the agent a fixed persona core, kept in this repo

* Status: Accepted
* Date: 2026-10-15

## Context
The `xrclaw` agent runs on the OpenClaw Server with the workspace files of a general-purpose assistant: `SOUL.md` says "Skip filler", `USER.md` says "Always be brief", `IDENTITY.md` gives it the vibe "sharp, reliable", and `AGENTS.md` is OpenClaw's template with email checks and Discord formatting. `SOUL.md` ends with "This file is yours to evolve", and any user can talk the agent into changing it (tested 2026-10-15).

The research goal is an agent that is more relatable by understanding the user's emotions (ADR 0003). That needs a conversation partner with a character, who makes small talk (#14), is interested in the user (#15), and opens conversations itself (#16), not a terse assistant (#18).

Requirements:
* The character is the same in every session and every study, and its changes are reviewed: it is a variable of the research.
* Users cannot change who the agent is by asking.
* The agent may still grow: a character that never forms an opinion is not relatable.

## Decision
**The agent is a companion first.** It is called **Momo**, is open about being an AI, curious about people, warm, a little playful, and has its own likes, dislikes and moods. It is brief when the user asks for something to be done, and talks when the user wants to talk.

**The persona core lives in this repo**, in `agent/`, and a script copies it to the agent's workspace over the SSH tunnel, overwriting what is there. The repo owns `SOUL.md`, `IDENTITY.md` and `AGENTS.md`; the input contract that was in `TASK.md` is now part of `AGENTS.md`, because OpenClaw only puts files of certain names into the agent's context. The core tells the agent not to change these files.

**The agent may add to its persona only in `self/SOUL.md`**, in its workspace: what it has come to think, like or joke about. It holds nothing about users, which is user memory (ADR 0010). It is one file for all users, because Momo is one character. Where `self/SOUL.md` contradicts the core, the core wins. OpenClaw's bundled hook `bootstrap-extra-files`, enabled in the OpenClaw Server configuration with `paths: ["self/SOUL.md"]`, puts it into the agent's context with the core; the hook only loads files named like the core files, hence the folder.

**The agent owns the rest of the workspace**: `USER.md`, `MEMORY.md`, `memory/` and `self/SOUL.md`.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Keep the assistant persona, add small talk on request | The research goal needs a conversation partner; "skip filler" and small talk contradict each other. |
| Persona only in the OpenClaw Server workspace, evolved by the agent | Not reproducible between studies, unreviewed, and any user can rewrite it by asking. |
| Persona entirely fixed, nothing added by the agent | A character that cannot form opinions from its conversations feels static. |
| `self/SOUL.md` per user | Momo would become a different character for each user. |
| The repo owns only `SOUL.md` and `IDENTITY.md` | The assistant rules in OpenClaw's template `AGENTS.md` and the stale input contract in `TASK.md` would undercut the persona. |
| The agent reads its additions with its file tool when it needs them | Not reliably in context, and lost again when the session is compacted. |
| A second, assistant persona as a baseline for studies | Two sets of files to maintain; git history keeps the old assistant in case a study needs it. |

## Consequences
* Good: every session and study starts from the same, reviewed character.
* Good: users cannot rename or rewrite Momo by asking.
* Good: Momo can still grow, in a file that can be read, reset or reviewed.
* Bad: changes to the persona need a commit and a deploy; editing the workspace by hand is overwritten by the next deploy.
* Bad: `self/SOUL.md` is shared: what Momo learned from one user's conversations can show in its talk with another.
* Bad: nothing but the agent's care keeps it from editing the repo-owned files; the next deploy undoes such edits.

## When to revisit
* A study compares the companion with the assistant: add the assistant as a second persona core.
* `self/SOUL.md` drifts the character too far: review it regularly, or drop it.
