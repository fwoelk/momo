#!/usr/bin/env bash
# Runs tools/check-uss.sh against stylesheets with, and without, a selector Unity's USS does not support.
#   tools/test/check-uss-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
pass=0 fail=0
expect() { # expect <name> <exit code wanted> <actual>
    if [ "$3" = "$2" ]; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1 (wanted exit $2, got $3)"; fi
}
check() { printf '%s\n' "$2" > "$tmp/$1.uss"; "$repo/tools/check-uss.sh" "$tmp/$1.uss" >/dev/null 2>&1; }
check fine '.row > .cell:hover, #Tabs .tab:checked { margin-left: 8px; } :root { --gap: 4px; } .a:disabled .b:focus:active { color: red; }'
expect "supported selectors pass" 0 $?
check first '.affect-row > *:first-child { margin-left: 0; }'
expect ":first-child fails" 1 $?
check nth '.list > .item:nth-child(2) { color: red; }'
expect ":nth-child fails" 1 $?
check sibling '.chip + .chip { margin-left: 6px; }'
expect "the + combinator fails" 1 $?
check general '.chip ~ .chip { margin-left: 6px; }'
expect "the ~ combinator fails" 1 $?
check values '.a { margin: -8px 0 0 +4px; width: calc(100% - 8px); } /* .b + .c:first-child */'
expect "+ in values and selectors in comments pass" 0 $?
check upper '.b:Focus, Button:FIRST-CHILD { color: red; }'
expect "pseudo-classes are matched in any case" 1 $?
out=$(cd "$tmp" && "$repo/tools/check-uss.sh" upper.uss 2>&1); expect "a relative path is read from the current folder" 1 $?
grep -q "upper.uss.*FIRST-CHILD" <<<"$out" && { pass=$((pass+1)); echo "ok   it names the file and selector"; } || { fail=$((fail+1)); echo "FAIL: output: $out"; }
GIT_INDEX_FILE="$tmp/empty-index" "$repo/tools/check-uss.sh" >/dev/null 2>&1
expect "nothing staged passes" 0 $?
echo "$pass passed, $fail failed"; [ "$fail" -eq 0 ]
