#!/usr/bin/env bash
# End-to-end two-HOME test for machine-wide install + second non-admin account Multipass/SSH bootstrap (#416, #438).
#   tools/test/xrclaw-account-bootstrap-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(cd "$(mktemp -d)" && pwd -P)
trap 'rm -rf "${scratch:?}"' EXIT
unset OPENCLAW_SSH OPENCLAW_GATEWAY_TOKEN XRCLAW_BREW XRCLAW_LOGIN_ITEM XRCLAW_AUTOSTART
unset XRCLAW_SYSTEM_DIR XRCLAW_LAUNCH_AGENTS_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_MODELS_DIR XRCLAW_CACHE_DIR XRCLAW_ECAPA_CACHE HF_HOME UV_CACHE_DIR UV_PYTHON_INSTALL_DIR

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

d=$(mktemp -d "$scratch/e2e.XXXXXX")
h_admin="$d/admin_home"
h_second="$d/second_home"
h_third="$d/third_home"
sys="$d/sys"
launch_agents="$d/launchagents"
app="$d/Applications/XR Claw.app"
# Install XR Claw.app (#447) holds the payload and the XR Claw.app that step 4 puts into Applications.
payload="$d/Volumes/XR Claw/Install XR Claw.app/Contents/Resources/payload"
mkdir -p "$h_admin" "$h_second" "$h_third" "$d/bin" "$d/vmbin" "$d/vm" "$d/state" "$d/tmp" "$payload/files/tools" "$payload/files/tray" \
    "$payload/XR Claw.app/Contents/MacOS" "$d/Applications"
echo "tray v1.2.3" > "$payload/XR Claw.app/Contents/MacOS/xr-claw-tray"
: > "$d/calls"
: > "$d/state/adb"
: > "$d/state/mp-auth-admin_home"
: > "$payload/files/tray/app-icon.png"

# Copy real scripts into the app payload.
cp "$repo/xr-claw-installer/install-xr-claw.sh" "$payload/"
echo v1.2.3 > "$payload/VERSION"
echo "XRClaw-v1.2.3.apk" > "$payload/files/XRClaw-v1.2.3.apk"
for pair in \
    install-xr-claw-server.sh:xr-claw-server-package/install-xr-claw-server.sh \
    xr-claw-autostart.sh:xr-claw-autostart.sh \
    start-xr-claw-services.sh:start-xr-claw-services.sh \
    tools/xrclaw-paths.sh:tools/xrclaw-paths.sh \
    tools/xrclaw-account-bootstrap.sh:tools/xrclaw-account-bootstrap.sh \
    tools/openclaw-server-ssh.sh:tools/openclaw-server-ssh.sh \
    tools/adb.sh:tools/adb.sh \
    tools/unity-env.sh:tools/unity-env.sh; do
    src="$repo/${pair#*:}"
    dst="$payload/files/${pair%:*}"
    if [ -f "$src" ]; then
        cp "$src" "$dst"
    fi
done
# Stub OpenClaw Server package in payload.
mkdir -p "$d/pkg/xr-claw-openclaw-server-v1.2.3"
cat > "$d/pkg/xr-claw-openclaw-server-v1.2.3/install.sh" << 'EOF'
#!/usr/bin/env bash
OPENCLAW_VERSION=2026.10.10
case "$*" in
    --has-model) [ -e "$STATE/model" ]; exit ;;
    --ask-model) printf 'XRCLAW_MODEL_URL=%q\nXRCLAW_MODEL_API_KEY=%q\nXRCLAW_MODEL=%q\n' https://llm.example.org/v1 key site/m >&3; exit ;;
esac
: > "$STATE/model"
EOF
chmod +x "$d/pkg/xr-claw-openclaw-server-v1.2.3/install.sh"
tar -czf "$payload/files/xr-claw-openclaw-server-v1.2.3.tar.gz" -C "$d/pkg" xr-claw-openclaw-server-v1.2.3

stub() { printf '#!/bin/sh\n%s\n' "$2" > "$d/bin/$1"; chmod +x "$d/bin/$1"; }
vmstub() { printf '#!/bin/sh\n%s\n' "$2" > "$d/vmbin/$1"; chmod +x "$d/vmbin/$1"; }

