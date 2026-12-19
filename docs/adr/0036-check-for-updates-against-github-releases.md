# ADR 0036: Check for updates against the GitHub releases, not the GitLab releases

* Status: Proposed
* Date: 2026-12-18

## Context

The XR Claw Tray's About submenu gets "Check for Updates…" (#407): it looks up the latest release, compares its version with its own, and downloads and opens the release's DMG, which then runs an Update. Every tray that ships keeps asking the place it was built to ask.

Facts:
* GitLab is the source of truth and carries every release, but the project is private and reachable over the HAW VPN only.
* GitHub (`fwoelk/momo`) carries snapshots of `main` and a release per version, made by hand with the files of the GitLab release (publish-github.md). Its latest release can be read without an account.

## Decision

The tray asks GitHub's latest release of `fwoelk/momo` and downloads its asset `XRClaw-v*.dmg`. A release is done only when the GitHub release carries the DMG.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| GitLab releases | Private and VPN only: users outside the HAW cannot reach them. |
| Open the release page only, no download | One more manual step; the issue asks for download and open. Kept as the fallback when the check or the download fails. |

## Consequences
* Good: works for every user without an account or VPN; the DMG the tray downloads carries no quarantine flag, so "Open Anyway" is not needed for it.
* Bad: a release with a DMG on GitLab but not on GitHub is invisible to the tray; the GitHub release step of release.md is no longer optional. GitHub's unauthenticated rate limit (60 requests an hour per address) applies.

## When to revisit
* The project moves its public home away from GitHub, or the GitHub repository is renamed (shipped trays keep asking the old one).
