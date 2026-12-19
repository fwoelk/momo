# Documentation

For writing or changing a page for people (README, `CONTRIBUTING.md`, `docs/Installation.md`, `docs/users/`, `docs/operations/`, `docs/developers/`, a package README), and for a code change that alters behaviour, a UI text, a setting, a tool or a path those pages describe.

The rules are the "Documentation" section of `CODING_STANDARDS.md`; review checks every page against them. Each step ends when its criterion holds.

1. **Place.** Find the page whose track fits the reader (users, operations, developers) and the one page that owns each fact you touch: `grep -rn` the README and `docs/` for the class names, UI texts, flags and paths in your change. Done when every fact has exactly one owning page and the others only link to it.
2. **Source.** Check every fact you write against its source, never against older docs: UI labels and hints in `Assets/UI/*.uxml`, defaults and behaviour in the class's `/// <summary>` and constants, paths in `tools/xrclaw-paths.sh`, flags in the script's header. Say whether a path or file is the installation's or a clone's. Done when each changed sentence names something you saw in the code.
3. **Shape.** Lead with the task; tables for options, settings, ports, failures and data; commands in copyable blocks; a screenshot for a window (`tools/capture-window.sh <Window> <out-dir> <shot>=<C# code>`, in the worktree's headless Editor) and a Mermaid diagram for a flow. Cut every sentence that repeats another page or the code's history. Done when the page reads as the shortest correct answer to its reader's task.
4. **Check.** Run `tools/check-docs.sh <changed .md files>` and `tools/check-docs-sync.sh`. Done when both pass.
