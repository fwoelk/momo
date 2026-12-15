# Rendering Markdown in XR Claw's world-space UI

Research for issue #226: workspace items of type `markdown` show raw text in one TextMeshPro SDF label (`BodyText` in `Assets/Scripts/WorkspaceItem.cs`, per [ADR 0020](../adr/0020-render-all-text-with-textmeshpro-sdf-at-render-scale-1.5.md)). The wanted set is headings, bold/italic, lists, inline code, fenced code blocks, links, tables and blockquotes. Research date: 2026-11-24. No code was changed.

Method: primary sources only (repo READMEs, NuGet, GitHub API, Unity docs). Claims carry their URL. "Not verified" means the primary source did not say it, or could not be fetched.

---

## 1. Summary table

| Option | License | Runtime on Quest (IL2CPP/Android) | Maintenance | Tables | Fenced code | Links | Fit with TMP SDF (ADR 0020) |
|---|---|---|---|---|---|---|---|
| A. Markdig + own converter (to TMP rich text and/or blocks) | BSD-2-Clause | .NET Standard 2.0 build exists; IL2CPP on Android not documented by Markdig | Active: 1.6.0 on 2026-11-04 | Yes (pipe and grid tables, extension) | Yes (CommonMark) | Yes, AST gives URLs | Good if blocks are separate TMP labels |
| B. UMarkdown (helightdev) | MIT | Bundles Markdig 0.43.0; UI Toolkit, not uGUI; not verified on IL2CPP | Weak: 10 commits, last 2025-11-15, 3 stars, no releases | Not stated | Yes (ColorCode highlighting) | Not stated | Poor: output is UI Toolkit or rich text string |
| C. FancyTextRendering (JimmyCushnie) | WTFPL | Plain C#, no native parts claimed; not verified | Dead: last commit 2022-09-09 | Not stated | Not stated | Yes (TMP `<link>`) | Single TMP label, but incomplete parser |
| D. UAddMd | MIT | UI Toolkit; not verified | 5 commits, no releases | Not stated (extended syntax unsupported) | Not stated | Not described | Poor (UI Toolkit) |
| E. Unity Markdown Viewer (gwaredd) | MIT | Editor-only | n/a | Not stated | Not stated | n/a | Not applicable (editor extension) |
| F. HTML via the xrwebview Panel | Package license not verified | Already used for `web` items (#214) | Own package on GitHub (fwoelk/XRWebview), tag v0.2.0 | Yes (browser) | Yes (browser) | Yes (browser) | Outside TMP: web texture, not SDF text |
| G. Block-based uGUI layout driven by a parser | Depends on parser (Markdig: BSD-2) | Own code | Own code | Own grid layout | Own block | Own `<link>` handling | Best: every block uses TMP SDF |
| H. UI Toolkit based renderer | n/a | n/a | n/a | n/a | n/a | n/a | Conflicts with uGUI world-space windows and ADR 0020 |

---

## 2. Findings per option

### A. Markdig plus a custom converter

- License BSD-2-Clause, targets include .NET Standard 2.0 and 2.1: [NuGet](https://www.nuget.org/packages/Markdig) and [README](https://github.com/xoofx/markdig). Latest release 1.6.0, published 2026-11-04T20:47:11Z: [GitHub releases API](https://api.github.com/repos/xoofx/markdig/releases/latest). The .NET Standard 2.0 build depends on System.Memory (>= 4.6.3): [NuGet](https://www.nuget.org/packages/Markdig). Unity ships netstandard 2.1 profile support, but this dependency has to be vendored as a DLL (not verified in a Unity 6 project).
- Passes 600+ CommonMark 0.31.2 tests, has an AST with source positions, 20+ built-in extensions including pipe tables, grid tables, task lists, strikethrough and alerts: [README](https://raw.githubusercontent.com/xoofx/markdig/master/readme.md).
- The README does not mention Unity, AOT, IL2CPP or trimming: [README](https://raw.githubusercontent.com/xoofx/markdig/master/readme.md). Indirect evidence: UMarkdown vendors `Markdig.0.43.0` as a Unity plugin ([plugin folder](https://api.github.com/repos/helightdev/UMarkdown/contents/src/UMarkdown/Assets/Plugins/UMarkdown/Packages)), so Markdig loads in a Unity project. Whether it survives IL2CPP code stripping on Android is not verified. Unity's linker removes code it cannot reach statically and `link.xml` or annotations preserve it ([Unity manual, managed code stripping](https://docs.unity.com/en-us/engine/6000.0/manual/programming-environment/script-compilation/managed-code-stripping)). Walking the AST with typed `is`/`switch` needs no reflection, so the risk is likely low, but it needs a headset build to confirm.
- TMP tags available for a converter: `<link>`, `<mark>`, `<indent>`, `<margin>`, `<font>`, `<cspace>`, `<pos>`, `<space>`, `<sprite>`, `<noparse>`, `<s>`, `<u>`. The supported-tags page lists no table or column feature: [Unity TMP supported tags](https://docs.unity3d.com/Packages/com.unity.ugui@2.0/manual/TextMeshPro/RichTextSupportedTags.html). A Unity forum thread also states TMP has no tables: [Tables in TMP](https://discussions.unity.com/t/tables-in-tmp/838405) (secondary, a forum post).
- Consequence: headings, emphasis, lists, inline code, links and blockquotes fit one rich-text string. Tables and fenced code blocks (monospace font, background, horizontal scroll or wrap) need their own layout.

### B. UMarkdown

- MIT, UI Toolkit `MarkdownVisualElement`, also converts Markdown to Unity rich text strings, parses with Markdig and highlights with ColorCode: [README](https://github.com/helightdev/UMarkdown). Table support, link handling, Unity version and IL2CPP are not stated there.
- Maintenance: 3 stars, 0 forks, no releases, 10 commits, last commit 2025-11-15 (a README badge change): [README](https://github.com/helightdev/UMarkdown), [commits API](https://api.github.com/repos/helightdev/UMarkdown/commits?per_page=1).
- Its rich text output is documented as "Unity compatible", not as TMP. Useful as a reference implementation of a Markdig to rich text converter, not as a dependency.

### C. FancyTextRendering

- WTFPL, converts Markdown to TMP rich text, clickable links, claims 12,000 words in under 100 ms. The author states that many parts of the Markdown spec are missing and the parser has bugs. Dependencies NaughtyAttributes and JimmysUnityUtilities: [README](https://github.com/JimmyCushnie/FancyTextRendering). No releases. Last commit 2022-09-09: [commits API](https://api.github.com/repos/JimmyCushnie/FancyTextRendering/commits?per_page=1).
- Tables and fenced code blocks are not confirmed. Useful as prior art for link colors (normal, hover, pressed) with TMP `<link>`.

### D. UAddMd

- MIT, UI Toolkit only, "basic Markdown syntax" (no HTML, no extended syntax), images via Addressables, 5 commits, no releases: [README](https://github.com/Alexiush/UAddMd). Extended syntax unsupported implies no pipe tables (inference, README silent).

### E. Unity Markdown Viewer (OpenUPM `com.mischief.markdownviewer`)

- MIT, "a Unity editor extension" for viewing `.md` assets in the Editor: [GitHub](https://github.com/gwaredd/UnityMarkdownViewer), [OpenUPM](https://openupm.com/packages/com.mischief.markdownviewer/). Editor-only, so not usable on the headset.

### F. HTML in the xrwebview Panel

- The project already shows `web` items through the xrwebview `BrowserPanel` (`Assets/Scripts/WebContentView.cs`, #214). The Panel is fed by a Remote Browser, which is headless Chrome on the XR Claw Server bridged by `adb reverse` ([GLOSSARY.md](../../GLOSSARY.md), [docs/operations/README.md](../operations/README.md)). Markdown would be converted to HTML (Markdig has `Markdown.ToHtml`: [README](https://raw.githubusercontent.com/xoofx/markdig/master/readme.md)) and served as a page, or the agent writes HTML.
- Full table, code block and link support comes free from the browser. Costs: text is a browser texture, not TMP SDF, so it loses the sharpness decision of ADR 0020 (the ADR itself lists web views as a case where composition layers may matter); it needs the XR Claw Server and Remote Browser running, which only cable mode starts; the Panel is for one open website item at a time ([GLOSSARY.md](../../GLOSSARY.md)), so many markdown items would not scale; selection, scrolling and link clicks behave as in the website item.
- The xrwebview package source ([GitHub](https://github.com/fwoelk/XRWebview)) was not read. Its license, Panel API for loading HTML strings and Android-side requirements are not verified here.

### G. Block-based uGUI layout driven by a parser

- Parse with Markdig (A) and build one child per block under a vertical layout group in the existing scroll viewport: a TMP label per paragraph, heading, list or blockquote (rich text inside), a code block (own background, monospace font asset, optional ColorCode-like highlighting later), a table (grid of TMP cells with `LayoutGroup`/own measuring). All text stays `TextMeshProUGUI` SDF, as ADR 0020 requires, and the same code runs in the desktop scene.
- Cost: more GameObjects and canvas rebuilds than one label. ADR 0020 measured a 13.9 ms budget with only 3.7 ms headroom on average at 72 Hz, so block counts for long documents need a measurement (not done).
- Link clicks: TMP `<link>` plus `TMP_TextUtilities.FindIntersectingLink` on each label (API in [TMPro namespace docs](https://docs.unity3d.com/Packages/com.unity.ugui@2.6/api/TMPro.html)); the installed uGUI is 2.6.0 per `Library/PackageCache/com.unity.ugui@ff4f88904a57/package.json` while `Packages/manifest.json` pins 2.5.0 (worth a check, not part of this question).

### H. UI Toolkit based renderers

- B and D are the only candidates found; both are UI Toolkit. Workspace items and `UiKit.CreateWindow` are uGUI world-space canvases, so mixing in UI Toolkit would add a second text path and break ADR 0020's one-code-path goal. Not pursued.

### Not found

- No Asset Store listing was opened (the store blocks automated fetch); a search surfaced "Markdown Unity UI Parser" described as TMP based with table syntax, from a mirror site only ([search result](https://assetsale.herokuapp.com/cn/contents/129951)), so its license and quality are unverified and paid assets cannot be vendored without a check.
- A search for `unimarkdown` surfaced an editor tool only (not verified further).

---

## 3. Extension: other C# renderers and Markdown to HTML

### 3.1 C# and .NET renderers (what could be ported or reused)

| Project | License | Status | Verdict for Unity |
|---|---|---|---|
| [CommonMark.NET](https://github.com/Knagis/CommonMark.NET) | BSD-3-Clause | README: "no longer maintained", points to Markdig | Dead, skip |
| [Markdig.Wpf](https://github.com/Kryptos-FR/markdig.wpf) | MIT | Archived by the owner; WPF FlowDocument renderer; partial grid and pipe tables, code blocks not mentioned | Not portable (WPF types), only a design reference for a Markdig AST walker |
| [Avalonia Markdown control](https://docs.avaloniaui.net/controls/data-display/text-display/markdown) | Part of Avalonia Pro or higher, license key required | Active product | Not reusable; useful design reference: Markdig AST to document model, pipe and grid tables, `MarkdownCodeBlock`, hyperlink elements, no built-in highlighting |
| Community Avalonia viewers built on Markdig (LiveMarkdown.Avalonia, MarkView.Avalonia, MarkdownRenderX.Avalonia) | LiveMarkdown.Avalonia: Apache-2.0; others not checked | Seen only in a [search result list](https://www.nuget.org/packages/MarkdownRenderX.Avalonia) | Avalonia types, not portable; confirm that every serious C# renderer sits on Markdig |
| Markdown.Avalonia (whistyun), MarkdownSharp, Markdig.MAUI, Westwind.AspNetCore.Markdown | not verified | The GitHub URLs tried for MarkdownSharp and a MAUI renderer returned 404; Markdown.Avalonia and Westwind were only seen in search results, not opened | Not evaluated; they target WPF/Avalonia/ASP.NET, not Unity |

Conclusion: no C# renderer targets Unity uGUI or TMP. Every maintained one is Markdig plus a platform-specific AST walker, so the reusable part is Markdig; the walker has to be written for TMP (option G).

### 3.2 Markdown to HTML libraries

| Library | License | Version and date | Tables | Fenced code | Source |
|---|---|---|---|---|---|
| Markdig (C#) | BSD-2-Clause | 1.6.0, 2026-11-04 | Pipe and grid tables (extensions) | CommonMark | [README](https://raw.githubusercontent.com/xoofx/markdig/master/readme.md), [NuGet](https://www.nuget.org/packages/Markdig) |
| CommonMark.NET (C#) | BSD-3-Clause | unmaintained | not stated | yes (CommonMark) | [README](https://github.com/Knagis/CommonMark.NET) |
| marked (JS) | MIT | v18.3.0, 2026-11-24 | "gfm" repo topic, tables not named on the README | not named on the README | [repo](https://github.com/markedjs/marked), [release API](https://api.github.com/repos/markedjs/marked/releases/latest) |
| markdown-it (JS) | MIT | npm 15.0.3 (release date not obtained) | not named on the README | "100% CommonMark" | [repo](https://github.com/markdown-it/markdown-it), [npm](https://registry.npmjs.org/markdown-it/latest) |
| micromark (JS) | MIT | 4.0.3, 2026-09-26 | via `micromark-extension-gfm` (tables, tasklists, strikethrough) | CommonMark | [repo](https://github.com/micromark/micromark), [release API](https://api.github.com/repos/micromark/micromark/releases/latest) |

The README fetches did not state table support for marked and markdown-it; both are widely documented to support GFM tables, but that is not verified here from a primary page. The JS libraries can run inside the Panel page (CDN or bundled), so the page would render the Markdown itself and the app would only supply the raw text. markdown-it and micromark are ESM or CDN-loaded; the Remote Browser has internet via the laptop, but a bundled copy served from the workspace avoids that dependency.

### 3.3 HTML path: xrwebview Panel and Headset Browser versus TMP

What exists (all primary, read from the packages' GitHub repositories and this project's GitLab):

- Panel v0.2.0 (tag 2026-11-23) mirrors a Remote Browser, headless Chrome on the XR Claw Server, over CDP: [xrwebview README](https://github.com/fwoelk/XRWebview/blob/v0.2.0/README.md). The app navigates the Panel by URL (`Panel.Navigate(url)` in `Assets/Scripts/WebContentView.cs`); `web` items accept an `https://` URL or a `.html` file in the agent workspace ([GLOSSARY.md](../../GLOSSARY.md)). A Markdown item could therefore be shown as an HTML file with marked or markdown-it inlined. A Panel API for loading an HTML string was not found; not verified.
- Panel v0.3.0 (tag 2026-11-25) adds the Headset Browser as the default on the Quest and keeps the Remote Browser as a cable-mode opt-in (`remoteBrowser`, default off): XR Claw uses it for website items ([ADR 0023](../adr/0023-render-website-items-on-the-headset-by-default.md), [#251](https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/issues/251)).
- [ai/xrwebview#52](https://gitlab.iue.haw-kiel.de/ai/xrwebview/-/issues/52) "openwebview-unity on headset" shipped as `v0.3.0`: the Headset Browser backend (`com.reidpersson.openwebview` v0.1.0 from [fwoelk/OpenWebView-Unity](https://github.com/fwoelk/OpenWebView-Unity)) runs on the headset without the XR Claw Server, with a GPU zero-copy texture, 1280 px/m Panel density (about 24 px/deg at 1 m) and a `remoteBrowser` switch: [issue 52](https://gitlab.iue.haw-kiel.de/ai/xrwebview/-/issues/52). From `v0.5.0` the package lives in the XRWebview repository itself (`Packages/de.haw-kiel.de/openwebview`, #329). The OpenWebView package is MIT-licensed; Quest 3S behaviour is being verified ([#251](https://gitlab.iue.haw-kiel.de/fwoelk/xr-claw/-/issues/251)). External public sources for an "openwebview-unity" repo were not found (search returned only unrelated projects such as [gree/unity-webview](https://github.com/gree/unity-webview), Zlib, Android supported, Quest not mentioned).

Comparison:

| Criterion | HTML in Panel (Remote or Headset Browser) | Convert to TMP (A+G) |
|---|---|---|
| Table, code block, link, blockquote fidelity | Full, browser CSS | Needs own blocks for tables and code |
| Text quality | Browser texture at 1280 px/m (about 24 px/deg versus Meta's display at about 23 px/deg); not SDF, so not the ADR 0020 look | TMP SDF at scale 1.5, same as all windows |
| Infrastructure | Headset Browser ships in v0.3.0 and needs no XR Claw Server; the Remote Browser needs the XR Claw Server and cable mode (opt-in) | None |
| Many items | Panel is one open website at a time ([GLOSSARY.md](../../GLOSSARY.md)); each browser view costs memory and GPU on a standalone headset (not measured) | Light labels, measure block count |
| Desktop scene | Chrome via CDP works in the Editor | Same code path |
| Selection and links | Browser behaviour, links navigate inside the page | App decides what a link does |

Judgement: the HTML path is the cheapest way to get full Markdown fidelity now that the Headset Browser has landed, but it breaks the one-text-pipeline decision of ADR 0020 and makes a text item as heavy as a website item. It stays a good fallback for hard cases (very large tables, embedded HTML).

---

## 4. Recommendation (updated)

**Primary: Markdig parser plus a block-based TMP uGUI renderer (A + G).** Unchanged by the extension: no C# renderer exists for Unity, all maintained ones are Markdig plus a platform walker, and only this route keeps SDF text, works offline and in the desktop scene, and handles tables and fences with own blocks. Markdig is BSD-2, 1.6.0 released 2026-11-04.

**Fallback: Markdown as HTML in the Panel (F).** Convert with a JS library in the page (micromark with the GFM extension, or marked or markdown-it, all MIT) or Markdig `ToHtml`, and open it as a `.html` website item. Use it first for the Headset Browser once [ai/xrwebview#52](https://gitlab.iue.haw-kiel.de/ai/xrwebview/-/issues/52) ships; with only the Remote Browser it needs the XR Claw Server. A single-label Markdig to TMP rich text string (A only) remains the cheap intermediate step if tables are deferred.

Not recommended: UMarkdown, FancyTextRendering, UAddMd, Unity Markdown Viewer, CommonMark.NET, Markdig.Wpf (see sections 2 and 3.1).

## 5. Open questions

1. Does Markdig 1.6.0 (netstandard2.0 DLL plus System.Memory 4.6.3) build and run in an Android IL2CPP player with the project's stripping level? Needs a headset build with a sample document.
2. Vendor Markdig as DLLs under `Assets/Plugins` or use NuGetForUnity? Not researched.
3. Which stripping level and `link.xml` does the project use now? Not checked.
4. Table behavior when wider than the item: wrap, shrink or horizontal scroll? A UX decision.
5. Fenced code: which monospace font (Inter has none; SIL OFL candidate to be chosen) and highlighting yes or no?
6. Link handling: open in the `web` item, or show the URL only?
7. Frame cost of many blocks at 72 Hz with the full app; needs a measurement like the one in ADR 0020.
8. Are Markdown images in scope for #226? TMP needs sprites or a RawImage block.
9. Does the Panel API accept an HTML string, or only URLs? What are the licenses of xrwebview and openwebview-unity? Is the Headset Browser's cost per item acceptable on the Quest 3S?
10. Table and code block support of marked and markdown-it was not confirmed on their README pages; check their docs if the HTML path is chosen.
