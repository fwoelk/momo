## Agent skills

Every file in `docs/agents/` is linked from this section: add the link here in the same change that adds a file there.

### Issue tracker

Issues and merge requests live in this repo's GitLab (gitlab.iue.haw-kiel.de/fwoelk/xr-claw), via the `glab` CLI. When a grilling session settles decisions, and before creating or updating an issue or merge request, see `docs/agents/issue-tracker.md`.

### Triage labels

The five default triage labels, unchanged: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Branches and worktrees

**Never edit files, switch branches, or commit directly on `main` (or in the main checkout).** Every agent change—code, persona core, or docs—goes on a feature branch in its own worktree (`tools/worktree.sh <branch> [base]`, also for docs-only work: its Library clone is instant, so the branch can still build and test), and lands via a GitLab merge request. See `docs/agents/unity-tests.md` ("Branches and worktrees") for details and cleanup steps.

### Tests

Running the PlayMode tests, checking the UI, or working on a feature branch: see `docs/agents/unity-tests.md`.

### UI Toolkit

Moving a window to UI Toolkit, or adding a UI Toolkit panel: see `docs/agents/ui-toolkit.md`.

### OpenClaw Server

Calling the OpenClaw Server, probing the agent, or changing the OpenClaw Server config: see `docs/agents/openclaw-server.md`.

### Headset

Building and installing the headset app, cable mode, Wi-Fi mode (no cable, `--wifi <xr-claw-server-ip>`), the token on the headset: see `docs/agents/headset-deploy.md`. For fast iteration, prefer patching from an open Editor (`XR Claw > Patch headset APK (fast dev)`, then `tools/deploy-headset.sh --no-build --no-install`) or batchmode patching (`tools/deploy-headset.sh --patch`) over cold full batch builds (#129).

The headset does not reach the XR Claw Server over Wi-Fi, passthrough is black, or the microphone or transcription fails on the headset: see `docs/agents/headset-debugging.md`.

### Releases

Cutting a release (changelog, tag, APK, GitLab release): see `docs/agents/release.md`.

### GitHub

Publishing a snapshot of `main` to GitHub (no history, one-way): see `docs/agents/publish-github.md`.

### Domain docs

Single-context: one `GLOSSARY.md` at the repo root and ADRs in `docs/adr/`. See `docs/agents/domain.md`.

### Documentation

Writing or changing a page for people (README, `docs/users/`, `docs/operations/`, `docs/developers/`, a package README), or changing behaviour one describes: see `docs/agents/documentation.md`.

### Diagrams

For Mermaid diagrams to render reliably on the first attempt across all chat and markdown viewers:
- Use `participant` instead of `actor`.
- Do not use `rect rgb(...)` or background shading containers.
- Do not use HTML tags (`<br/>`, `<span>`) in notes or labels.
- Do not use colons `:`, double dashes `--`, equals signs `=`, or quotation marks `"` inside message text.
- Attach `Note over` to a single participant only (e.g., `Note over PL:` rather than `Note over PL,GW:`).
- In chat explanations, provide an ASCII text diagram alongside or as a fallback so the flow is immediately readable in any UI.

### Implementation discipline

- **Inspect exact references first**: When asked to re-use or match geometry/behavior from an existing component (e.g. `HandleBelowStatusWindow.cs`, `TitleBarView.cs`), inspect the exact source values and formulas before writing C# rather than approximating.
- **Headset present?** `tools/adb.sh devices` (adb is not on the PATH; the wrapper finds Unity's). When it lists none, report the build status and wait for the user to connect the headset; leave `adb connect` to them.
- **Drop prototype HTML once approved**: Standalone HTML mockups are strictly for initial design exploration. Once approved, retire the mockup and iterate directly in C# and Unity tests.

## graphify

This project has a knowledge graph at graphify-out/ with god nodes, community structure, and cross-file relationships.

Rules:
- When graphify-out/graph.json exists, run `graphify query "<question>"` before your first grep, search or source-file read for a codebase question about how parts relate (a lookup of a file, type or setting you can already name goes straight to grep), and put this rule in every subagent prompt that explores code. Read raw files only for lines the graph or an earlier read already located. Use `graphify path "<A>" "<B>"` for relationships and `graphify explain "<concept>"` for focused concepts. These return a scoped subgraph, usually much smaller than GRAPH_REPORT.md or raw grep output.
- If graphify-out/wiki/index.md exists, use it for broad navigation instead of raw source browsing.
- Read graphify-out/GRAPH_REPORT.md only for broad architecture review or when query/path/explain do not surface enough context.
- graphify-out/ is not committed: `tools/worktree.sh` builds it, and the git hooks rebuild it after a commit (in the background) and after a merge. When it is missing, or before querying code you changed and have not committed, run `graphify update .` (AST-only, no API cost, a few seconds).
