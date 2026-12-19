#!/usr/bin/env bash
# Publishes a snapshot of main to GitHub without its history: one commit on the local branch `public` per run, pushed to
# the remote `github` (GitHub's history is public's, the GitLab commits stay private; only this direction syncs).
#
#   tools/publish-github.sh [-m <message>] [--push] [<ref>]
#
# <ref> defaults to main. The commit carries the tree of <ref> minus the paths of tools/github-exclude.txt, and has the
# previous `public` commit as its parent (none on the first run). It is built with a temporary index, so neither the
# working tree nor the checked-out branch changes. The run stops, committing nothing, when the tree still contains one
# of the FORBIDDEN patterns (private addresses and paths) or equals the last published tree.
# Without --push, only the local branch moves: inspect it with `git log public` and `git diff public~ public`.
# --push needs the remote: git remote add github git@github.com:<user>/<repo>.git. It never forces: GitHub's main must
# be an ancestor of public.
set -euo pipefail

BRANCH=public
REMOTE=github

# Private data the tree must not contain. The OpenClaw Server's host and home directory are not written here, or this script would
# publish them: they come from the configured SSH target (tools/openclaw-server-ssh.sh, #314). Without a target they are not checked.
# /Users/ is this account's home only: tests and scripts name made-up ones.
FORBIDDEN="/Users/$(id -un)([^A-Za-z0-9._-]|\$)|glpat-|ghp_|BEGIN [A-Z ]*PRIVATE KEY"
if target=$(source "$(dirname "${BASH_SOURCE[0]}")/openclaw-server-ssh.sh" > /dev/null 2>&1 && echo "$OPENCLAW_SSH_USER $OPENCLAW_SSH_HOST"); then
    user=${target% *}; host=${target#* }
    FORBIDDEN="$FORBIDDEN|$(printf '%s' "$host" | sed 's/[.]/\\./g')|/home/$user"
else
    echo "Warning: OPENCLAW_SSH is not set, so the OpenClaw Server's address and home directory are not checked." >&2
fi

message="" push=0 ref=main
while [ $# -gt 0 ]; do
    case $1 in
        -m) message=${2:?-m needs a message}; shift 2 ;;
        --push) push=1; shift ;;
        -*) echo "usage: tools/publish-github.sh [-m <message>] [--push] [<ref>]" >&2; exit 2 ;;
        *) ref=$1; shift ;;
    esac
done

cd "$(git rev-parse --show-toplevel)"
git rev-parse --verify --quiet "$ref^{commit}" > /dev/null || { echo "No such ref: $ref" >&2; exit 1; }
exclude=$(git show "$ref:tools/github-exclude.txt" 2>/dev/null || cat tools/github-exclude.txt)

index=$(mktemp -u)
trap 'rm -f "$index"' EXIT
export GIT_INDEX_FILE=$index
git read-tree "$ref"
while IFS= read -r path; do
    case $path in ''|'#'*) continue ;; esac
    git rm --cached -r -q --ignore-unmatch -- "$path"
done <<< "$exclude"
tree=$(git write-tree)
unset GIT_INDEX_FILE

if hits=$(git grep -nIE "$FORBIDDEN" "$tree" -- . ':!tools/publish-github.sh'); then
    echo "Not published: the tree still contains private data. Fix it on main, or exclude the path in tools/github-exclude.txt:" >&2
    echo "$hits" | sed "s/^$tree://" | cut -c1-200 >&2
    exit 1
fi

parent=$(git rev-parse --verify --quiet "refs/heads/$BRANCH" || true)
if [ -n "$parent" ] && [ "$(git rev-parse "$parent^{tree}")" = "$tree" ]; then
    echo "Nothing new: $BRANCH already has the tree of $ref."
else
    version=$(git describe --tags --always "$ref")
    [ -n "$message" ] || message="Sync with $version"
    commit=$(git commit-tree "$tree" ${parent:+-p "$parent"} -m "$message")
    git update-ref -m "publish-github: $message" "refs/heads/$BRANCH" "$commit"
    echo "$BRANCH is now $(git rev-parse --short "$commit"): $message"
fi

if [ "$push" = 1 ]; then
    git remote get-url "$REMOTE" > /dev/null 2>&1 || { echo "No remote '$REMOTE': git remote add $REMOTE git@github.com:<user>/<repo>.git" >&2; exit 1; }
    git push "$REMOTE" "$BRANCH:main"
fi
