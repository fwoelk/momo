#!/usr/bin/env bash
# Runs tools/build-xr-claw-server-package.sh against a scratch git repo: the tarball holds install-xr-claw-server.sh, README.md, the start script and the
# files it runs, in their repo layout; it replaces only the XR Claw Server package in dist/; it refuses a secret (#324).
#   tools/test/build-xr-claw-server-package-test.sh
set -euo pipefail
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

r="$scratch/repo"
mkdir -p "$r/tools/voice_analysis" "$r/tools/tts" "$r/xr-claw-server-package" "$r/dist" "$r/UserSettings"
cp "$repo/tools/build-xr-claw-server-package.sh" "$repo/tools/package.sh" "$r/tools/" 2>/dev/null || true
for f in xr-claw-server-package/install-xr-claw-server.sh xr-claw-server-package/uninstall-xr-claw-server.sh start-xr-claw-services.sh xr-claw-autostart.sh; do echo '#!/bin/sh' > "$r/$f"; chmod +x "$r/$f"; done
echo "readme" > "$r/xr-claw-server-package/README.md"
for f in tools/openclaw-server-ssh.sh tools/voice_analysis/voice_analysis_server.py tools/tts/tts_server.py tools/other.sh; do echo "$f" > "$r/$f"; done
printf 'tok-1234567890abcdef\n' > "$r/UserSettings/OpenClawToken.txt"
printf 'UserSettings/\n' > "$r/.gitignore"
echo old > "$r/dist/xr-claw-server-v0.tar.gz"
echo other > "$r/dist/xr-claw-openclaw-server-v0.tar.gz"
git -C "$r" init -q -b main
git -C "$r" config user.email "test@example.com"; git -C "$r" config user.name "Test"
git -C "$r" add -A; git -C "$r" commit -q -m v1; git -C "$r" tag v1

build() { "$r/tools/build-xr-claw-server-package.sh" "$@" > "$scratch/log" 2>&1; }
tarball="$r/dist/xr-claw-server-v1.tar.gz"
build || true
assert "on the tag, the tarball is dist/xr-claw-server-<tag>.tar.gz" [ -f "$tarball" ]
files=$(tar -tzf "$tarball" 2>/dev/null | grep -v '/$' | sed 's|^xr-claw-server-v1/||' | LC_ALL=C sort | tr '\n' ' ')
assert "it holds the installer, the start script and what it runs" [ "$files" = "README.md install-xr-claw-server.sh start-xr-claw-services.sh tools/openclaw-server-ssh.sh tools/tts/tts_server.py tools/voice_analysis/voice_analysis_server.py uninstall-xr-claw-server.sh xr-claw-autostart.sh " ]
for f in install-xr-claw-server.sh start-xr-claw-services.sh xr-claw-autostart.sh; do
    assert "$f is executable" bash -c "tar -tvzf '$tarball' | grep -qE '^-rwx.* xr-claw-server-v1/$f$'"
done
assert "the earlier XR Claw Server package is gone" [ ! -e "$r/dist/xr-claw-server-v0.tar.gz" ]
assert "the OpenClaw Server package stays" [ -f "$r/dist/xr-claw-openclaw-server-v0.tar.gz" ]

echo "use tok-1234567890abcdef" >> "$r/xr-claw-server-package/README.md"
mkdir "$scratch/out"
assert "the token of UserSettings in a file: refused" bash -c "! '$r/tools/build-xr-claw-server-package.sh' --output '$scratch/out' > /dev/null 2>&1"
assert "... and no tarball is left" [ -z "$(ls "$scratch/out")" ]

echo "$pass passed, $fail failed"
[ $fail = 0 ]
