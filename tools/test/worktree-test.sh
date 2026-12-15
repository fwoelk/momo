#!/usr/bin/env bash
# Runs tools/worktree.sh against a temporary git repo to verify worktree setup and configuration.
#   tools/test/worktree-test.sh
set -euo pipefail
# Unset git hook environment variables so git commands target the scratch repo
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
cleanup() {
    rm -rf "$scratch" "${scratch}-test-branch"
}
trap cleanup EXIT

pass=0 fail=0

assert() {
    local name=$1; shift
    if "$@"; then
        pass=$((pass+1))
        echo "ok   $name"
    else
        fail=$((fail+1))
        echo "FAIL: $name"
    fi
}

# Setup dummy git repo
git -C "$scratch" init -q -b main
git -C "$scratch" config user.email "test@example.com"
git -C "$scratch" config user.name "Test"
echo "hello" > "$scratch/file.txt"
git -C "$scratch" add file.txt
git -C "$scratch" commit -q -m "initial"
mkdir -p "$scratch/tools"
cp "$repo/tools/worktree.sh" "$scratch/tools/worktree.sh"
chmod +x "$scratch/tools/worktree.sh"
git -C "$scratch" add tools/worktree.sh
git -C "$scratch" commit -q -m "add worktree.sh"

# The stub graphify notes where it ran.
mkdir "$scratch/bin"
printf '#!/bin/sh\necho "$* in $(pwd -P)" > "%s/graphify-call"\necho noise\n' "$scratch" > "$scratch/bin/graphify"
chmod +x "$scratch/bin/graphify"

# The untracked settings of the gateway come along: the token and the SSH target (#324, ADR 0030).
mkdir "$scratch/UserSettings"
echo "tok" > "$scratch/UserSettings/OpenClawToken.txt"
echo "me@gateway.test" > "$scratch/UserSettings/OpenClawGatewaySsh.txt"

# A Library with a build cache for Android and for the Editor.
mkdir -p "$scratch/Library/Bee/Android" "$scratch/Library/Bee/artifacts"
touch "$scratch/Library/Bee/Android/stale" "$scratch/Library/Bee/artifacts/editor"

# Run worktree.sh to create a branch
target=$(cd "$scratch" && PATH="$scratch/bin:$PATH" ./tools/worktree.sh test-branch)

assert "worktree directory created" [ -d "$target" ]
assert "the Library is cloned" [ -f "$target/Library/Bee/artifacts/editor" ]
assert "the Android build cache is not cloned" [ ! -e "$target/Library/Bee/Android" ]
assert "the knowledge graph is built in the new worktree" [ "$(cat "$scratch/graphify-call")" = "update . in $(cd "$target" && pwd -P)" ]

assert "the gateway token is copied" [ "$(cat "$target/UserSettings/OpenClawToken.txt")" = "tok" ]
assert "the gateway SSH target is copied" [ "$(cat "$target/UserSettings/OpenClawGatewaySsh.txt")" = "me@gateway.test" ]

echo "$pass passed, $fail failed"
[ $fail = 0 ]
