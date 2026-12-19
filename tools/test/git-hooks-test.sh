#!/usr/bin/env bash
# Runs the .githooks in a scratch repository: a failing test's output is shown, and a commit and a merge rebuild the graph.
#   tools/test/git-hooks-test.sh
set -euo pipefail
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}
exits() { local want=$1; shift; local got=0; "$@" > "$scratch/out" 2>&1 || got=$?; [ "$got" -eq "$want" ]; }
lacks() { ! grep -q "$1" "$2"; }

work="$scratch/work"
mkdir -p "$work/tools/test" "$scratch/bin" "$scratch/empty"
git -C "$work" init -q
printf '#!/usr/bin/env bash\necho "ok   first"\necho "FAIL: second"\necho "the reason" >&2\nexit 1\n' > "$work/tools/test/broken-test.sh"
git -C "$work" add -A
assert "a failing shell test stops the commit"      exits 1 bash -c "cd '$work' && '$repo/.githooks/pre-commit'"
assert "... names the test"                         grep -q "tools/test/broken-test.sh fails" "$scratch/out"
assert "... shows what failed"                      grep -q "FAIL: second" "$scratch/out"
assert "... shows its error output"                 grep -q "the reason" "$scratch/out"
assert "... leaves out the tests that passed"       lacks "^ok" "$scratch/out"

# Staged xr-claw-autostart.sh triggers shell tests too; staged tray/ triggers node --test tray/*.test.mjs.
work2="$scratch/work2"
mkdir -p "$work2/tools/test" "$work2/tray"
git -C "$work2" init -q
printf '#!/usr/bin/env bash\n# tests xr-claw-autostart.sh\necho "FAIL: autostart check"\nexit 1\n' > "$work2/tools/test/auto-test.sh"
printf '#!/usr/bin/env bash\nexit 0\n' > "$work2/xr-claw-autostart.sh"
git -C "$work2" add xr-claw-autostart.sh
assert "staging xr-claw-autostart.sh runs shell tests" exits 1 bash -c "cd '$work2' && '$repo/.githooks/pre-commit'"
# A failing test that does not name the staged script is left out, unless XRCLAW_ALL_TESTS=1.
printf '#!/usr/bin/env bash\n# tests xr-claw-autostart.sh\nexit 0\n' > "$work2/tools/test/auto-test.sh"
printf '#!/usr/bin/env bash\nexit 1\n' > "$work2/tools/test/other-test.sh"
assert "a test that does not name the staged script is not run" bash -c "cd '$work2' && ! '$repo/.githooks/pre-commit' 2>&1 | grep -q 'other-test.sh fails'"
assert "XRCLAW_ALL_TESTS=1 runs it too"                bash -c "cd '$work2' && XRCLAW_ALL_TESTS=1 '$repo/.githooks/pre-commit' 2>&1 | grep -q 'other-test.sh fails'"
rm "$work2/tools/test/other-test.sh"
git -C "$work2" reset -q
printf 'import test from "node:test"; import assert from "node:assert/strict"; test("boom", () => assert.equal(1, 2));\n' > "$work2/tray/bad.test.mjs"
git -C "$work2" add tray/bad.test.mjs
assert "staging tray/ runs node --test tray/*.test.mjs" exits 1 bash -c "cd '$work2' && '$repo/.githooks/pre-commit'"
assert "... names the tray tests"                       grep -q "tray's node tests fails" "$scratch/out"

merged() { (cd "$work" && PATH="$scratch/bin:$PATH" "$repo/.githooks/post-merge"); }
printf '#!/bin/sh\necho "$*" > "%s/call"\n' "$scratch" > "$scratch/bin/graphify"; chmod +x "$scratch/bin/graphify"
assert "a merge succeeds"                           exits 0 merged
assert "... and rebuilds the graph"                 grep -qx "update \." "$scratch/call"
printf '#!/bin/sh\nexit 1\n' > "$scratch/bin/graphify"
assert "a rebuild that fails does not fail the merge" exits 0 merged
assert "... and is reported"                        grep -q "graphify update failed" "$scratch/out"
assert "without graphify, a merge succeeds"         exits 0 bash -c "cd '$work' && PATH='$scratch/empty:/usr/bin:/bin' '$repo/.githooks/post-merge'"

# The stub takes a second and then notes its call, and whether it got git's variables for the hook.
printf '#!/bin/sh\nsleep 1\necho "$* ${GIT_INDEX_FILE:-clean}" > "%s/call"\n' "$scratch" > "$scratch/bin/graphify"
committed() { (cd "$work" && GIT_INDEX_FILE=.git/index PATH="$scratch/bin:$PATH" "$repo/.githooks/post-commit"); }
called() { for _ in {1..50}; do [ ! -e "$scratch/call" ] || return 0; sleep 0.1; done; return 1; }
rm -f "$scratch/call"
assert "a commit succeeds"                          exits 0 committed
assert "... without waiting for the graph"          [ ! -e "$scratch/call" ]
assert "... which is rebuilt in the background"     called
assert "... without git's variables for the hook"   grep -qx "update \. clean" "$scratch/call"
assert "without graphify, a commit succeeds"        exits 0 bash -c "cd '$work' && PATH='$scratch/empty:/usr/bin:/bin' '$repo/.githooks/post-commit'"

rm -f "$scratch/call"
mkdir "$work/graphify-out" && echo '{}' > "$work/graphify-out/graph.json" && git -C "$work" add graphify-out
committed; merged; sleep 1.5
assert "a branch that tracks the graph: no rebuild" [ ! -e "$scratch/call" ]

echo "$pass passed, $fail failed"
[ "$fail" -eq 0 ]
