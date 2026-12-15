#!/usr/bin/env bash
# Fails when a relative Markdown link or image in a tracked .md file does not resolve to a file or directory.
# Checks inline links and images, and reference-style link definitions, outside fenced code blocks.
# External URLs and anchors alone are ignored.
#   tools/check-docs.sh [files...]     (default: every tracked .md file)
set -uo pipefail
cd "$(dirname "$0")/.." || exit 1

files=()
if [ "$#" -gt 0 ]; then
    files=("$@")
else
    while IFS= read -r f; do files+=("$f"); done < <(git ls-files '*.md')
fi
[ "${#files[@]}" -gt 0 ] || exit 0

failed=0
for file in "${files[@]}"; do
    [ -f "$file" ] || continue
    dir=$(dirname "$file")
    body=$(awk '/^[[:space:]]*(```|~~~)/ { fence = !fence; next } !fence' "$file")
    while IFS= read -r target; do
        path=${target%%#*}                  # drop the anchor
        path=${path#<}                      # drop link-destination brackets
        path=${path%>}
        path=${path%% \"*}                  # drop a title
        path=${path%% \'*}
        [ -n "$path" ] || continue
        case "$path" in
            http://*|https://*|mailto:*|ftp://*) continue ;;
        esac
        if [ ! -e "$dir/$path" ]; then
            echo "$file: broken link: $target" >&2
            failed=1
        fi
    done < <(
        printf '%s\n' "$body" | grep -oE '\]\([^)]+\)' | sed -e 's/^](//' -e 's/)$//'
        printf '%s\n' "$body" | sed -nE 's/^[[:space:]]*\[[^]]+\]:[[:space:]]*([^[:space:]]+).*/\1/p'
    )
done

exit "$failed"
