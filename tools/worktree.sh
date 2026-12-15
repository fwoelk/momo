#!/usr/bin/env bash
# Creates a git worktree next to the repo that Unity can open without re-importing every asset.
#
#   tools/worktree.sh <branch> [base]
#
# The worktree lands in ../XRClaw-<branch> (slashes become dashes). An existing branch is checked out; a new one is
# created from <base> (default: the current HEAD). Library/ is cloned copy-on-write (instant on APFS, no extra disk
# until it changes), without the files of the main checkout's running Editor and without its Android build cache. The gateway token in
# UserSettings/, which git doesn't track, is copied too, and the knowledge graph is built (graphify-out/, a few seconds).
# Prints the worktree's path.
set -euo pipefail

branch=${1:?usage: tools/worktree.sh <branch> [base]}
base=${2:-HEAD}
repo=$(git rev-parse --show-toplevel)
target="$(dirname "$repo")/$(basename "$repo")-${branch//\//-}"

if git -C "$repo" show-ref --verify --quiet "refs/heads/$branch"; then
    git -C "$repo" worktree add "$target" "$branch" >&2
else
    git -C "$repo" worktree add -b "$branch" "$target" "$base" >&2
fi

if [ -d "$repo/Library" ]; then
    cp -c -R "$repo/Library" "$target/Library"
    # Both belong to the main checkout's running Editor; copied, they make Unity think the worktree is open there.
    rm -rf "$target/Library/Pipeline" "$target/Library/EditorInstance.json"
    # The Android build cache belongs to the main checkout's sources: an APK built from a copy of it can stop at
    # XR_SESSION_STATE_READY (#204, #275), so the first headset build of a worktree starts cold.
    rm -rf "$target/Library/Bee/Android"
fi
for f in OpenClawToken.txt OpenClawGatewaySsh.txt; do
    if [ -f "$repo/UserSettings/$f" ]; then
        mkdir -p "$target/UserSettings"
        cp "$repo/UserSettings/$f" "$target/UserSettings/"
    fi
done

if command -v graphify > /dev/null; then
    (cd "$target" && graphify update .) > /dev/null 2>&1 || echo "graphify update failed in $target: no knowledge graph there." >&2
fi

echo "$target"
