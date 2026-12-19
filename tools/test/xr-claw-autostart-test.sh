#!/usr/bin/env bash
# Runs xr-claw-autostart.sh in a scratch home against stub launchctl, ssh, multipass, uv, whisper-server and curl (#392).
#   tools/test/xr-claw-autostart-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(cd "$(mktemp -d)" && pwd -P)
trap 'rm -rf "${scratch:?}"' EXIT
unset OPENCLAW_SSH XRCLAW_AUTOSTART XRCLAW_SYSTEM_DIR XRCLAW_LAUNCH_AGENTS_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_MODELS_DIR XRCLAW_CACHE_DIR XRCLAW_ECAPA_CACHE HF_HOME UV_CACHE_DIR UV_PYTHON_INSTALL_DIR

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
    echo openclaw@10.0.0.2 > "$pkg/UserSettings/OpenClawSsh.txt"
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
    for f in uv whisper-server caddy curl; do printf '#!/bin/sh\nexit 0\n' > "$d/bin/$f"; done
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
    printf '#!/bin/sh\n[ ! -e "$CASE/no_sudo" ] || exit 1\necho "sudo $*" >> "$CASE/calls"\nexec "$@"\n' > "$d/bin/sudo"
    # chown to root needs root: record it instead; stat then names root as the owner (uid 0).
    printf '#!/bin/sh\necho "chown $*" >> "$CASE/calls"\ncase "$1" in root:*) echo "$2" >> "$CASE/root_owned" ;; esac\n' > "$d/bin/chown"
    printf '#!/bin/sh\nif [ "$1 $2" = "-f %%u" ] && grep -qxF -- "$3" "$CASE/root_owned" 2> /dev/null; then echo 0; else exec /usr/bin/stat "$@"; fi\n' > "$d/bin/stat"
    # An administrator dialog runs its script (unless $CASE/cancel exists, as Cancel does); other scripts are recorded only.
    cat > "$d/bin/osascript" <<'SH'
#!/usr/bin/env bash
case "$*" in
    *"with administrator privileges"*)
        [ ! -e "$CASE/cancel" ] || { echo "execution error: User canceled. (-128)" >&2; exit 1; }
        s=${2#do shell script \"}; s=${s%\" with administrator privileges}; s=${s//\\\"/\"}; s=${s//\\\\/\\}
        echo "admin $s" >> "$CASE/calls"; exec sh -c "$s" ;;
    *) echo "osascript $*" >> "$CASE/calls" ;;
esac
SH
    mkdir -p "$pkg/tray"; : > "$pkg/tray/app-icon.png"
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
assert "... without RunAtLoad, so the job runs only when asked to (#397)" bash -c "! grep -q RunAtLoad '$plist'"
assert "... with KeepAlive" grep -qF '<key>KeepAlive</key><true/>' "$plist"
launcher="$h/Library/Application Support/de.haw-kiel.xr-claw/XR Claw"
assert "... started through a launcher named XR Claw, which System Settings shows" [ "$(plutil -extract ProgramArguments.0 raw "$plist")" = "$launcher" ]
assert "... with the app icon" grep -q "^osascript .*$pkg/tray/app-icon.png $launcher" "$d/calls"
assert "... that runs its arguments" [ "$("$launcher" echo ran 2>&1)" = ran ]
assert "... with the OpenClaw Server's SSH target" has '<key>OPENCLAW_SSH</key><string>openclaw@10.0.0.2</string>'
assert "... grouped under XR Claw.app in System Settings" grep -qF '<key>AssociatedBundleIdentifiers</key><string>de.haw-kiel.xr-claw</string>' "$plist"
run status; assert "status names the mode and the services" grep -q 'Mode: Wi-Fi' <<< "$out"
touch "$d/crashing"; run status; assert "status says when the server is not running" grep -q 'not running' <<< "$out"
rm "$d/crashing"
run stop; assert "stop unloads and keeps the plist" bash -c "[ ! -e '$d/loaded' ] && [ -e '$plist' ]"
touch "$d/tunnel"; run start; assert "start is refused beside a server started by hand" bash -c "[ $code != 0 ] && [ ! -e '$d/loaded' ]"
rm "$d/tunnel"
run start; assert "start loads it again" [ -e "$d/loaded" ]
run disable; assert "disable unloads and removes the plist and the launcher" bash -c "[ ! -e '$d/loaded' ] && [ ! -e '$plist' ] && [ ! -e '$launcher' ]"