stub uname 'case $1 in -s) echo Darwin ;; -m) echo arm64 ;; esac'
stub id 'if [ "$1" = -u ]; then /usr/bin/id -u; elif [ "$1" = -un ]; then /usr/bin/id -un; else echo "${FAKE_GROUPS:-staff everyone admin}"; fi'
stub brew 'echo "brew $*" >> "$CALLS"'
stub sysctl 'echo 34359738368'
stub df 'echo "Filesystem 1024-blocks Used Available Capacity Mounted"; echo "/dev/disk1 999 1 100000000 1% /"'
stub sleep ':'
stub pkill ':'
stub open ':'
stub pgrep 'exit 1'
# The administrator dialog of the installer: "OK" runs its command as this user, with chown to root recorded (a function, as the
# root part sets its own PATH).
stub osascript 'case "$*" in *"with administrator privileges"*) while [ "$1" = -e ]; do shift 2; done; exec /bin/bash "$CASE/bin/asroot" "$@" ;; esac
echo "osascript $*" >> "$CALLS"'
stub asroot 'chown() { case "$1" in root:*) echo "root chown $*" >> "$CALLS"; echo "$2" >> "$STATE/root-owned" ;; *) command chown "$@" ;; esac; }
export -f chown
exec "$@"'
stub sudo 'echo "sudo $*" >> "$CALLS"; [ ! -e "$STATE/no-sudo" ] || exit 1; exec "$@"'
# chown to root needs root: recorded instead; stat then names root (uid 0) as the owner.
stub chown 'echo "chown $*" >> "$CALLS"; case "$1" in root:*) echo "$2" >> "$STATE/root-owned" ;; esac'
stub stat 'if [ "$1 $2" = "-f %u" ] && grep -qxF -- "$3" "$STATE/root-owned" 2> /dev/null; then echo 0; else exec /usr/bin/stat "$@"; fi'
stub firewall ':'
stub adb ':'
stub uv 'echo "uv $*" >> "$CALLS"
if [ "$1" = run ] && [ "$3" != --help ]; then
    printf "UV_HOME=%s HF_HOME=%s XRCLAW_ECAPA_CACHE=%s UV_CACHE_DIR=%s UV_PYTHON_INSTALL_DIR=%s XRCLAW_DATA_DIR=%s XRCLAW_CONFIG_DIR=%s\n" \
        "$HOME" "${HF_HOME:-}" "${XRCLAW_ECAPA_CACHE:-}" "${UV_CACHE_DIR:-}" "${UV_PYTHON_INSTALL_DIR:-}" "${XRCLAW_DATA_DIR:-}" "${XRCLAW_CONFIG_DIR:-}" >> "$STATE/server-env"
    /bin/sleep 30
fi'
stub whisper-server 'echo "whisper-server $*" >> "$STATE/server-calls"; /bin/sleep 30'
stub caddy 'echo "caddy $*" >> "$STATE/server-calls"; /bin/sleep 30'
stub curl 'while [ $# -gt 0 ]; do [ "$1" != -o ] || [ "$2" = /dev/null ] || echo model > "$2"; shift; done'
stub networksetup 'echo "Hardware Port: Wi-Fi"; echo "Device: en0"'
stub ipconfig 'echo "192.0.2.10"'
stub route 'echo "interface: en0"'
stub launchctl 'echo "launchctl $*" >> "$CALLS"
case $1 in
    print) [ -e "$STATE/job" ] && echo "state = running" ;;
    bootstrap) : > "$STATE/job" ;;
    bootout) rm -f "$STATE/job" ;;
esac'

# Stateful multipass stub: enforces per-HOME authentication and VM Running/Stopped state.
cat > "$d/bin/multipass" << 'SH'
#!/bin/sh
acct=$(basename "$HOME")
auth_file="$STATE/mp-auth-$acct"
case "$1" in
    authenticate)
        echo "multipass authenticate <redacted> [$acct]" >> "$CALLS"
        expected=$(cat "$STATE/mp-passphrase" 2>/dev/null)
        [ -n "$expected" ] && [ "$2" = "$expected" ] || { echo "authenticate failed: bad passphrase" >&2; exit 1; }
        : > "$auth_file"
        exit 0
        ;;
esac
if [ ! -e "$auth_file" ]; then
    echo "$1 failed: The client is not authenticated with the Multipass service." >&2
    exit 1
