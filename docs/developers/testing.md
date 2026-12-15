# Testing

The PlayMode tests live in `Assets/Tests` (assembly `XRClaw.Tests`; the scene-driven interaction tests are in `Assets/Tests/XR` and `Assets/Tests/Desktop`). They use a local fake HTTP server and a fake OpenClaw Server WebSocket (`FakeGateway`), so neither the OpenClaw Server, whisper, the voice analysis server nor the TTS server needs to be running. Reading the real microphone (`MicrophoneInput`) is not covered; the chat tests hand over utterances with a fake.

`WithoutToken_DoesNotConnect` is skipped when `UserSettings/OpenClawToken.txt` exists.

Agents run the tests through the open Editor as [docs/agents/unity-tests.md](../agents/unity-tests.md) describes; that runbook also covers worktrees, UI capture and editing scenes.

## In the Editor

Window → General → Test Runner → PlayMode → Run All

## From the command line

The project must not be open in the Editor.

```sh
unity test --mode PlayMode
```

Results are written to `test-results.xml` (use `--output TestResults/<name>.xml` for another location; both are git-ignored). Exit code `0` means all tests passed.

## Checks before a commit

A pre-commit hook (`.githooks/pre-commit`) runs these checks and stops the commit on the first failure:

* **C#**: whenever a commit changes a `.cs` or `.asmdef` file under `Assets`, it compiles the solution Unity generates (`dotnet build XRClaw.slnx`). It takes about 2 s, does not need the Editor, and needs the project files Unity generates; it skips the check when they are missing. New files Unity has not added to them yet are compiled through a temporary `Directory.Build.targets`.
* **Shell**: whenever a commit changes `start-xr-claw-services.sh` or a script under `tools/`, it checks the scripts' syntax and runs `tools/test/*-test.sh`.
* **Documentation**: whenever a commit changes a Markdown file, it runs `tools/check-docs.sh`, which fails on a relative link or image that does not resolve.

Two more hooks rebuild the knowledge graph (below): `.githooks/post-commit` after a commit, in the background, and `.githooks/post-merge` after a merge or a pull.

Turn the hooks on once per clone:

```sh
git config core.hooksPath .githooks
```

## The graphify graph

`graphify-out/` holds a knowledge graph of the code that agents query. It is not committed. `tools/worktree.sh` builds it in a new worktree; the git hooks keep it current. In a fresh clone, or for changes that are not committed, build it with `graphify update .` (a few seconds, no API).
