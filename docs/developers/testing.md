# Testing

The PlayMode tests in `Assets/Tests` (assembly `XRClaw.Tests`; scene-driven tests in `Assets/Tests/XR` and `Assets/Tests/Desktop`, assemblies `XRClaw.Tests.XR` and `XRClaw.Tests.Desktop`) need no server: they run against a fake HTTP server and a fake OpenClaw WebSocket (`FakeGateway`). The real microphone (`MicrophoneInput`) is not covered; tests hand over utterances through a fake.

## Run

| Where | How |
| --- | --- |
| Editor | **Window > General > Test Runner > PlayMode > Run All** |
| Terminal, project closed in the Editor | `unity test --mode PlayMode`: results in `test-results.xml` (`--output TestResults/<name>.xml`), exit code 0 when all pass |
| Terminal, headless, one class | `tools/test-headless.sh --filter <TestClass>` (about 40 s; all tests about 2 min) |

`WithoutToken_DoesNotConnect` is skipped while `UserSettings/OpenClawToken.txt` exists. More (worktrees, a headless Editor that stays open, UI captures): [Unity tests runbook](../agents/unity-tests.md).

## Pre-commit checks

Turn the hooks on once per clone: `git config core.hooksPath .githooks`. The pre-commit hook stops at the first failure:

| Changed | Check |
| --- | --- |
| C# under `Assets` | compile `<folder name>.slnx` (`XRClaw.slnx`, in a worktree `XRClaw-<branch>.slnx`) without the Editor, a few seconds; skipped without Unity's project files. New files are compiled through a temporary `Directory.Build.targets`. Also `tools/check-fake-null.sh`. |
| a deleted C# file | `tools/check-deleted-names.sh`: no doc still names its class |
| `start-xr-claw-services.sh`, `xr-claw-autostart.sh`, `tools/**.sh`, `xr-claw-server-package/*.sh` | syntax check, then in parallel every `tools/test/*-test.sh` that names a changed script or is changed itself. `XRCLAW_ALL_TESTS=1 git commit` runs all: do that before a merge request. `build-xr-claw-installer-test.sh` needs uv, and the network the first time (dmgbuild). |
| `tray/` | `node --test tray/*.test.mjs` |
| `openclaw-plugin/` | `npm test` |
| a USS stylesheet | `tools/check-uss.sh` |
| any `.md` | `tools/check-docs.sh`: every relative link and image resolves |
| any file | `tools/check-avoid-terms.sh`: no name uses a term GLOSSARY.md says to avoid |

## Knowledge graph

`graphify-out/` is a knowledge graph of the code for AI agents; it is not committed. `tools/worktree.sh` builds it in a new worktree; the post-commit hook (in the background) and the post-merge hook rebuild it. In a fresh clone, or for uncommitted changes: `graphify update .` (a few seconds, no API).
