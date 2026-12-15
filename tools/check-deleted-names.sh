#!/usr/bin/env bash
# Fails when a staged change deletes a C# file under Assets/ and a doc still names its class in backticks (`HintBox`, `HintBox.Show()`), so the
# docs describe code that is gone (#279). A moved file is a rename, not a deletion. History may name it: CHANGELOG.md and docs/adr/ are not checked.
#   tools/check-deleted-names.sh      (run from the top of the repository)
set -uo pipefail
failed=0
while IFS= read -r deleted; do
    name=$(basename "$deleted" .cs)
    while IFS= read -r doc; do
        echo "$doc names \`$name\`, whose $deleted this commit deletes." >&2
        failed=1
    done < <(git ls-files -z '*.md' ':!CHANGELOG.md' ':!docs/adr/' | xargs -0 grep -lE "\`$name([.<(][^\`]*)?\`" 2>/dev/null)
done < <(git diff --cached --name-only --diff-filter=D -- 'Assets/*.cs')
exit "$failed"
