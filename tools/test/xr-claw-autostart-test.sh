#!/usr/bin/env bash
# Runs xr-claw-autostart.sh in a scratch home against stub launchctl, ssh, multipass, uv, whisper-server and curl (#392).
#   tools/test/xr-claw-autostart-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(cd "$(mktemp -d)" && pwd -P)
trap 'rm -rf "${scratch:?}"' EXIT
unset OPENCLAW_GATEWAY_SSH XRCLAW_AUTOSTART

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

# fresh [folder]: a package folder, a home and the stubs.
fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX")
    h=$d/home pkg=$d/${1:-pkg}
    plist=$h/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist
    mkdir -p "$h" "$pkg/tools" "$pkg/UserSettings" "$d/bin" "$d/tmp"
    cp "$repo/xr-claw-autostart.sh" "$pkg/"; cp "$repo/tools/openclaw-server-ssh.sh" "$pkg/tools/"
    echo openclaw@10.0.0.2 > "$pkg/UserSettings/OpenClawGatewaySsh.txt"
    echo token > "$pkg/UserSettings/OpenClawToken.txt"
    : > "$d/calls"
    cat > "$d/bin/launchctl" <<'SH'
#!/bin/sh
echo "launchctl $*" >> "$CASE/calls"
case "$1" in
    print) [ -e "$CASE/loaded" ] || exit 1; [ -e "$CASE/crashing" ] || echo "state = running" ;;
    bootstrap) touch "$CASE/loaded" ;;
    bootout) rm -f "$CASE/loaded" ;;
esac
SH
    # ssh: "-O check" answers while $CASE/tunnel exists; a login fails while $CASE/no_login exists.
    cat > "$d/bin/ssh" <<'SH'
#!/bin/sh
echo "ssh $*" >> "$CASE/calls"
case "$*" in *"-O check"*) [ -e "$CASE/tunnel" ] ;; *) [ ! -e "$CASE/no_login" ] ;; esac
SH
    printf '#!/bin/sh\necho "multipass $*" >> "$CASE/calls"\n[ "$1" != info ] || echo "IPv4:           10.0.0.2"\n' > "$d/bin/multipass"
    for f in uv whisper-server curl; do printf '#!/bin/sh\nexit 0\n' > "$d/bin/$f"; done
    # The firewall is on; its rules are $CASE/rules, one allowed program per line. sudo runs the command.
    cat > "$d/bin/socketfilterfw" <<'SH'
#!/bin/sh
case "$1" in
    --getglobalstate) if [ -e "$CASE/firewall_off" ]; then echo "Firewall is disabled. (State = 0)"; else echo "Firewall is enabled. (State = 1)"; fi ;;
    --listapps) n=0; while read -r p; do n=$((n+1)); printf '%s : %s \n             (Allow incoming connections)\n' $n "$p"; done < "$CASE/rules" ;;
    --add) echo "firewall $*" >> "$CASE/calls" ;;
    --unblockapp) echo "firewall $*" >> "$CASE/calls"; echo "$2" >> "$CASE/rules" ;;
