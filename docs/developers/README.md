# Developers

XR Claw is three programs that talk over the network: the **XR Claw Client** (Unity, on the headset or in the editor), the **XR Claw Server** (speech and voice services on a Mac) and the **OpenClaw Server** (the agent runtime that runs Momo); how they talk: [Architecture](architecture.md).

| Part | Code | Read |
| --- | --- | --- |
| XR Claw Client | `Assets/Scripts`, `Assets/UI`, `Assets/Prefabs`, `Assets/Scenes` | [Architecture](architecture.md), [Pipeline](pipeline.md), [Windows](chat-windows.md), [Emotions](emotions.md), [Voice](tts.md), [Browser](browser.md) |
| XR Claw Server | `tools/`, `start-xr-claw-services.sh`, `tray/` | [Operations](../operations/README.md) |
| OpenClaw Server | `agent/` (persona core), `openclaw-plugin/` (tools and routes), `openclaw-server-package/` | [OpenClaw Server](../operations/openclaw-server.md), [plugin](../../openclaw-plugin/README.md) |

## Pages

| Page | Covers |
| --- | --- |
| [Setup](setup.md) | clone, open, run, repository layout, prefabs and scenes, headset builds |
| [Architecture](architecture.md) | the deployment, the four-stage interaction pipeline, one utterance step by step |
| [Pipeline](pipeline.md) | `Pipeline`, its queues and read models |
| [Windows](chat-windows.md) | `ConversationCoordinator` and the status, chat and settings windows |
| [Emotions](emotions.md) | the affect engine, the smiley, postures, emotion categories |
| [Voice](tts.md) | how the emotion becomes the TTS style instruction |
| [Browser](browser.md) | website items: Headset Browser and Remote Browser |
| [Testing](testing.md) | PlayMode tests and the pre-commit checks |

## Start here

Follow the [development loop](../../CONTRIBUTING.md#development-loop): [Setup](setup.md), [Architecture](architecture.md), the page of the part you change, [Testing](testing.md).

## Ideas that hold the code together

- **One plain C# pipeline.** `Pipeline` knows no Unity components; `MonoBehaviour`s stay thin and only wire it to the scene, so tests reach the logic without a scene.
- **One emotion.** Momo's emotion is one point in PAD space; face, posture and voice all show it, so they always agree.
- **The agent signals through tool calls.** Emotion, gestures and workspace items reach the client as tool calls in the agent session, not as text to parse.
- **Words and decisions are written down.** [GLOSSARY.md](../../GLOSSARY.md) names things; [ADRs](../adr/README.md) say why they are as they are.

## Coding with an agent

Most changes here are made with a coding agent (Claude Code, Codex or similar) and reviewed by a human.

- **[AGENTS.md](../../AGENTS.md)** is read by the agent at the start of every session. It holds the few rules that always apply (work in a worktree, never on `main`; Mermaid rules; check what is on the headset) and one line per task that points to its runbook in [`docs/agents/`](../agents/): tests, headset deploy, releases, the issue tracker, documentation. Add a runbook there and its line in AGENTS.md in the same change.
- **Skills:** the repo is set up for [Matt Pocock's skills](https://github.com/mattpocock/skills) (in Claude Code: the `mattpocock-skills` plugin). The ones used most are `/grilling` to settle a design before coding, `/tdd` for test-first work, `/code-review` before a merge request, and `/pr` for its description. Labels and the tracker they use: [triage labels](../agents/triage-labels.md), [issue tracker](../agents/issue-tracker.md).

A change from issue to merge request:

1. Create a worktree for the issue: `tools/worktree.sh feature/<issue>-<name>`. It clones `Library/` (no re-import) and the token, so the branch can build and test at once.
2. Start the agent in that folder and name the issue: "work on #123". It reads the issue with `glab issue view` and follows AGENTS.md.
3. Settle open design questions first (`/grilling`); the decisions go on the issue as a note.
4. Let it implement test-first; it runs the touched tests, then the full suite ([Testing](testing.md)).
5. Review with `/code-review` against [CODING_STANDARDS.md](../../CODING_STANDARDS.md) and the issue.
6. Push and open the merge request (GitLab's pull request) with `glab mr create`, its description written with `/pr`: what changes, decisions, and evidence (test output, screenshots via `tools/mr-upload.sh`).
7. After the merge: `git worktree remove ../XRClaw-<branch>`.
