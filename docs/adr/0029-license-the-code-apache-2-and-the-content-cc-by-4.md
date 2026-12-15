# ADR 0029: License the code under Apache-2.0 and the content under CC BY 4.0

* Status: Accepted
* Date: 2026-12-07

## Context

XR Claw is published on GitHub as snapshots of `main` (#314). Without a licence nobody may legally reuse it. The repository holds code, text for the agent (the persona core in `agent/`) and media (waiting snippets, Smiley faces), and it uses third-party material, among it a non-commercial emotion model that is downloaded, not shipped (ADR 0003).

Requirements:
* Others may reuse and build on the code, also commercially.
* The copyright stays with the author and HAW Kiel.
* Contributions that arrive as GitHub pull requests need no paperwork.

## Decision

* The code is under the Apache License 2.0 (`LICENSE`, `NOTICE`), copyright "Felix Woelk and HAW Kiel".
* The persona text, the waiting snippets and the Smiley faces are under CC BY 4.0 (`LICENSE-CONTENT.md`).
* Third-party material keeps its own terms (`THIRD_PARTY_NOTICES.md`).
* There is no contributor agreement: a contribution comes in under the licence of the file it changes (`CONTRIBUTING.md`).
* The README says that the voice analysis server is non-commercial as shipped, because of the audeering model.

## Alternatives considered

| Option | Why not chosen |
|---|---|
| MIT | Shorter, but without a patent grant; a university prefers the explicit grant. |
| A non-commercial licence for everything | Would match the audeering model, but blocks reuse of code that does not depend on it. |
| One licence (Apache-2.0) for the content too | Apache-2.0 is written for software; CC BY 4.0 fits text and media and asks for attribution. |
| A contributor licence agreement | Overhead for a research project; Apache-2.0 section 5 already covers contributions. |

## Consequences

* Good: the code is reusable, with an explicit patent grant; contributions need no paperwork.
* Bad: two licences to keep apart; the voice analysis server stays non-commercial until its model is replaced or licensed from audeering.

## When to revisit

* HAW Kiel's IP rules ask for another holder line or licence.
* The emotion model is replaced by one that allows commercial use.