fi
case "$1" in
    set)
        echo "multipass $*" >> "$CALLS"
        case "$2" in local.passphrase=*) printf '%s' "${2#local.passphrase=}" > "$STATE/mp-passphrase" ;; esac
        ;;
    list)
        echo "multipass list [$acct]" >> "$CALLS"
        ;;
    info)
        [ -e "$STATE/vm" ] || exit 1
        if [ -e "$STATE/vm-stopped" ]; then
            echo "State:          Stopped"
            echo "IPv4:           --"
        else
            echo "State:          Running"
            echo "IPv4:           192.0.2.5"
        fi
        ;;
    launch)
        echo "multipass $*" >> "$CALLS"
        : > "$STATE/vm"
        rm -f "$STATE/vm-stopped"
        ;;
    start)
        echo "multipass start $2 [$acct]" >> "$CALLS"
        rm -f "$STATE/vm-stopped"
        ;;
    exec)
        [ ! -e "$STATE/vm-stopped" ] || { echo "exec failed: VM stopped" >&2; exit 1; }
        # macOS refuses an account's first connection to the VM until XR Claw's Local Network permission is granted.
        if [ -e "$STATE/local-network-undecided-$acct" ]; then
            rm "$STATE/local-network-undecided-$acct"; echo "multipass exec refused [$acct]" >> "$CALLS"
            echo "exec failed: ssh connection failed: 'Failed to connect: No route to host'" >&2; exit 2
        fi
        shift 3
        if [ "$1" = cat ]; then echo "ssh-ed25519 VMHOSTKEY root@openclaw"; exit 0; fi
        HOME="$CASE/vm" PATH="$CASE/vmbin:/usr/bin:/bin" "$@"
        ;;
esac
SH
chmod +x "$d/bin/multipass"

# ssh-keygen stub: generates per-HOME distinct key pair with mode 600.
cat > "$d/bin/ssh-keygen" << 'SH'
#!/bin/sh
acct=$(basename "$HOME")
echo "ssh-keygen $* [$acct]" >> "$CALLS"
if [ "$1" = -R ]; then
    [ -f "$4" ] && { grep -v "^$2 " "$4" > "$4.new" || true; mv "$4.new" "$4"; }
    exit 0
fi
while [ $# -gt 1 ]; do
    if [ "$1" = -f ]; then
        printf 'PRIVATE-%s\n' "$acct" > "$2"
        chmod 600 "$2"
        printf 'ssh-ed25519 KEY-%s xrclaw\n' "$acct" > "$2.pub"
    fi
    shift
done
SH
chmod +x "$d/bin/ssh-keygen"

# ssh stub: enforces real key + authorized_keys + config + known_hosts for the calling HOME.
cat > "$d/bin/ssh" << 'SH'
#!/bin/sh
acct=$(basename "$HOME")
echo "ssh $* [$acct]" >> "$CALLS"
case "$*" in
    *-O\ check*) [ -e "$STATE/tunnel-$acct" ]; exit ;;
    *-O\ exit*) rm -f "$STATE/tunnel-$acct"; exit 0 ;;
esac
# For remote-server test or missing credentials, fail unless key & config & known_hosts & authorized_keys match.
if [ -e "$STATE/force-ssh-fail" ]; then
    echo "Permission denied (publickey)." >&2
    exit 255
fi
key="$HOME/.ssh/xrclaw_ed25519"
if [ ! -f "$key" ] || [ "$(stat -f %Lp "$key" 2>/dev/null)" != 600 ]; then
    echo "Permission denied (missing or bad-mode key)." >&2
    exit 255
fi
pub=$(cat "$key.pub" 2>/dev/null)
if ! grep -qxF "$pub" "$CASE/vm/.ssh/authorized_keys" 2>/dev/null; then
    echo "Permission denied (key not authorized)." >&2
    exit 255
fi
if ! grep -q '^Host 192.0.2.5$' "$HOME/.ssh/config" 2>/dev/null || ! grep -q '^192.0.2.5 ssh-ed25519 VMHOSTKEY' "$HOME/.ssh/known_hosts" 2>/dev/null; then
    echo "Host key verification failed." >&2
    exit 255
fi
case "$*" in
    *BatchMode*" true") exit 0 ;;
    *"cat .openclaw/openclaw.json") echo '{"gateway":{"auth":{"token":"secret-token-123"}}}'; exit 0 ;;
    *-f*-N*-M*) : > "$STATE/tunnel-$acct"; exit 0 ;;
esac
[ "$1" != -t ] || shift
shift
cd "$CASE/vm" && HOME="$CASE/vm" bash -c "$*"
SH
chmod +x "$d/bin/ssh"

stub scp 'while [ $# -gt 2 ]; do shift; done; cp "$1" "$CASE/vm/${2#*:}"'
vmstub sudo 'exec env "$@"'
vmstub cloud-init ':'
vmstub dpkg '[ "$1" != -s ] || { [ -e "$STATE/podman" ] && echo "Status: install ok installed"; }'
vmstub apt-get ': > "$STATE/podman"'
vmstub curl 'echo "mkdir -p \$HOME/.npm-global/bin; printf \"#!/bin/sh\\necho OpenClaw \$2\\n\" > \$HOME/.npm-global/bin/openclaw; chmod +x \$HOME/.npm-global/bin/openclaw"'