esac
SH
    printf '#!/bin/sh\n[ ! -e "$CASE/no_sudo" ] && exec "$@"\n' > "$d/bin/sudo"
    : > "$d/rules"
    chmod +x "$d/bin/"*
}
run() { out=$(CASE="$d" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$d/bin:/usr/bin:/bin" HOME="$h" TMPDIR="$d/tmp" "$pkg/xr-claw-autostart.sh" "$@" 2>&1); code=$?; }
has() { grep -qF -- "$1" "$plist"; }
refused() { [ $code != 0 ] && [ ! -e "$plist" ] && grep -q -- "$1" <<< "$out"; }

fresh; run enable
assert "enable succeeds" [ $code = 0 ]
assert "... with a valid plist" plutil -lint -s "$plist"
assert "... in Wi-Fi mode, with a warning" bash -c "grep -q '<string>--wifi</string>' '$plist' && grep -q 'every network' <<< \"$out\""
assert "... and loads it" [ -e "$d/loaded" ]
run status; assert "status names the mode and the services" grep -q 'Mode: Wi-Fi' <<< "$out"
touch "$d/crashing"; run status; assert "status says when the server is not running" grep -q 'not running' <<< "$out"
rm "$d/crashing"
run stop; assert "stop unloads and keeps the plist" bash -c "[ ! -e '$d/loaded' ] && [ -e '$plist' ]"
touch "$d/tunnel"; run start; assert "start is refused beside a server started by hand" bash -c "[ $code != 0 ] && [ ! -e '$d/loaded' ]"
rm "$d/tunnel"
run start; assert "start loads it again" [ -e "$d/loaded" ]
run disable; assert "disable unloads and removes the plist" bash -c "[ ! -e '$d/loaded' ] && [ ! -e '$plist' ]"

# The firewall (Wi-Fi mode): a program without a rule gets one, since nobody answers macOS for a background program.
fresh; run enable
assert "a program without a firewall rule gets one" grep -q -- "firewall --unblockapp .*/bin/whisper-server" "$d/calls"
: > "$d/calls"; run enable
assert "... once" bash -c "! grep -q firewall '$d/calls'"
: > "$d/rules"; run status; assert "status names a program without a rule" grep -q 'no rule allows .*whisper-server' <<< "$out"
fresh; app=$d/fw/Resources/Python.app/Contents/MacOS; mkdir -p "$d/fw/bin" "$app"; : > "$d/fw/bin/python3"; : > "$app/Python"; chmod +x "$app/Python"
printf '#!/bin/sh\necho "%s"\n' "$d/fw/bin/python3" > "$d/bin/uv"; run enable
assert "a framework Python: the rule is for the program that runs" grep -q -- 'firewall --unblockapp .*Python.app/Contents/MacOS/Python' "$d/calls"
fresh; touch "$d/firewall_off"; run enable; assert "a firewall that is off needs no rule" bash -c "! grep -q firewall '$d/calls'"
fresh; run enable --cable; assert "cable mode needs no rule" bash -c "! grep -q firewall '$d/calls'"
fresh; touch "$d/no_sudo"; run enable; assert "refused when the rule cannot be added" refused 'firewall rules'

fresh; echo openclaw@gateway.example > "$pkg/UserSettings/OpenClawGatewaySsh.txt"; run enable --cable --voiceprints "/v/a & b.json"
assert "--cable: no --wifi" bash -c "[ -e '$plist' ] && ! grep -q -- '--wifi' '$plist'"
assert "the voiceprints path is escaped" has '<string>/v/a &amp; b.json</string>'

fresh; HF_HOME="/disk/hf" run enable --cable
assert "a custom Hugging Face cache is carried over" has '<key>HF_HOME</key><string>/disk/hf</string>'
fresh; run enable --voiceprints "$h/Documents/v.json"; assert "refused with voiceprints in Documents" refused 'voiceprints'
fresh; touch "$d/no_login"; run enable; assert "refused when SSH login needs a prompt" refused 'needs a prompt'
fresh Downloads; h=$d; plist=$h/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist
mv "$d/Downloads" "$d/pkg.tmp"; mkdir "$d/Downloads"; mv "$d/pkg.tmp" "$d/Downloads/pkg"; pkg=$d/Downloads/pkg
run enable; assert "refused in Downloads" refused 'Downloads'
fresh; rm "$pkg/UserSettings/OpenClawToken.txt"; run enable; assert "refused in Wi-Fi mode without a token" refused 'token'
fresh; touch "$d/tunnel"; run enable; assert "refused beside a server started by hand" refused 'Ctrl+C'

# What launchd runs: the server with its options, a capped log, and it ends with the server.
fresh
printf '#!/bin/sh\necho "start $*" >> "$CASE/calls"\nsleep 1\nhead -c 11000000 /dev/zero >> "$HOME/Library/Logs/xrclaw-server.log"\nsleep 1\n' > "$pkg/start-xr-claw-services.sh"
chmod +x "$pkg/start-xr-claw-services.sh"
mkdir -p "$h/Library/Logs"
SECONDS=0; XRCLAW_LOG_CHECK_SECONDS=0.2 run run --wifi
assert "run closes a leftover tunnel first" grep -q -- '-O exit' "$d/calls"
assert "... starts the server with its options" grep -qx 'start --wifi' "$d/calls"
assert "... caps the log while it runs" [ "$(wc -c < "$h/Library/Logs/xrclaw-server.log")" -lt 10000000 ]
assert "... and ends with it" [ "$SECONDS" -lt 15 ]

echo "$pass passed, $fail failed"
[ $fail = 0 ]
