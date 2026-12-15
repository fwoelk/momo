#!/usr/bin/env bash
# Fails when a USS stylesheet uses a selector Unity does not support: a pseudo-class other than :hover, :active, :inactive,
# :focus, :disabled, :enabled, :checked and :root (:first-child, :nth-child, :not, ...), or the sibling combinators + and ~.
# Unity then drops the whole stylesheet, and the window is drawn without its styles (#279).
#   tools/check-uss.sh [files...]     (default: the staged .uss files)
set -uo pipefail
files=()
if [ "$#" -gt 0 ]; then
    for f in "$@"; do files+=("$(cd "$(dirname "$f")" && pwd)/$(basename "$f")"); done   # before the cd below
else
    while IFS= read -r f; do files+=("$f"); done < <(git diff --cached --name-only --diff-filter=ACMR -- '*.uss')
fi
cd "$(dirname "$0")/.." || exit 1
[ "${#files[@]}" -gt 0 ] || exit 0

python3 - "${files[@]}" <<'PY'
import re, sys
supported = {"hover", "active", "inactive", "focus", "disabled", "enabled", "checked", "root"}
failed = False
for path in sys.argv[1:]:
    text = re.sub(r"/\*.*?\*/", "", open(path, encoding="utf-8").read(), flags=re.S)
    # A selector is the text before a "{", after the previous "}".
    for selector in re.findall(r"(?:^|})\s*([^{}]*?)\s*{", text):
        problems = [":" + p for p in re.findall(r":([A-Za-z-]+)", selector) if p.lower() not in supported]
        problems += [c for c in ("+", "~") if c in selector]
        for problem in problems:
            print(f"{path}: '{selector}' uses {problem}, which USS does not support; Unity drops the whole stylesheet.")
            failed = True
sys.exit(1 if failed else 0)
PY
