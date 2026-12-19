# Contributing

XR Claw is developed on the HAW Kiel GitLab; this GitHub repository is a one-way mirror of `main` snapshots ([how](docs/agents/publish-github.md)).

```mermaid
flowchart LR
    You[Your issue or PR on GitHub] --> M[Maintainer applies it on GitLab]
    M --> Main[main on GitLab]
    Main --> Snap[next snapshot on GitHub]
```

## Ways to help

- **Report a bug or idea**: open an issue with the version (title bar of the status window), what you did, what happened, and what you expected. Logs: `/Library/Application Support/XRClaw/data/xrclaw-server.log`.
- **Send a pull request**: one purpose per PR. For a larger change, open an issue first to agree on the approach.
- **Security issues**: never in public; see [SECURITY.md](SECURITY.md).

## Development loop

1. [Developer setup](docs/developers/setup.md): clone, hooks, run `DesktopScene`.
2. Read [Architecture](docs/developers/architecture.md) and the page for the part you change.
3. Write the test first where you can ([Testing](docs/developers/testing.md)); logic belongs in plain C# classes that tests reach without a scene.
4. Before the PR: all tests pass, and `XRCLAW_ALL_TESTS=1 git commit` runs every script test.

## Review

A change is reviewed against [CODING_STANDARDS.md](CODING_STANDARDS.md): [GLOSSARY.md](GLOSSARY.md) terms, ADRs cited and amended, thin `MonoBehaviour`s, docs updated with the behaviour they describe, one-sentence commit subjects ending with the issue.

## Licence of contributions

No contributor agreement. A contribution is under the licence of the file it changes: Apache 2.0 for code (section 5 of the licence), CC BY 4.0 for the content listed in [LICENSE-CONTENT.md](LICENSE-CONTENT.md).

[Code of Conduct](CODE_OF_CONDUCT.md).
