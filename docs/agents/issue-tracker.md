# Issue tracker: GitLab

Issues and specs for this repo live as GitLab issues. Use the [`glab`](https://gitlab.com/gitlab-org/cli) CLI for all operations.

## Conventions

- **Create an issue**: `glab issue create --title "..." --description "..."`. Use a heredoc for multi-line descriptions. Pass `--description -` to open an editor.
- **Read an issue**: `glab issue view <number> --comments`. Use `-F json` for machine-readable output.
- **List issues**: `glab issue list -O json` with appropriate `--label` filters.
- **Comment on an issue**: `glab issue note <number> --message "..."`. GitLab calls comments "notes".
- **Edit a posted note**: `glab api -X PUT projects/:id/issues/<n>/notes/<note-id> --input note.json`, where `note.json` holds `{"body": "..."}`. The note id is in the URL fragment of `glab issue note`'s output (`#note_<id>`). `glab api` reads the body only from `--input`, not stdin — a body-less PUT succeeds without changing anything, so check `updated_at` in the response. A `-F`/`--raw-field` flag flips the default method from GET to POST.
- **Record decisions**: when a grilling or design discussion about an issue settles, post the settled decisions on the issue as a checklist note before implementing, including changes outside this repo (OpenClaw Server config, agent workspace). When a decision changes later, post the change. The spec review reads these notes, so an unticked item is a gap in the merge request. An agent that implements an issue without such a discussion records the interpretations it settled on in the merge request description instead; the spec review reads them there.
- **Apply / remove labels**: `glab issue update <number> --label "..."` / `--unlabel "..."`. Multiple labels can be comma-separated or by repeating the flag.
- **Child items / tasks**: In GitLab's Work Items hierarchy, child items of an Issue are Tasks. When creating child tickets for a parent issue (e.g. from `/to-tickets`), convert them to Tasks and link them via the GraphQL API (`workItemConvert` to `gid://gitlab/WorkItems::Type/5` and `workItemUpdate` with `hierarchyWidget: { parentId: <parent-work-item-id> }`).
- **Close**: `glab issue close <number>`. `glab issue close` does not accept a closing comment, so post the explanation first with `glab issue note <number> --message "..."`, then close.
- **Merge requests**: GitLab calls PRs "merge requests". Use `glab mr create`, `glab mr view`, etc., the same shape as `gh pr ...` with `mr` in place of `pr`. Comment with `glab mr note create <number> --message "..."` (plain `glab mr note --message` is deprecated).
- **Merge request description**: write it with the `/pr` skill (`mattpocock-skills:pr`), for `glab mr create` and every `glab mr update --description`. Its Evidence section lives in the description itself: screenshots uploaded with `tools/mr-upload.sh <file>...`, which prints the Markdown to embed, and test output pasted as text. A local file path is not evidence the reviewer can see. `glab api projects/:id/uploads -F file=@<file>` fails with HTTP 400, which is why the script posts with `curl` and the token from `glab config get token`; resize a screenshot below about 1600 px first (`sips -Z 1600 <file>`).

Infer the repo from `git remote -v`; `glab` does this automatically when run inside a clone.

## Merge requests as a triage surface

**MRs as a request surface: no.** _(Set to `yes` if this repo treats external merge requests as feature requests; `/triage` reads this flag.)_

When set to `yes`, MRs run through the same labels and states as issues, using the `glab mr` equivalents:

- **Read an MR**: `glab mr view <number> --comments` and `glab mr diff <number>` for the diff.
- **List external MRs for triage**: `glab mr list -F json`, then keep only MRs whose author is not a project member/owner (a contributor's MR, not a maintainer's in-flight work).
- **Comment / label / close**: `glab mr note create`, `glab mr update --label`/`--unlabel`, `glab mr close`.

Unlike GitHub, GitLab numbers issues and MRs separately, so `#42` is unambiguous once you know which surface the maintainer means.

## When a skill says "publish to the issue tracker"

Create a GitLab issue.

## When a skill says "fetch the relevant ticket"

Run `glab issue view <number> --comments`.

## Wayfinding operations

Used by `/wayfinder`. The **map** is a single issue with **child** issues as tickets.

- **Map**: a single issue labelled `wayfinder:map`, holding the Notes / Decisions-so-far / Fog body. `glab issue create --label wayfinder:map`. (On GitLab tiers with native epics, an epic may hold the map instead; a labelled issue works everywhere.)
- **Child ticket**: an issue carrying `Part of #<map>` at the top of its description and labels `wayfinder:<type>` (`research`/`prototype`/`grilling`/`task`). Once claimed, the ticket is assigned to the driving dev.
- **Blocking**: GitLab's **native blocking link**, the canonical, UI-visible representation. Add it with the `/blocked_by #<n>` quick action, posted as a note (`glab issue note <child> --message "/blocked_by #<blocker>"`). Native blocking links are a Premium/Ultimate feature; on the free tier (or where unavailable) fall back to a `Blocked by: #<n>, #<n>` line at the top of the description. A ticket is unblocked when every blocker is closed.
- **Frontier query**: `glab issue list -O json` scoped to the map's children, drop any with an open blocker: a native `blocked_by` link to an open issue (`glab api projects/:id/issues/<child-iid>/links`), or an open issue in the `Blocked by` line, or an assignee; first in map order wins.
- **Claim**: `glab issue update <n> --assignee @me`, the session's first write.
- **Resolve**: `glab issue note <n> --message "<answer>"`, then `glab issue close <n>`, then append a context pointer (gist + link) to the map's Decisions-so-far.