# --- Phase 1: Admin install ---
out=$(PATH="$d/bin:/usr/bin:/bin" HOME="$h_admin" XRCLAW_MODEL_URL=https://llm.example.org/v1 XRCLAW_MODEL_API_KEY=key XRCLAW_MODEL=site/m XRCLAW_LOGIN_ITEM=y XRCLAW_HEADSET=n XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$launch_agents" \
    TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" XRCLAW_FIREWALL="$d/bin/firewall" \
    bash "$payload/install-xr-claw.sh" < /dev/null 2>&1); code=$?
assert "Phase 1: admin install succeeds" [ "$code" = 0 ]
assert "... machine-wide tray LaunchAgent is installed" [ -f "$launch_agents/de.haw-kiel.xr-claw-tray.plist" ]
assert "... shared server LaunchAgent is installed in server/" [ -f "$sys/server/de.haw-kiel.xrclaw-server.plist" ]
assert "... and belongs to root, so launchd loads it for the second account: the administrator dialog gave it to root" grep -qxF "root chown root:wheel $sys/server/de.haw-kiel.xrclaw-server.plist" "$d/calls"
assert "... and nothing asked for a password with sudo (#445)" bash -c "! grep -q '^sudo ' '$d/calls'"
assert "... multipass passphrase is stored in config/ (0640)" bash -c "[ -s '$sys/config/multipass-passphrase' ] && [ \"\$(stat -f %Lp '$sys/config/multipass-passphrase')\" = 640 ]"

# Stop job, stop VM, and forbid sudo for Phase 2 (non-admin second macOS account).
rm -f "$d/state/job"
: > "$d/state/vm-stopped"
: > "$d/state/no-sudo"
: > "$d/state/local-network-undecided-second_home"
: > "$d/calls"

# --- Phase 2: Second empty non-admin HOME runs xr-claw-autostart.sh start ---
out2=$(PATH="$d/bin:/usr/bin:/bin" HOME="$h_second" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$launch_agents" \
    TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" FAKE_GROUPS="staff everyone" \
    "$sys/server/xr-claw-autostart.sh" start 2>&1); code2=$?
assert "Phase 2: second empty non-admin HOME starts shared service without sudo" [ "$code2" = 0 ]
assert "... authenticates second account with Multipass" bash -c "[ -e '$d/state/mp-auth-second_home' ] && grep -q 'multipass authenticate <redacted> \[second_home\]' '$d/calls'"
assert "... starts the stopped local openclaw VM" bash -c "[ ! -e '$d/state/vm-stopped' ] && grep -q 'multipass start openclaw \[second_home\]' '$d/calls'"
assert "... generates 0600 per-account SSH key in second HOME" bash -c "[ -f '$h_second/.ssh/xrclaw_ed25519' ] && [ \"\$(stat -f %Lp '$h_second/.ssh/xrclaw_ed25519')\" = 600 ]"
assert "... authorizes second account public key in VM alongside admin key" bash -c "grep -qxF 'ssh-ed25519 KEY-admin_home xrclaw' '$d/vm/.ssh/authorized_keys' && grep -qxF 'ssh-ed25519 KEY-second_home xrclaw' '$d/vm/.ssh/authorized_keys'"
assert "... writes second account ~/.ssh/config and ~/.ssh/known_hosts" bash -c "grep -q '^Host 192.0.2.5$' '$h_second/.ssh/config' && grep -q 'IdentityFile ~/.ssh/xrclaw_ed25519' '$h_second/.ssh/config' && grep -q '^192.0.2.5 ssh-ed25519 VMHOSTKEY' '$h_second/.ssh/known_hosts'"
assert "... waits out macOS refusing its first connection to the VM (Local Network permission)" bash -c "grep -q 'multipass exec refused \[second_home\]' '$d/calls' && [ ! -e '$d/state/local-network-undecided-second_home' ]"
assert "... bootstraps shared plist in gui/\$(id -u) without sudo" bash -c "[ -e '$d/state/job' ] && grep -qF \"launchctl bootstrap gui/\$(id -u) $sys/server/de.haw-kiel.xrclaw-server.plist\" '$d/calls' && ! grep -q '^sudo ' '$d/calls'"

# Idempotency: stopping and starting again does not re-authenticate, re-generate key, or duplicate authorized_keys.
rm -f "$d/state/job"
: > "$d/calls"
out2b=$(PATH="$d/bin:/usr/bin:/bin" HOME="$h_second" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$launch_agents" \
    TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" FAKE_GROUPS="staff everyone" \
    "$sys/server/xr-claw-autostart.sh" start 2>&1); code2b=$?
assert "Phase 2b: second start is idempotent (no re-auth, no re-keygen, no duplicate authorized_keys)" bash -c "[ '$code2b' = 0 ] && ! grep -q 'multipass authenticate' '$d/calls' && ! grep -q 'ssh-keygen .*-t ' '$d/calls' && [ \"\$(grep -c 'KEY-second_home' '$d/vm/.ssh/authorized_keys')\" = 1 ]"

# --- Phase 3: Third empty non-admin HOME runs start-xr-claw-services.sh --wifi directly (with VM stopped) ---
rm -f "$d/state/job"
: > "$d/state/vm-stopped"
: > "$d/calls"
: > "$d/state/server-env"
: > "$d/state/server-calls"
PATH="$d/bin:/usr/bin:/bin" HOME="$h_third" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$launch_agents" \
    TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" FAKE_GROUPS="staff everyone" \
    XRCLAW_PROBE_SECONDS=1 XRCLAW_GRACE_SECONDS=5 \
    "$sys/server/start-xr-claw-services.sh" --wifi > "$d/server3.log" 2>&1 &
srv_pid=$!
for _ in $(seq 40); do
    [ -s "$d/state/server-env" ] && grep -q 'whisper-server' "$d/state/server-calls" && break
    /bin/sleep 0.1
done
kill "$srv_pid" 2>/dev/null || true
wait "$srv_pid" 2>/dev/null || true
assert "Phase 3: third empty non-admin HOME starts XR Claw Server directly without sudo" bash -c "[ -e '$d/state/mp-auth-third_home' ] && [ ! -e '$d/state/vm-stopped' ] && [ -f '$h_third/.ssh/xrclaw_ed25519' ] && [ \"\$(stat -f %Lp '$h_third/.ssh/xrclaw_ed25519')\" = 600 ] && ! grep -q '^sudo ' '$d/calls'"
assert "... server uses shared models, data, config, and caches" bash -c "grep -qF '$sys/models/ggml-large-v3-turbo-q5_0.bin' '$d/state/server-calls' && grep -qF 'HF_HOME=$sys/cache/huggingface' '$d/state/server-env' && grep -qF 'XRCLAW_ECAPA_CACHE=$sys/cache/xrclaw-ecapa' '$d/state/server-env' && grep -qF 'XRCLAW_DATA_DIR=$sys/data' '$d/state/server-env' && grep -qF 'XRCLAW_CONFIG_DIR=$sys/config' '$d/state/server-env'"

# --- Phase 4: Remote OpenClaw Server (no local VM) + SSH failure -> clear instructions ---
h_remote="$d/remote_home"
mkdir -p "$h_remote"
echo "openclaw@remote.example.org" > "$sys/config/OpenClawSsh.txt"
rm -f "$d/state/vm" "$sys/data/multipass-vm"
: > "$d/state/force-ssh-fail"
out_remote=$(PATH="$d/bin:/usr/bin:/bin" HOME="$h_remote" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$launch_agents" \
    TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" FAKE_GROUPS="staff everyone" \
    "$sys/server/xr-claw-autostart.sh" start 2>&1); code_remote=$?
assert "Phase 4: remote OpenClaw Server with failing SSH exits non-zero" [ "$code_remote" != 0 ]
assert "... prints clear instructions naming the remote OpenClaw Server and SSH key authorization" bash -c "grep -qF 'openclaw@remote.example.org' <<< \"\$1\" && grep -qiE 'ssh-copy-id|authorized_keys' <<< \"\$1\"" _ "$out_remote"

# --- Phase 5: Dev checkout isolation ---
h_dev="$d/dev_home"
mkdir -p "$h_dev"
: > "$d/calls"
out_dev=$(PATH="$d/bin:/usr/bin:/bin" HOME="$h_dev" TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" \
    "$repo/tools/xrclaw-account-bootstrap.sh" 2>&1); code_dev=$?
assert "Phase 5: dev checkout bootstrap is a no-op" bash -c "[ '$code_dev' = 0 ] && [ ! -s '$d/calls' ] && [ ! -e '$h_dev/.ssh' ]"

echo "$pass passed, $fail failed"
[ $fail = 0 ]
