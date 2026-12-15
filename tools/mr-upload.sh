#!/usr/bin/env bash
# Uploads files (screenshots, logs) to this repo's GitLab project and prints the Markdown that embeds each one, for a
# merge request description or a note. Uses glab's token for the host of the `origin` remote.
#
#     tools/mr-upload.sh <file>...
set -euo pipefail
[ $# -gt 0 ] || { echo "usage: $0 <file>..." >&2; exit 2; }

remote=$(git remote get-url origin)                                   # git@host:group/repo.git or https://host/group/repo.git
host=$(sed -E 's#^(https?://|[^@]+@)##; s#[:/].*##' <<< "$remote")
project=$(sed -E 's#^(https?://[^/]+/|[^:]+:)##; s#\.git$##' <<< "$remote" | sed 's#/#%2F#g')
token=$(glab config get token --host "$host")

for file in "$@"; do
    curl -sf -H "PRIVATE-TOKEN: $token" -F "file=@$file" "https://$host/api/v4/projects/$project/uploads" \
        | python3 -c 'import json, sys; print(json.load(sys.stdin)["markdown"])'
done
