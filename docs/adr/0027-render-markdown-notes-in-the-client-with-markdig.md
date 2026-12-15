# ADR 0027: Render Markdown notes in the client with Markdig

* Status: Accepted
* Date: 2026-12-06

## Context
Notes in the shared workspace (`markdown` workspace items, #226) showed the raw text in one scrolling `Label` (`WorkspaceItemView.Body`), so headings, emphasis, lists, tables and code blocks were not rendered. Workspace item windows are UI Toolkit (#283, ADR 0024), the OpenClaw plugin serves the raw file through `GET /xrclaw/workspace/files/<path>` (ADR 0021), and the smartphone client will be a Unity AR Foundation app.

UI Toolkit rich text has no table or code-block box, and the UI Toolkit Markdown libraries read in #226 (UMarkdown, UAddMd) lack tables or images. So the client builds `VisualElement`s from a parsed document, and the open question was where the parse happens.

Requirements:
* Headings, emphasis, links, lists, quotes, fenced code and tables render; images (#320) and syntax highlighting (#321) are out of the first version.
* Works in cable mode and Wi-Fi mode, and on the headset and the future phone client.
* A look change should not need an OpenClaw Server change.

## Decision
**The client parses Markdown with Markdig and builds `VisualElement`s from its syntax tree.** Markdig 1.5.1 (`netstandard2.1`) is vendored in `Assets/Plugins/Markdig/` with a pipeline that enables only the features the renderer draws. The OpenClaw plugin does not change: the client keeps fetching the raw text from the files route. Parsing and building run synchronously when the content arrives; if anything throws, the item shows the raw text in the existing `Label`. Markdig's BSD-2 license is listed in the repo's third-party notices.

A spike on the Quest 3S (#322, branch `prototype/markdig-il2cpp`) parsed a sample with a table, fenced code, nested and task lists, a quote, a rule and a link, and called `Markdown.ToHtml`, on an Android IL2CPP build at the default and at High managed stripping, with no `link.xml`.

Links: a click on an `https://` link opens its URL as a new website item next to the note (#341). The client does not spawn it itself, because the reconcile closes every item that is not in the manifest: it posts `{title, source}` (the host as the title) to `POST /xrclaw/workspace/items`, the plugin adds a `web` entry, and the next reconcile spawns it, so the agent and a reconnect see it like any other item. A URL that is already open opens again; `mailto:` and other schemes only show their URL in the hint. This replaces the decision on #226 that links do not open the website item, which was made when the website item needed cable mode; the Headset Browser works in Wi-Fi mode too (ADR 0023, #251). The XRI pointer raises `PointerDownLinkTagEvent` (#322).

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Parse on the OpenClaw Server (`marked.lexer`) and send JSON blocks | Needs a new route, a block schema, a version field and a shared test fixture, and a new block type needs a plugin update as well as a headset build. It was chosen on 2026-12-04 to avoid the IL2CPP risk, which the spike removed. The only gain, one parser for non-Unity clients, does not apply: the phone client is Unity. |
| OpenClaw Server sends a rich-text string | UI Toolkit rich text cannot draw tables or code boxes, and the plugin would have to know Unity's tag syntax. |
| HTML in the xrwebview `BrowserPanel` | Needs cable mode (ADR 0023 keeps the Headset Browser for websites, but notes would depend on it for every Markdown file). |
| UMarkdown or UAddMd | No tables, and UAddMd needs Addressables and has no images without them. |
| uGUI renderer on TMP SDF (ADR 0020) | Workspace item windows are UI Toolkit now. |

## Consequences
* Good: no route, schema, version field or fallback for version drift; the OpenClaw Server stays untouched; the parser and the block renderer are shared by the headset and the phone app; a look change needs only a client build.
* Bad: the client carries a 0.5 MB dependency and parses on the Quest CPU (frame cost is checked in #322); a non-Unity client would need its own parser.

## When to revisit
* A non-Unity client (native app or web page) has to show workspace notes: parse once on the OpenClaw Server then.
* The frame-cost check in #322 shows a hitch on large notes, or Markdig breaks on an iOS (ARKit) IL2CPP build.