# The firewall (Wi-Fi mode): only Caddy listens on non-loopback, so only Caddy needs a rule.
fresh; run enable
assert "caddy without a firewall rule gets one" grep -q -- "firewall --unblockapp .*/bin/caddy" "$d/calls"
assert "... and the loopback backends do not" bash -c "! grep -qE 'whisper-server|Python' '$d/calls'"
: > "$d/calls"; run enable
assert "... once" bash -c "! grep -q firewall '$d/calls'"
: > "$d/rules"; run status; assert "status names caddy without a rule" grep -q 'no rule allows .*caddy' <<< "$out"
fresh; mkdir -p "$d/cellar/bin"; : > "$d/cellar/bin/caddy"; chmod +x "$d/cellar/bin/caddy"; ln -sf "$d/cellar/bin/caddy" "$d/bin/caddy"
run enable
assert "a symlinked caddy: the rule is for the real binary" grep -q -- 'firewall --unblockapp .*/cellar/bin/caddy' "$d/calls"
fresh; rm "$d/bin/caddy"; run enable; assert "refused in Wi-Fi mode without caddy" refused 'caddy'
fresh; rm "$d/bin/caddy"; run enable --cable; assert "cable mode works without caddy" [ $code = 0 ]
fresh; touch "$d/firewall_off"; run enable; assert "a firewall that is off needs no rule" bash -c "! grep -q firewall '$d/calls'"
fresh; run enable --cable; assert "cable mode needs no rule" bash -c "! grep -q firewall '$d/calls'"
fresh; touch "$d/no_sudo"; run enable; assert "refused when the rule cannot be added" refused 'firewall rules'

fresh; echo openclaw@gateway.example > "$pkg/UserSettings/OpenClawSsh.txt"; run enable --cable --voiceprints "/v/a & b.json"
assert "--cable: no --wifi" bash -c "[ -e '$plist' ] && ! grep -q -- '--wifi' '$plist'"
assert "the voiceprints path is escaped" has '<string>/v/a &amp; b.json</string>'

# --keep (the XR Claw Installer's re-run, #412): mode and voiceprints of the job that is there, else the defaults.
fresh; run enable --cable --voiceprints "/v/a & <b>.json"; run enable --keep
assert "--keep keeps cable mode" bash -c "[ $code = 0 ] && ! grep -q -- '--wifi' '$plist'"
assert "... and the voiceprints file, escaped once" has '<string>/v/a &amp; &lt;b&gt;.json</string>'
run disable; run enable --voiceprints /v/w.json; run enable --keep
assert "--keep keeps Wi-Fi mode" has '<string>--wifi</string>'
assert "... with its voiceprints file" has '<string>/v/w.json</string>'
run enable
assert "without --keep the defaults apply again" bash -c "! grep -q voiceprints '$plist'"
fresh; run enable --cable --voiceprints /v/w.json; run enable --keep --wifi
assert "--keep --wifi: Wi-Fi mode over a job in cable mode (#456)" bash -c "[ $code = 0 ] && grep -q -- '--wifi' '$plist'"
assert "... with that job's voiceprints file" has '<string>/v/w.json</string>'
fresh; run enable --keep
assert "--keep without a job: Wi-Fi mode, no voiceprints file" bash -c "[ $code = 0 ] && grep -q -- '--wifi' '$plist' && ! grep -q voiceprints '$plist'"

