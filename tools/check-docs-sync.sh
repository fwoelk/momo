#!/usr/bin/env bash
# Fails when a list in the docs for people no longer matches the code it describes (CODING_STANDARDS.md, "Documentation"):
#   - every tab of the settings window (the tab labels in Assets/UI/SettingsWindow.uxml) has its "## <label>" section (an
#     explanation in parentheses may follow) in
#     docs/users/settings.md, and no section names a tab that is gone;
#   - every tool of the OpenClaw plugin (contracts.tools in openclaw-plugin/openclaw.plugin.json) has its row in the tool table
#     of openclaw-plugin/README.md, and no row names a tool that is gone.
#   tools/check-docs-sync.sh
set -uo pipefail
cd "$(dirname "$0")/.." || exit 1

python3 -I - <<'PY'
import json, re, sys

failed = False
def compare(what, code, docs, where):
    global failed
    for name in sorted(code - docs):
        print(f"{where}: {what} {name} is not documented", file=sys.stderr); failed = True
    for name in sorted(docs - code):
        print(f"{where}: documents {what} {name}, which no longer exists", file=sys.stderr); failed = True

uxml = open("Assets/UI/SettingsWindow.uxml", encoding="utf-8").read()
tabs = set(re.findall(r'<ui:Label\b[^>]*\bname="\w+Tab"[^>]*\btext="([^"]+)"', uxml))
page = open("docs/users/settings.md", encoding="utf-8").read()
compare("settings tab", tabs, set(re.findall(r"^## (.+?)(?: \(.*\))?\s*$", page, re.M)), "docs/users/settings.md")

tools = set(json.load(open("openclaw-plugin/openclaw.plugin.json"))["contracts"]["tools"])
readme = open("openclaw-plugin/README.md", encoding="utf-8").read()
table = readme.split("## Tools", 1)[1].split("\n## ", 1)[0]
compare("plugin tool", tools, set(re.findall(r"^\| `(\w+)\(", table, re.M)), "openclaw-plugin/README.md")

sys.exit(1 if failed else 0)
PY
