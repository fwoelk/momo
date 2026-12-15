#!/usr/bin/env bash
# Runs tools/check-fake-null.sh on C# files with, and without, a type or property pattern on a Unity lookup.
#   tools/test/check-fake-null-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
pass=0 fail=0
expect() { # expect <name> <exit code wanted> <actual>
    if [ "$3" = "$2" ]; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1 (wanted exit $2, got $3)"; fi
}
check() { printf '%s\n' "$2" > "$tmp/$1.cs"; "$repo/tools/check-fake-null.sh" "$tmp/$1.cs" >/dev/null 2>&1; }
check fine 'if (TryGetComponent<UIRenderer>(out var r)) r.sortingOrder = 1; var x = GetComponent<Collider>(); if (x != null) x.enabled = false; if (value is { } v) Use(v);'
expect "TryGetComponent, != null and patterns on other values pass" 0 $?
check property 'if (GetComponent<UIRenderer>() is { } renderer) renderer.sortingOrder = 1;'
expect "is { } on GetComponent fails" 1 $?
check typed 'if (transform.Find("Cube")?.GetComponentInChildren<PadCube>(true) is PadCube cube) cube.Show();'
expect "is <Type> x on GetComponentInChildren fails" 1 $?
check find 'if (FindAnyObjectByType<ConversationCoordinator>() is { } c) c.Stop();'
expect "is { } on FindAnyObjectByType fails" 1 $?
(cd "$tmp" && "$repo/tools/check-fake-null.sh" find.cs >/dev/null 2>&1); expect "a relative path is read from the current folder" 1 $?
GIT_INDEX_FILE="$tmp/empty-index" "$repo/tools/check-fake-null.sh" >/dev/null 2>&1
expect "nothing staged passes" 0 $?
echo "$pass passed, $fail failed"; [ "$fail" -eq 0 ]