fresh; HF_HOME="/disk/hf" XRCLAW_HTTPS_PORT="28443" XRCLAW_TLS_DIR="/disk/tls" run enable --cable
assert "a custom Hugging Face cache is carried over" has '<key>HF_HOME</key><string>/disk/hf</string>'
assert "a custom HTTPS port is carried over" has '<key>XRCLAW_HTTPS_PORT</key><string>28443</string>'
assert "a custom TLS dir is carried over" has '<key>XRCLAW_TLS_DIR</key><string>/disk/tls</string>'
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

# Machine-wide installed mode (#438): single shared service LaunchAgent in server/ with zero per-account paths.
fresh
sys=$d/sys
h_admin=$d/admin_home
h_other=$d/other_home
mkdir -p "$sys/server/tools" "$sys/server/tray" "$sys/config" "$sys/data" "$sys/models" "$sys/cache" "$h_admin" "$h_other"
cp "$repo/xr-claw-autostart.sh" "$sys/server/"
cp "$repo/tools/openclaw-server-ssh.sh" "$repo/tools/xrclaw-paths.sh" "$sys/server/tools/"
: > "$sys/server/tray/app-icon.png"
echo openclaw@10.0.0.2 > "$sys/config/OpenClawSsh.txt"
echo token > "$sys/config/OpenClawToken.txt"
shared_plist="$sys/server/de.haw-kiel.xrclaw-server.plist"
shared_launcher="$sys/server/XR Claw"
shared_log="$sys/data/xrclaw-server.log"
out=$(CASE="$d" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$h_admin/.local/bin:$d/bin:/usr/bin:/bin" HOME="$h_admin" TMPDIR="$d/tmp" "$sys/server/xr-claw-autostart.sh" enable 2>&1); code=$?
assert "machine-wide enable succeeds" [ $code = 0 ]
assert "... writes shared plist in server/ (not HOME)" bash -c "[ -f '$shared_plist' ] && [ ! -e '$h_admin/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist' ]"
assert "... shared plist is valid" plutil -lint -s "$shared_plist"
assert "... shared plist has KeepAlive and no RunAtLoad" bash -c "grep -qF '<key>KeepAlive</key><true/>' '$shared_plist' && ! grep -q RunAtLoad '$shared_plist'"
assert "... shared plist contains zero per-account HOME paths" bash -c "! grep -qF '$h_admin' '$shared_plist'"
assert "... shared plist logs to shared data/xrclaw-server.log" bash -c "grep -qF '<key>StandardOutPath</key><string>$shared_log</string>' '$shared_plist' && grep -qF '<key>StandardErrorPath</key><string>$shared_log</string>' '$shared_plist'"
assert "... shared plist uses shared launcher inside server/" [ "$(plutil -extract ProgramArguments.0 raw "$shared_plist" 2>/dev/null)" = "$shared_launcher" ]
assert "... shared plist exports machine-wide cache and system dir env vars" bash -c "grep -qF '<key>XRCLAW_SYSTEM_DIR</key><string>$sys</string>' '$shared_plist' && grep -qF '<key>HF_HOME</key><string>$sys/cache/huggingface</string>' '$shared_plist' && grep -qF '<key>XRCLAW_ECAPA_CACHE</key><string>$sys/cache/xrclaw-ecapa</string>' '$shared_plist' && grep -qF '<key>UV_CACHE_DIR</key><string>$sys/cache/uv/cache</string>' '$shared_plist' && grep -qF '<key>UV_PYTHON_INSTALL_DIR</key><string>$sys/cache/uv/python</string>' '$shared_plist'"
assert "... shared plist belongs to root, so launchd loads it for every macOS account" grep -qxF "sudo chown root:wheel $shared_plist" "$d/calls"
assert "... without the admin ACL it inherited from server/" grep -qxF "sudo chmod -N $shared_plist" "$d/calls"
assert "... without the OpenClaw Server's SSH target: the job reads config/OpenClawSsh.txt (#445)" bash -c "! grep -q OPENCLAW_SSH '$shared_plist'"
sysrun() { out=$(CASE="$d" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$h_admin/.local/bin:$d/bin:/usr/bin:/bin" HOME="$h_admin" TMPDIR="$d/tmp" "$sys/server/xr-claw-autostart.sh" "$@" 2>&1); code=$?; }
sysrun plist
assert "plist prints the plist that enable writes (#445)" bash -c "[ $code = 0 ] && [ \"\$1\" = \"\$(cat '$shared_plist')\" ]" _ "$out"
sysrun plist --cable --voiceprints /v/w.json
assert "... for the flags it is given" bash -c "[ $code = 0 ] && ! grep -q -- '--wifi' <<< \"\$1\" && grep -qF '<string>/v/w.json</string>' <<< \"\$1\"" _ "$out"
assert "... and changes nothing" bash -c "grep -q '<string>--wifi</string>' '$shared_plist' && ! grep -q voiceprints '$shared_plist'"
: > "$d/calls"; sysrun enable
assert "enable over the same plist of root's: no sudo (#445)" bash -c "[ $code = 0 ] && ! grep -q '^sudo' '$d/calls' && [ -e '$d/loaded' ]"
: > "$d/calls"; sysrun enable --cable
assert "enable that changes the plist: it gives the new one to root with sudo" bash -c "[ $code = 0 ] && grep -qxF 'sudo chown root:wheel $shared_plist' '$d/calls' && ! grep -q -- '--wifi' '$shared_plist'"
sysrun enable
# enable again over a plist this account cannot write (root's on a real Mac).
chmod 444 "$shared_plist"
out=$(CASE="$d" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$h_admin/.local/bin:$d/bin:/usr/bin:/bin" HOME="$h_admin" TMPDIR="$d/tmp" "$sys/server/xr-claw-autostart.sh" enable 2>&1); code=$?
assert "machine-wide enable again replaces a plist it cannot write" bash -c "[ $code = 0 ] && ! grep -q 'Permission denied' <<< \"\$1\" && plutil -lint -s '$shared_plist'" _ "$out"
# Second account (empty HOME, no sudo, no enable): can status, stop, and start using the shared plist.
touch "$d/no_sudo"
: > "$d/calls"
out=$(CASE="$d" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$d/bin:/usr/bin:/bin" HOME="$h_other" TMPDIR="$d/tmp" "$sys/server/xr-claw-autostart.sh" status 2>&1); code=$?
assert "second account status sees shared job and shared log" bash -c "[ $code = 0 ] && grep -q 'Autostart is on and running' <<< \"\$1\" && grep -qF 'Log: $shared_log' <<< \"\$1\"" _ "$out"
out=$(CASE="$d" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$d/bin:/usr/bin:/bin" HOME="$h_other" TMPDIR="$d/tmp" "$sys/server/xr-claw-autostart.sh" stop 2>&1); code=$?
assert "second account stop boots out shared job without sudo" bash -c "[ $code = 0 ] && [ ! -e '$d/loaded' ] && [ -f '$shared_plist' ]"
out=$(CASE="$d" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$d/bin:/usr/bin:/bin" HOME="$h_other" TMPDIR="$d/tmp" "$sys/server/xr-claw-autostart.sh" start 2>&1); code=$?
assert "second account start bootstraps shared plist in gui/\$(id -u) without enable or sudo" bash -c "[ $code = 0 ] && [ -e '$d/loaded' ] && grep -qF \"launchctl bootstrap gui/\$(id -u) $shared_plist\" '$d/calls'"

# Under sudo, stop/disable also boots out gui/$SUDO_UID/de.haw-kiel.xrclaw-server.
: > "$d/calls"
out=$(CASE="$d" SUDO_UID=999 XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" PATH="$d/bin:/usr/bin:/bin" HOME="$h_admin" TMPDIR="$d/tmp" "$sys/server/xr-claw-autostart.sh" stop 2>&1); code=$?
assert "stop under sudo boots out gui/SUDO_UID" bash -c "[ $code = 0 ] && grep -qF 'launchctl bootout gui/999/de.haw-kiel.xrclaw-server' '$d/calls'"

# Installed mode enable must not leak admin HOME env vars into the shared plist.
rm -f "$d/no_sudo" "$d/loaded"
out=$(CASE="$d" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_FIREWALL="$d/bin/socketfilterfw" \
    HF_HOME="$h_admin/hf" HF_HUB_CACHE="$h_admin/hf/hub" XRCLAW_ECAPA_CACHE="$h_admin/ecapa" \
    UV_CACHE_DIR="$h_admin/uv-cache" UV_PYTHON_INSTALL_DIR="$h_admin/uv-python" XRCLAW_TLS_DIR="$h_admin/tls" \
    PATH="$h_admin/.local/bin:$d/bin:/usr/bin:/bin" HOME="$h_admin" TMPDIR="$d/tmp" \
    "$sys/server/xr-claw-autostart.sh" enable 2>&1); code=$?
assert "machine-wide enable with HOME-based env vars succeeds" [ $code = 0 ]
assert "... generated shared plist contains zero HOME paths" bash -c "! grep -qF '$h_admin' '$shared_plist'"
assert "... generated shared plist uses canonical machine-wide paths" bash -c "grep -qF '<key>HF_HOME</key><string>$sys/cache/huggingface</string>' '$shared_plist' && grep -qF '<key>XRCLAW_ECAPA_CACHE</key><string>$sys/cache/xrclaw-ecapa</string>' '$shared_plist' && grep -qF '<key>UV_CACHE_DIR</key><string>$sys/cache/uv/cache</string>' '$shared_plist' && grep -qF '<key>UV_PYTHON_INSTALL_DIR</key><string>$sys/cache/uv/python</string>' '$shared_plist' && grep -qF '<key>XRCLAW_TLS_DIR</key><string>$sys/data/tls</string>' '$shared_plist'"

# The XR Claw Tray's mode switch (#456): XRCLAW_ADMIN_DIALOG=1 asks for root in at most one macOS administrator dialog.
dialog() { XRCLAW_ADMIN_DIALOG=1 sysrun "$@"; }
sysrun enable --cable; : > "$d/rules"; : > "$d/calls"
dialog enable --keep --wifi
assert "admin dialog: enable succeeds in Wi-Fi mode" bash -c "[ $code = 0 ] && grep -q -- '--wifi' '$shared_plist' && [ -e '$d/loaded' ]"
assert "... with one dialog for the firewall rule and the plist's owner" bash -c "[ \$(grep -c '^admin ' '$d/calls') = 1 ] && grep '^admin ' '$d/calls' | grep -q 'socketfilterfw --add' && grep '^admin ' '$d/calls' | grep -qF 'chown root:wheel'"
assert "... and no sudo" bash -c "! grep -q '^sudo' '$d/calls'"
: > "$d/calls"; dialog enable --keep
assert "admin dialog: none when nothing needs root" bash -c "[ $code = 0 ] && ! grep -q '^admin ' '$d/calls'"
touch "$d/cancel"; : > "$d/calls"; dialog enable --keep --cable
assert "admin dialog cancelled: enable fails" [ $code != 0 ]
assert "... and changes nothing: the job keeps running in its mode" bash -c "grep -q -- '--wifi' '$shared_plist' && [ -e '$d/loaded' ] && ! grep -q bootout '$d/calls' && [ ! -e '$shared_plist.new' ]"
rm "$d/cancel"

echo "$pass passed, $fail failed"
[ $fail = 0 ]
