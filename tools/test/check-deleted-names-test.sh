#!/usr/bin/env bash
# Runs tools/check-deleted-names.sh in a small repository: a doc still naming a deleted C# file's class fails the check.
#   tools/test/check-deleted-names-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
cd "$tmp" && git init -q && git config user.email t@t && git config user.name t
mkdir -p Assets/Scripts docs/adr
printf 'class HintBox {}' > Assets/Scripts/HintBox.cs
printf 'class Keep {}' > Assets/Scripts/Keep.cs
printf '# Hints\nThe `PanelHint` shows them.\n' > docs/hints.md
printf '# Changes\n- `HintBox` added.\n' > CHANGELOG.md
printf '# ADR\nWe chose `HintBox`.\n' > docs/adr/0001-hints.md
git add -A && git commit -qm init
pass=0 fail=0
expect() { # expect <name> <exit code wanted> <actual>
    if [ "$3" = "$2" ]; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1 (wanted exit $2, got $3)"; fi
}
"$repo/tools/check-deleted-names.sh" >/dev/null 2>&1; expect "nothing deleted passes" 0 $?
git rm -q Assets/Scripts/HintBox.cs
"$repo/tools/check-deleted-names.sh" >/dev/null 2>&1; expect "a deletion no doc names passes (changelog and ADRs are history)" 0 $?
printf 'The `HintBox` draws it.\n' >> docs/hints.md; git add docs/hints.md
out=$("$repo/tools/check-deleted-names.sh" 2>&1); expect "a doc naming the deleted class fails" 1 $?
grep -q "docs/hints.md.*HintBox" <<<"$out" && { pass=$((pass+1)); echo "ok   the doc and the name are printed"; } || { fail=$((fail+1)); echo "FAIL: output: $out"; }
printf '# Hints\nCall `HintBox.Show()`.\n' > docs/hints.md; git add docs/hints.md
"$repo/tools/check-deleted-names.sh" >/dev/null 2>&1; expect "a member of the deleted class fails" 1 $?
printf '# Hints\nThe `HintBoxes` and HintBox in prose.\n' > docs/hints.md; git add docs/hints.md
"$repo/tools/check-deleted-names.sh" >/dev/null 2>&1; expect "only the name in backticks counts" 0 $?
git mv Assets/Scripts/Keep.cs Assets/Keep.cs; printf 'The `Keep` stays.\n' >> docs/hints.md; git add docs/hints.md
"$repo/tools/check-deleted-names.sh" >/dev/null 2>&1; expect "a moved file is not a deletion" 0 $?
echo "$pass passed, $fail failed"; [ "$fail" -eq 0 ]
