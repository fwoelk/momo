#!/usr/bin/env bash
# Runs xr-claw-server-package/install-xr-claw-server.sh against stub uname, brew, curl, ssh, uv and whisper-server in a scratch folder (#324).
#   tools/test/install-xr-claw-server-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT
unset OPENCLAW_SSH OPENCLAW_GATEWAY_TOKEN XRCLAW_BREW XRCLAW_LOGIN_ITEM
unset XRCLAW_SYSTEM_DIR XRCLAW_LAUNCH_AGENTS_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_MODELS_DIR XRCLAW_CACHE_DIR XRCLAW_ECAPA_CACHE HF_HOME UV_CACHE_DIR UV_PYTHON_INSTALL_DIR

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
    cp "$repo/tools/openclaw-server-ssh.sh" "$repo/tools/xrclaw-paths.sh" "$d/pkg/tools/"
    stub uname 'case $1 in -s) echo Darwin ;; -m) echo "${FAKE_ARCH:-arm64}" ;; esac'
    stub brew 'echo "brew $*" >> "$CALLS"'
    stub curl 'echo "curl $*" >> "$CALLS"; while [ $# -gt 0 ]; do [ "$1" = -o ] && echo model > "$2"; shift; done'
    stub ssh 'echo "ssh $*" >> "$CALLS"; [ -z "${FAKE_SSH_FAIL:-}" ] || exit 255; echo "{\"gateway\":{\"auth\":{\"token\":\"secret-token-123\"}}}"'
    stub uv 'echo "uv $*" >> "$CALLS"'
    stub whisper-server ':'
    stub caddy ':'
    stub osascript 'echo "osascript $*" >> "$CALLS"'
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
assert "it writes the SSH target" [ "$(settings OpenClawSsh.txt)" = "ubuntu@192.0.2.7:22" ]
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
assert "a missing tool and 'y': brew installs it" called '^brew install -y whisper-cpp$'
fresh; rm "$d/bin/caddy"; run 'n\n'
assert "missing caddy and 'n': it stops" [ $code != 0 ]
assert "... and installs nothing" not_called '^brew'
fresh; rm "$d/bin/caddy"; run 'y\nubuntu@192.0.2.7\n'
assert "missing caddy and 'y': brew installs caddy" called '^brew install -y caddy$'

fresh; OPENCLAW_SSH=ubuntu@192.0.2.9:2222 run ''
assert "OPENCLAW_SSH set: it asks nothing and succeeds" [ $code = 0 ]
assert "... and writes user@host:port" [ "$(settings OpenClawSsh.txt)" = "ubuntu@192.0.2.9:2222" ]
assert "... and fetches the token with ssh://user@host:port" called '^ssh ssh://ubuntu@192.0.2.9:2222 cat'
fresh; OPENCLAW_SSH=ubuntu@192.0.2.9 run ''
assert "without a port the target is user@host" [ "$(settings OpenClawSsh.txt)" = "ubuntu@192.0.2.9" ]
fresh; mkdir "$d/pkg/UserSettings"; echo b@192.0.2.2 > "$d/pkg/UserSettings/OpenClawSsh.txt"; OPENCLAW_SSH=a@192.0.2.1 run ''
assert "OPENCLAW_SSH wins over the file of an earlier run" [ "$(settings OpenClawSsh.txt)" = "a@192.0.2.1" ]

fresh; run 'ubuntu@192.0.2.7\n'
assert "without XR Claw.app: no Login Item question" not_called '^osascript'
fresh; mkdir "$d/pkg/XR Claw.app"; run 'ubuntu@192.0.2.7\nn\n'
assert "with XR Claw.app and 'n': no Login Item" not_called '^osascript'
fresh; mkdir "$d/pkg/XR Claw.app"; run 'ubuntu@192.0.2.7\ny\n'
assert "with XR Claw.app and 'y': the Login Item points at the app" called 'make login item at end with properties {path:"'"$d"'/pkg/XR Claw.app", hidden:true'

# The XR Claw Installer has asked before its long steps (#149): it gives the answers in the environment.
fresh; rm "$d/bin/whisper-server"; XRCLAW_BREW=y run 'ubuntu@192.0.2.7\n'
assert "XRCLAW_BREW=y: brew installs without asking" called '^brew install -y whisper-cpp$'
assert "... and the input goes to the next question" [ "$(settings OpenClawSsh.txt)" = "ubuntu@192.0.2.7" ]
fresh; mkdir "$d/pkg/XR Claw.app"; XRCLAW_LOGIN_ITEM=y OPENCLAW_SSH=ubuntu@192.0.2.7 run ''
assert "XRCLAW_LOGIN_ITEM=y: the Login Item without asking" called 'make login item'
fresh; mkdir "$d/pkg/XR Claw.app"; XRCLAW_LOGIN_ITEM=n OPENCLAW_SSH=ubuntu@192.0.2.7 run 'y\n'
assert "XRCLAW_LOGIN_ITEM=n: none, whatever the input says" [ "$code" = 0 ]
assert "... no Login Item" not_called '^osascript'

