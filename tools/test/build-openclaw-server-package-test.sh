#!/usr/bin/env bash
# Runs tools/build-openclaw-server-package.sh against a scratch git repo: the tarball is named after `git describe --tags --dirty`,
# holds the tracked package files of the working tree (not untracked files) under one top-level folder with install.sh
# executable, lands in dist/ and replaces the tarball there; the build refuses files that carry a secret (the token or the
# SSH target from UserSettings/ or its host, an API key or a private key) and leaves no tarball then (#324,
# ADR 0030).
#   tools/test/build-openclaw-server-package-test.sh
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

r="$scratch/repo"
mkdir -p "$r/tools" "$r/openclaw-server-package" "$r/agent" "$r/openclaw-plugin/src" "$r/UserSettings" "$r/Assets"
cp "$repo/tools/build-openclaw-server-package.sh" "$repo/tools/package.sh" "$r/tools/" 2>/dev/null || true
echo '#!/bin/sh' > "$r/openclaw-server-package/install.sh"; chmod +x "$r/openclaw-server-package/install.sh"
echo '{}' > "$r/openclaw-server-package/openclaw.template.json"
echo "readme v1" > "$r/openclaw-server-package/README.md"
echo "soul v1" > "$r/agent/SOUL.md"
echo "plugin v1" > "$r/openclaw-plugin/package.json"
echo "src" > "$r/openclaw-plugin/src/index.ts"
echo "scene" > "$r/Assets/Main.unity"
printf 'tok-1234567890abcdef\n' > "$r/UserSettings/OpenClawToken.txt"
printf 'someone@gateway.test\n' > "$r/UserSettings/OpenClawGatewaySsh.txt"
printf 'UserSettings/\nnode_modules/\n' > "$r/.gitignore"
git -C "$r" init -q -b main
git -C "$r" config user.email "test@example.com"; git -C "$r" config user.name "Test"
git -C "$r" add -A; git -C "$r" commit -q -m v1; git -C "$r" tag v1
# An untracked file, which may never reach the tarball.
mkdir -p "$r/openclaw-plugin/node_modules/x"; echo junk > "$r/openclaw-plugin/node_modules/x/i.js"

build() { "$r/tools/build-openclaw-server-package.sh" "$@" > "$scratch/log" 2>&1; }
packages() { ls "$r/dist" 2>/dev/null | grep '^xr-claw-openclaw-server-.*\.tar\.gz$' || true; }

build || true
tarball="$r/dist/xr-claw-openclaw-server-v1.tar.gz"
assert "on the tag, the tarball is dist/xr-claw-openclaw-server-<tag>.tar.gz" [ -f "$tarball" ]
assert "it prints the tarball's path" bash -c "grep -qx '$tarball' '$scratch/log'"
files=$(tar -tzf "$tarball" 2>/dev/null | sed 's|^xr-claw-openclaw-server-v1/||' | sort)
assert "the tarball holds one top-level folder" bash -c "! tar -tzf '$tarball' | grep -qv '^xr-claw-openclaw-server-v1/'"
assert "install.sh, template and README are at the top of the folder" \
    bash -c "grep -qx 'install.sh' <<<'$files' && grep -qx 'openclaw.template.json' <<<'$files' && grep -qx 'README.md' <<<'$files'"
assert "the plugin and the persona core are in it" \
    bash -c "grep -qx 'openclaw-plugin/package.json' <<<'$files' && grep -qx 'openclaw-plugin/src/index.ts' <<<'$files' && grep -qx 'agent/SOUL.md' <<<'$files'"
assert "nothing else of the repo, and no untracked file, is in it" bash -c "! grep -q 'Assets\\|UserSettings\\|tools/\\|node_modules\\|dist' <<<'$files'"
assert "install.sh is executable" bash -c "tar -tvzf '$tarball' | grep -E '^-rwx.* xr-claw-openclaw-server-v1/install.sh$' > /dev/null"
assert "a tag argument is refused: the package is always the checkout's" bash -c "! '$r/tools/build-openclaw-server-package.sh' v1 > /dev/null 2>&1"

# A commit after the tag, with the tarball committed: the name is git describe's, and the old tarball is replaced.
git -C "$r" add dist; echo "readme v2" > "$r/openclaw-server-package/README.md"; git -C "$r" commit -qam v2
v2="xr-claw-openclaw-server-$(git -C "$r" describe --tags --dirty).tar.gz"
build || true
assert "after the tag, the name is git describe's (v1-1-g<hash>)" bash -c "[[ '$v2' == xr-claw-openclaw-server-v1-1-g*.tar.gz ]] && [ -f '$r/dist/$v2' ]"
assert "... and the old tarball is gone: dist/ holds one package" [ "$(packages)" = "$v2" ]

# An uncommitted change of a package file: it is packed, and the name says -dirty.
git -C "$r" add dist; git -C "$r" commit -qm "package v2"
echo "readme working tree" > "$r/openclaw-server-package/README.md"
build || true
dirty=$(packages)
assert "an uncommitted change gives a -dirty name" bash -c "[[ '$dirty' == *-dirty.tar.gz ]]"
assert "... and its content is in the tarball" \
    bash -c "[ \"\$(tar -xzOf '$r/dist/$dirty' '${dirty%.tar.gz}/README.md')\" = 'readme working tree' ]"
git -C "$r" checkout -q -- openclaw-server-package/README.md

# refuses <file> <line>: a package file with <line> in it is refused, and dist/ keeps what it had.
refuses() {
    local file=$1 line=$2 before; before=$(packages)
    echo "$line" >> "$r/$file"
    ! build; local refused=$?
    git -C "$r" checkout -q -- "$file"
    [ $refused = 0 ] && [ "$(packages)" = "$before" ] && grep -q "${file##*/}" "$scratch/log"
}
assert "the token of UserSettings in a file: refused" refuses agent/SOUL.md "use tok-1234567890abcdef"
assert "the SSH target of UserSettings in a file: refused" refuses openclaw-server-package/README.md "ssh someone@gateway.test"
assert "the host of the SSH target in UserSettings, alone in a file: refused" refuses openclaw-server-package/README.md "ssh gateway.test"
assert "an Anthropic API key in a file: refused" refuses openclaw-server-package/openclaw.template.json "sk-ant-api03-abcdefghijklmnop"
assert "an OpenAI project key in a file: refused" refuses openclaw-server-package/README.md "sk-proj-abcdefghijklmnopqrstuvwxyz0123456789ABCD"
assert "a private key in a file: refused" refuses agent/SOUL.md "-----BEGIN OPENSSH ""PRIVATE KEY-----"

# A loopback target (a test container behind a tunnel) is no secret: files may name 127.0.0.1.
printf 'me@127.0.0.1:2222\n' > "$r/UserSettings/OpenClawGatewaySsh.txt"
echo "listen on 127.0.0.1" >> "$r/agent/SOUL.md"
assert "a loopback SSH target does not refuse files that name 127.0.0.1" build
git -C "$r" checkout -q -- agent/SOUL.md

echo "$pass passed, $fail failed"
[ $fail = 0 ]
