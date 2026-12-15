# ADR 0025: Take looks with a plugin tool that waits for the headset

* Status: Accepted
* Date: 2026-12-01

## Context
The agent should be able to see what the user sees (#4): when it decides it needs to, it takes a look, a single still picture of the real room through the headset camera (`GLOSSARY.md`). The agent decides when to look, so the picture must be fetched from the headset in the middle of an agent run, and the run must wait for it.

Facts that shape the decision:
* XR Claw's OpenClaw plugin tools return at once; the XR Claw client learns of them by watching the OpenClaw Server WebSocket, and reads a tool's arguments from its start event (`report_emotion`, ADR 0014, ADR 0021). The plugin serves files to the headset over HTTP routes with OpenClaw Server auth, but has no upload route yet.
* An OpenClaw tool result may carry images (`AgentToolResult.content: (TextContent | ImageContent)[]`, with base64 `data` and `mimeType`). A stub `look` tool (branch `prototype/headset-camera-gateway`) showed that the default reply model reads such an image natively, and that a text-only model gets the look dropped and says it cannot read pictures.
* OpenClaw also lets a device join the OpenClaw Server as a **node** (`role: "node"`) that answers `camera.snap` for the built-in `nodes` agent tool. A spike (branch `prototype/headset-camera-gateway`) showed what that takes: an Ed25519 device identity, a second OpenClaw Server connection, pairing, `gateway.nodes.commands.allow: ["camera.snap"]` (a dangerous command, dropped silently without it) and the `nodes` tool for xrclaw. Any agent given the `nodes` tool could then take pictures through the headset, and the node cannot check who asked.
* The default reply model declares image input, and reads a picture sent to it correctly (#4, 2026-12-01).
* Unity's Meta OpenXR package (`com.unity.xr.meta-openxr` 2.7) reads the passthrough camera through AR Foundation's CPU image API, without the Meta XR SDK. A spike on the Quest 3S (branch `prototype/headset-camera-capture`) got a bright 1728 x 1728 picture of the left camera about 0.1 s after the camera started, and a look on demand in about 20 ms at half size. The camera checks `horizonos.permission.HEADSET_CAMERA` only when it starts.

Requirements:
* The agent run waits for the look, and the agent knows when there is no camera: the Camera setting is Off, the app is in text mode or off the headset, or no app is running.
* Only XR Claw's own agent session can make the headset take a picture.
* As little new machinery as will do (KISS, YAGNI).

## Decision
**The OpenClaw plugin gets a `look` tool that waits for the headset.** When the agent calls `look`, the XR Claw client on the headset sees the tool's `item` start event (`stream: "item"`, `kind: "tool"`, `name: "look"`) on the OpenClaw Server WebSocket, which reaches every client subscribed to the session, unlike the `stream: "tool"` start that carries arguments and goes only to the client that started the run. The headset takes a picture with AR Foundation's `ARCameraManager.TryAcquireLatestCpuImage`, encodes it as a half-size JPEG and posts it to a new plugin route under the tool call's id; with the Camera setting Off, or without a picture, it posts `off` there instead. The tool waits for that post, about 3 s, and returns the picture to the model as an image, or "camera off". The headset takes a picture only for a `look` call it sees in its own agent session. The part of the XR Claw client that answers looks gets the picture taking as a plain function, with no camera interface, so tests hand it a fake picture. On the OpenClaw Server, `look` goes into both xrclaw `alsoAllow` lists; `camera.snap` stays denied.

**Only the headset answers.** The XR Claw client answers looks only where it has a camera, on the headset; the Editor and the laptop stay silent, so they never race a headset on the same session. With no headset running, the tool gives up after its wait and answers "camera off".

**The cue line says whether the camera is on.** Every message's cue line (ADR 0014) carries `camera: "on"` or `"off"`: `on` only on the headset, with the Camera setting On, in voice mode. With `off` the agent does not call `look` and tells the user the camera is off; the tool description and the persona core say so (ADR 0011). So the usual cases without a camera need no tool call and no wait; the tool's own answer is the fallback. The agent looks only when what the user says gives it a reason, never unprompted. The agent can infer voice mode from `camera: "on"`; that is intended (`GLOSSARY.md`, Interaction mode).

**The reply model reads the look itself.** The OpenClaw Server's models that can read images declare image input, so the reply model gets the picture natively and can see details a description would leave out. The picture stays in the agent session as OpenClaw keeps images; the XR Claw client keeps no copy after the reply. With a text-only reply model the look is still taken, and the agent is told its model cannot read pictures, so it can tell the user to switch models; the model dropdown of the Settings window stays unrestricted, and marks each model's declared inputs (image, video) with an icon so the user can pick one that sees.

**The XR Claw client asks for the camera permission at start**, together with the microphone, before the AR camera starts. Without it, the headset answers looks with `off` until the next app start.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| The headset joins the OpenClaw Server as an OpenClaw node and answers `camera.snap` for the built-in `nodes` tool | Turns the headset into an OpenClaw Server-wide camera any agent with the `nodes` tool can use, without the node knowing who asked; needs a second connection, an Ed25519 identity that must survive reinstalls, pairing, and three OpenClaw Server config changes; gives the agent a generic tool instead of `look`. It would fit group conversations better (one node per headset). |
| A camera lease: the XR Claw client reports `on`/`off` to the plugin at start, on changes and as a heartbeat; the tool answers at once without a fresh `on` | A second route, state in the plugin, a timer and change detection in the XR Claw client, only to save the wait when no headset runs. The cue line tells the agent the same before it calls the tool. Simpler leases (reports on change only, `off` on pause and quit) keep the route and the state and still go stale after a crash; reading the OpenClaw Server's presence from the plugin is unconfirmed; a long poll is more code. |
| A `request_look` signal that returns at once, and a new message from the headset with the picture as a `chat.send` attachment | Every look breaks the reply into two agent runs, and the XR Claw client sends a message nobody said. |
| Attach a picture to every message, or stream video | Sends pictures nobody asked for, slows every reply and costs far more; the agent should decide when to look. |
| Hide the `look` tool when there is no camera | The agent could not tell the user why it cannot see. |
| Keep the reply model and let a separate model that reads images describe the look (media understanding) | The agent would know only a short description and need another look for every detail. |
| Meta XR SDK's `PassthroughCameraAccess`, or `WebCamTexture` | The CPU image works on the 3S with Unity's OpenXR packages only; neither is needed. |

## Consequences
* Good: only XR Claw's agent session can make the headset take a picture, and the headset itself enforces the Camera setting.
* Good: the agent has one tool with the meaning of a look; one new plugin route, no device identity, pairing, second connection or lease.
* Good: the agent sees the picture itself and can answer follow-up questions about it without another look.
* Bad: one plugin tool now waits for the client, unlike the signals of ADR 0014; the plugin owns the wait and the size limit.
* Bad: a look called without a running headset (a stale cue, a message from the Control UI) waits a few seconds before "camera off".
* Bad: every plugin deploy that changes routes needs `openclaw plugins reload xrclaw --accept-capabilities`; `tools/deploy-agent.sh` now carries the flag (#291, amended 2026-12-03).
* Bad: looks only work with a reply model that can read images, and kept pictures add input cost to later requests.
* Bad: the picture comes from the left physical camera, with a narrower field of view than passthrough. A permission granted after the start takes effect only at the next start.

## When to revisit
* When group conversations arrive: every headset sees the tool start, so the one of the user the agent answers must take the look.
* If the image replay cost of kept looks becomes too high.
* If the model calls `look` despite `camera: "off"` often enough for the wait to annoy.