# The XR Claw Installer copies these files into $XRCLAW_SYSTEM_DIR/server and leaves XR Claw.app in Applications; its record names both (#410, #437).
fresh
sys=$d/sys
mkdir -p "$sys/server/tools" "$sys/config" "$sys/data" "$sys/models" "$sys/cache" "$d/Applications/XR Claw.app"
sys_real=$(cd "$sys" && pwd -P)
cp "$repo/xr-claw-server-package/install-xr-claw-server.sh" "$sys/server/"
cp "$repo/tools/openclaw-server-ssh.sh" "$repo/tools/xrclaw-paths.sh" "$sys/server/tools/"
printf '%s\n' v1.2.3 "$sys_real/server" "$d/Applications/XR Claw.app" > "$sys/install"
stub uv 'echo "uv $*" >> "$CALLS"; printf "HF_HOME=%s\nXRCLAW_ECAPA_CACHE=%s\nUV_CACHE_DIR=%s\nUV_PYTHON_INSTALL_DIR=%s\n" "${HF_HOME:-}" "${XRCLAW_ECAPA_CACHE:-}" "${UV_CACHE_DIR:-}" "${UV_PYTHON_INSTALL_DIR:-}" >> "$CALLS.uv.env"'
out=$(printf 'ubuntu@192.0.2.7\ny\n' | PATH="$d/bin:/usr/bin:/bin" HOME="$d/home" CALLS="$d/calls" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$d/launchagents" bash "$sys/server/install-xr-claw-server.sh" 2>&1); code=$?
tray_plist="$d/launchagents/de.haw-kiel.xr-claw-tray.plist"
assert "machine-wide install succeeds" [ $code = 0 ]
assert "... downloads models into system models/ (not HOME)" [ -s "$sys/models/ggml-large-v3-turbo-q5_0.bin" -a -s "$sys/models/ggml-silero-v5.1.2.bin" -a ! -e "$d/home/models" ]
assert "... writes OpenClawSsh.txt into system config/" [ "$(cat "$sys/config/OpenClawSsh.txt" 2>/dev/null)" = "ubuntu@192.0.2.7" ]
assert "... writes OpenClawToken.txt into system config/" [ "$(cat "$sys/config/OpenClawToken.txt" 2>/dev/null)" = "secret-token-123" ]
assert "... does not write UserSettings inside server/" [ ! -e "$sys/server/UserSettings" ]
assert "... OpenClawToken.txt has mode 640" [ "$(stat -f %Lp "$sys/config/OpenClawToken.txt" 2>/dev/null)" = 640 ]
assert "... OpenClawToken.txt has group staff" [ "$(stat -f %Sg "$sys/config/OpenClawToken.txt" 2>/dev/null)" = staff ]
# Run again by another administrator: the first one's token and SSH target cannot be written over, only replaced (#416).
chmod 444 "$sys/config/OpenClawSsh.txt" "$sys/config/OpenClawToken.txt"
out2=$(printf 'ubuntu@192.0.2.7\ny\n' | PATH="$d/bin:/usr/bin:/bin" HOME="$d/home" CALLS="$d/calls" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$d/launchagents" bash "$sys/server/install-xr-claw-server.sh" 2>&1); code2=$?
assert "run again with token and SSH target it cannot write: succeeds and replaces them" bash -c "[ $code2 = 0 ] && [ \"\$(stat -f %Lp '$sys/config/OpenClawToken.txt')\" = 640 ] && [ \"\$(stat -f %Lp '$sys/config/OpenClawSsh.txt')\" = 644 ] && [ ! -e '$sys/config/OpenClawToken.txt.new' ]"
assert "... uv pre-warm receives shared cache env vars" bash -c "grep -qxF 'HF_HOME=$sys_real/cache/huggingface' '$d/calls.uv.env' && grep -qxF 'XRCLAW_ECAPA_CACHE=$sys_real/cache/xrclaw-ecapa' '$d/calls.uv.env' && grep -qxF 'UV_CACHE_DIR=$sys_real/cache/uv/cache' '$d/calls.uv.env' && grep -qxF 'UV_PYTHON_INSTALL_DIR=$sys_real/cache/uv/python' '$d/calls.uv.env'"
assert "... writes machine-wide tray LaunchAgent instead of per-account Login Item" bash -c "[ -f '$tray_plist' ] && plutil -lint -s '$tray_plist' && ! grep -q '^osascript' '$d/calls'"
assert "... tray LaunchAgent has RunAtLoad, opens XR Claw.app, and has mode 644" bash -c "grep -qF '<key>Label</key><string>de.haw-kiel.xr-claw-tray</string>' '$tray_plist' && grep -qF '<key>RunAtLoad</key><true/>' '$tray_plist' && grep -qF '<string>$d/Applications/XR Claw.app</string>' '$tray_plist' && [ \"\$(stat -f %Lp '$tray_plist')\" = 644 ]"
assert "... and it says to open XR Claw.app" bash -c 'grep -q "Or open XR Claw.app" <<< "$1"' _ "$out"
rm -f "$tray_plist"
out=$(printf '' | PATH="$d/bin:/usr/bin:/bin" HOME="$d/home" CALLS="$d/calls" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$d/launchagents" XRCLAW_LOGIN_ITEM=n OPENCLAW_SSH=ubuntu@192.0.2.7 bash "$sys/server/install-xr-claw-server.sh" 2>&1); code=$?
assert "machine-wide install with XRCLAW_LOGIN_ITEM=n writes no tray LaunchAgent" bash -c "[ $code = 0 ] && [ ! -e '$tray_plist' ]"
fresh; mkdir -p "$d/Applications/XR Claw.app" "$d/other-sys"; printf '%s\n' v1.2.3 /elsewhere "$d/Applications/XR Claw.app" > "$d/other-sys/install"
XRCLAW_SYSTEM_DIR="$d/other-sys" run 'ubuntu@192.0.2.7\n'
assert "the record of another folder: no Login Item question" not_called '^osascript'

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
