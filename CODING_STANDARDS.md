# Coding standards

Rules for reviewing a change to XR Claw. Each one is a judgement call on the diff. Mechanical rules (formatting, unused `using`s, a missing `.meta` file) belong in automated checks, not here.

## Domain language

- Name things with the terms in `GLOSSARY.md`: in identifiers, comments, user-facing text and test names. A word listed there under _Avoid_ is a finding wherever it appears in the diff.
- A change that introduces a new domain concept adds its glossary entry to `GLOSSARY.md` in the same change.

## Decisions

- Behaviour that follows from an ADR (`docs/adr/`) or an issue cites it where the code implements it: `(#53)`, `(ADR 0012)`.
- A change that contradicts an ADR also amends that ADR (dated, as in "amended 2026-10-19") or adds a new one.

## Seams

- Logic lives in plain C# classes (`Pipeline`, `StreamedReply`, `UserRecognition`). A `MonoBehaviour` only wires Unity to them: lifecycle, audio, building the UI. Logic added to a `MonoBehaviour` is a finding when it could be tested in a plain class.
- Each outside service sits behind an `I…` port (`IAgentSession`, `ITextToSpeech`, `IVoiceAnalysis`). Code that uses a service depends on the port, not on its adapter.

## Tests

- Tests go through the public interface of the module they test. Reading or setting private state is a finding, except a `[SerializeField]` set with `TestUtil.SetField` the way the Inspector would.
- A port is tested with its fakes (`PipelineFakes.cs`, `FakeTextToSpeech.cs`). Real HTTP appears only in an adapter's own test, on `FakeHttpServer`.
- Test names read as a sentence about behaviour, `Situation_Outcome`: `Spoken_KeepsTheLastTurnsResult_UntilTheNewReply`. Related tests sit under a `// heading` comment.
- Text the user sees is a public constant of the class that owns it (`PipelineStatus.SendingFailed`), and tests assert on the constant, not on a copy of the string. Text that lives in a UXML (a `tooltip`, a `placeholder-text`) is asserted against the element or the UXML (`ChatElement("Send").tooltip`), not a copy.

## Comments

- Comments are plain sentences that a reader who never saw the issue understands. A public member has a `/// <summary>` that says what it means to the caller. A private member gets a `//` comment only when its reason is not obvious from the code.
- A comment describes the code as it is now. Wording about what the code did before a change belongs in the commit message.
- A comment does not point at throwaway material (a mockup, a prototype branch, a pasted screenshot): it is retired once approved (`AGENTS.md`, "Drop prototype HTML once approved"), and the pointer dangles.

## Documentation

- The README covers setup and an overview of each part, and points to the class that holds the details. The details of behaviour (texts the user sees, defaults, timings, thresholds) live in that class's `/// <summary>`. A passage in the README, `docs/agents/` or `docs/developers/` that restates such a detail is a finding: it points to the class instead. `docs/users/`, `docs/operations/` and `CHANGELOG.md` may state it, since their readers don't open the code, and so may the table of the settings file in `docs/agents/headset-deploy.md`.
- A change to behaviour that the README, `docs/` or a class summary describes updates that passage in the same change. Search the README, `docs/` and the summaries for the classes and the visible texts the diff touches; a passage that no longer matches the code is a finding.

## User-facing text and logs

- The agent is "Momo" in text the user sees. The status line is the system speaking about Momo, in the third person ("Momo ran into an error.").
- The app logs through `AppLog` (`Error`, `Warn`, `Log`), not `Debug.Log`, so the level in `xrclaw.json` applies. A failure the app recovers from without showing it is logged with `AppLog.Warn`; a failure that turns a stage of the pipeline red is logged with `AppLog.Error`, prefixed with the service it concerns (`"OpenClaw: "`, `"Voice analysis server: "`). A failure the user must act on also reaches the status line.

## Commits

- The subject is one sentence in plain words that says what changes for the user or the code, and ends with the issue: `Keep the last turn's Spoken result until the new reply (#53)`. The body says why.
