#!/usr/bin/env bash
# Runs xr-claw-server-package/install-xr-claw-server.sh against stub uname, brew, curl, ssh, uv and whisper-server in a scratch folder (#324).
#   tools/test/install-xr-claw-server-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT
unset OPENCLAW_GATEWAY_SSH OPENCLAW_GATEWAY_TOKEN GW_USER GW_HOST GW_PORT

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

# fresh: a new unpacked package, home and stubs in their own folder $d.
fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX")
    mkdir -p "$d/pkg/tools" "$d/home" "$d/bin"; : > "$d/calls"
    cp "$repo/xr-claw-server-package/install-xr-claw-server.sh" "$d/pkg/" 2>/dev/null
    cp "$repo/tools/openclaw-server-ssh.sh" "$d/pkg/tools/"
    stub uname 'case $1 in -s) echo Darwin ;; -m) echo "${FAKE_ARCH:-arm64}" ;; esac'
    stub brew 'echo "brew $*" >> "$CALLS"'
    stub curl 'echo "curl $*" >> "$CALLS"; while [ $# -gt 0 ]; do [ "$1" = -o ] && echo model > "$2"; shift; done'
    stub ssh 'echo "ssh $*" >> "$CALLS"; [ -z "${FAKE_SSH_FAIL:-}" ] || exit 255; echo "{\"gateway\":{\"auth\":{\"token\":\"secret-token-123\"}}}"'
    stub uv 'echo "uv $*" >> "$CALLS"'
    stub whisper-server ':'
}
stub() { printf '#!/bin/sh\n%s\n' "$2" > "$d/bin/$1"; chmod +x "$d/bin/$1"; }
# run <stdin> [args]
run() {
    local input=$1; shift
    out=$(printf '%b' "$input" | PATH="$d/bin:/usr/bin:/bin" HOME="$d/home" CALLS="$d/calls" bash "$d/pkg/install-xr-claw-server.sh" "$@" 2>&1); code=$?
}
called() { grep -q "$1" "$d/calls"; }
not_called() { ! grep -q "$1" "$d/calls"; }
settings() { cat "$d/pkg/UserSettings/$1" 2>/dev/null; }

fresh; run 'ubuntu@192.0.2.7:22\n'
assert "a first run succeeds" [ $code = 0 ]
assert "it writes the SSH target" [ "$(settings OpenClawGatewaySsh.txt)" = "ubuntu@192.0.2.7:22" ]
assert "it writes the token" [ "$(settings OpenClawToken.txt)" = "secret-token-123" ]
assert "the token file has mode 600" [ "$(stat -f %Lp "$d/pkg/UserSettings/OpenClawToken.txt" 2>/dev/null)" = 600 ]
assert "the token is never printed" [ "${out/secret-token-123/}" = "$out" ]
assert "ssh gets the port as an ssh:// destination" called 'ssh ssh://ubuntu@192.0.2.7:22 cat .openclaw/openclaw.json'
assert "it downloads both models" [ -s "$d/home/models/ggml-large-v3-turbo-q5_0.bin" -a -s "$d/home/models/ggml-silero-v5.1.2.bin" ]
assert "it fetches the voice analysis server's packages" called 'uv run tools/voice_analysis/voice_analysis_server.py --help'
assert "it fetches the TTS server's packages" called 'uv run tools/tts/tts_server.py --help'
assert "with the tools there, brew installs nothing" not_called '^brew'
assert "it says how to start" [ "${out/.\/start-xr-claw-services.sh/}" != "$out" ]

: > "$d/calls"; run ''
assert "a re-run asks nothing and succeeds" [ $code = 0 ]
assert "... and downloads no model again" not_called '^curl'

fresh; rm "$d/bin/uv"; run 'n\n'
assert "a missing tool and 'n': it stops" [ $code != 0 ]
assert "... and installs nothing" not_called '^brew'
fresh; rm "$d/bin/whisper-server"; run 'y\nubuntu@192.0.2.7\n'
assert "a missing tool and 'y': brew installs it" called '^brew install whisper-cpp$'

fresh; GW_USER=ubuntu GW_HOST=192.0.2.9 GW_PORT=2222 run ''
assert "GW_USER, GW_HOST and GW_PORT set: it asks nothing and succeeds" [ $code = 0 ]
assert "... and writes user@host:port" [ "$(settings OpenClawGatewaySsh.txt)" = "ubuntu@192.0.2.9:2222" ]
fresh; GW_USER=ubuntu GW_HOST=192.0.2.9 run ''
assert "without GW_PORT the target is user@host" [ "$(settings OpenClawGatewaySsh.txt)" = "ubuntu@192.0.2.9" ]
fresh; GW_HOST=192.0.2.9 run 'ubuntu@192.0.2.7\n'
assert "GW_HOST without GW_USER: it asks" [ "$(settings OpenClawGatewaySsh.txt)" = "ubuntu@192.0.2.7" ]
fresh; OPENCLAW_GATEWAY_SSH=a@192.0.2.1 GW_USER=ubuntu GW_HOST=192.0.2.9 run ''
assert "OPENCLAW_GATEWAY_SSH wins over the GW_ variables" [ "$(settings OpenClawGatewaySsh.txt)" = "a@192.0.2.1" ]

fresh; FAKE_SSH_FAIL=1 run 'ubuntu@192.0.2.7\n'
assert "when ssh fails, it stops" [ $code != 0 ]
assert "... and writes no settings" [ ! -e "$d/pkg/UserSettings" ]
fresh; run 'nonsense\n'
assert "a target without user@host is refused" [ $code != 0 ]
fresh; FAKE_ARCH=x86_64 run ''
assert "an Intel Mac is refused" [ $code != 0 ]
fresh; run '' --foo
assert "an argument is refused" [ $code != 0 ]

echo "$pass passed, $fail failed"
[ $fail = 0 ]
