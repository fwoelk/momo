# Publishing to GitHub

GitHub carries snapshots of `main`, not its history: `tools/publish-github.sh` commits the tree of `main` (minus `tools/github-exclude.txt`) onto the local branch `public`, one commit per run, and `--push` sends that branch to the remote `github` as its `main`. GitLab stays the source of truth; changes flow one way, and a GitHub pull request has to be applied to GitLab by hand.

```mermaid
flowchart LR
    GL[GitLab main] -->|read-tree into a temp index| F[snapshot tree]
    F -->|stop on a private pattern| S((stop))
    F -->|commit-tree if the tree is new, parent is the last public| P[branch public]
    P -->|push with --push| GH[GitHub main]
    GH -.->|a pull request is applied by hand| GL
```

```text
GitLab main -> snapshot tree -> branch public -> GitHub main
                 |  stops on a private pattern; an unchanged tree adds no commit
GitHub pull request -> applied to GitLab by hand (dashed path above)
```

- First time: `git remote add github git@github.com:<user>/<repo>.git`.
- After a release (or whenever `main` has something worth showing): `tools/publish-github.sh -m "v0.5.0" --push`. Without `--push` only `public` moves; inspect it with `git diff public~ public`.
- The script refuses to commit while the tree contains one of its `FORBIDDEN` patterns (the OpenClaw Server's address, the user's home path, token and key prefixes). Fix the file on `main` or exclude the path.
- It builds the commit with a temporary index, so the checkout and the current branch stay as they are, and it never forces a push.
- Tags are not pushed: they would point at GitLab commits. Create a GitHub release on the snapshot by hand (https://github.com/fwoelk/momo) and attach what the GitLab release carries: the DMG, the APK, the OpenClaw Server package of `dist/`, `tools/install-xr-claw-headset.sh` and `tools/uninstall-xr-claw-headset.sh` (docs/agents/release.md, steps 5 and 8).
