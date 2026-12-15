#!/usr/bin/env bash
# Fails when C# code matches a type or property pattern on a Unity lookup: GetComponent<X>() is { } x, or ... is X x.
# A missing or destroyed Unity object is not a C# null, so the pattern lets it through and the next use throws (#281).
# Use TryGetComponent, or compare with != null. The Unity analyzers in the pre-commit build catch ?. , ?? and is null.
#   tools/check-fake-null.sh [files...]     (default: the staged .cs files under Assets/, without the imported samples)
set -uo pipefail
files=()
if [ "$#" -gt 0 ]; then
    for f in "$@"; do files+=("$(cd "$(dirname "$f")" && pwd)/$(basename "$f")"); done   # before the cd below
else
    while IFS= read -r f; do files+=("$f"); done < <(git diff --cached --name-only --diff-filter=ACMR -- 'Assets/*.cs' ':!Assets/Samples/')
fi
cd "$(dirname "$0")/.." || exit 1
[ "${#files[@]}" -gt 0 ] || exit 0

lookup='(GetComponent|GetComponentInChildren|GetComponentInParent|Find[A-Za-z]*ObjectByType|FindObjectOfType)<[^>]*>\([^)]*\)'
if grep -nE "$lookup[[:space:]]+is[[:space:]]+(\{|[A-Z][A-Za-z0-9_.]*[[:space:]]+[a-z_])" "${files[@]}" /dev/null >&2; then
    echo "A pattern on a Unity lookup passes a missing component on: use TryGetComponent or != null." >&2
    exit 1
fi
