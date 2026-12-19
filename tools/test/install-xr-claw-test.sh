#!/usr/bin/env bash
# Runs the XR Claw Installer (xr-claw-installer/install-xr-claw.sh, #410, #411, #446) as XR Claw.app holds it, with a temporary home
# folder and stubs for every command that would reach outside it: uname, id, brew, sysctl, df, multipass, ssh, scp, ssh-keygen, sleep,
# osascript (the administrator dialog runs its command as this user) and, inside the VM, sudo, dpkg, apt-get, openclaw and curl. pgrep
# and pkill are stubs, too: none may reach the server or the tray that runs on this Mac. The XR Claw Server's and the headset scripts
# in the app are stubs. The installer runs unattended: its answers are XRCLAW_* variables, and its input is closed.
#   tools/test/install-xr-claw-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(cd "$(mktemp -d)" && pwd -P)
trap 'rm -rf "${scratch:?}"' EXIT
unset XRCLAW_ACTION XRCLAW_BREW XRCLAW_LOGIN_ITEM XRCLAW_HEADSET XRCLAW_MODEL_URL XRCLAW_MODEL_API_KEY XRCLAW_MODEL
unset OPENCLAW_SSH OPENCLAW_GATEWAY_TOKEN ADB UNITY_EDITOR_DIR XRCLAW_HTTPS_PORT XRCLAW_TLS_DIR HF_HOME HF_HUB_CACHE
unset XRCLAW_SYSTEM_DIR XRCLAW_LAUNCH_AGENTS_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_MODELS_DIR XRCLAW_CACHE_DIR XRCLAW_ECAPA_CACHE UV_CACHE_DIR UV_PYTHON_INSTALL_DIR
me=$(/usr/bin/id -un)   # the root part gives the shared folders to the installing account: in a test, this one

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

# The stubs are written once and linked into each case: macOS checks every new script at its first run, which takes a while.
# A case that needs another one replaces its link (stub).
common() {
    d=$scratch/common
    payload=$d
    mkdir -p "$d/bin" "$d/vmbin" "$d/files/tools"
    script install-xr-claw-server.sh 'echo "install-xr-claw-server.sh OPENCLAW_SSH=${OPENCLAW_SSH:-} in $PWD, record: $(sed -n 1p "$XRCLAW_SYSTEM_DIR/install")" >> "$CALLS"
echo "XRCLAW_BREW=${XRCLAW_BREW:-} XRCLAW_LOGIN_ITEM=${XRCLAW_LOGIN_ITEM:-}" >> "$STATE/server-answers"
exit ${FAKE_SERVER_EXIT:-0}'
    script xr-claw-autostart.sh 'echo "xr-claw-autostart.sh $*${OPENCLAW_SSH:+ OPENCLAW_SSH=$OPENCLAW_SSH}" >> "$CALLS"
[ "$1" != stop ] || echo "stopped with: $(cd "$XRCLAW_SYSTEM_DIR/server" 2> /dev/null && ls XRClaw-*.apk)" >> "$CALLS"
[ "$1" != status ] || { echo "Autostart is on and running."; echo "Mode: ${FAKE_MODE:-Wi-Fi}"
[ "${FAKE_MODE:-Wi-Fi}" != Wi-Fi ] || echo "  Caddy HTTPS (18443): answers"; echo "  OpenClaw tunnel (18789): answers"
echo "  TTS server (8100): ${FAKE_TTS:-answers}"; }'
    script start-xr-claw-services.sh ':'
    script install-xr-claw-headset.sh 'echo "install-xr-claw-headset.sh $* OPENCLAW_SSH=${OPENCLAW_SSH:-} in $PWD, record: $(sed -n 1p "$XRCLAW_SYSTEM_DIR/install")" >> "$CALLS"
read -r answer || answer=; echo "headset: XRCLAW_STEP=${XRCLAW_STEP:-} read ${answer:-nothing}" >> "$CALLS"
exit ${FAKE_HEADSET_EXIT:-0}'
    script tools/adb.sh '[ -e "$STATE/adb" ]'
    stub uname 'case $1 in -s) echo "${FAKE_OS:-Darwin}" ;; -m) echo "${FAKE_ARCH:-arm64}" ;; esac'
    stub id 'case $1 in -un) echo "${FAKE_USER:-adminb}" ;; *) echo "${FAKE_GROUPS:-staff everyone admin}" ;; esac'
    # Homebrew installs a cask or formula by linking its stub; [askpass] marks a run that sudo could ask through.
    stub brew 'echo "brew $*${SUDO_ASKPASS:+ [askpass]}" >> "$CALLS"
[ -z "${FAKE_BREW_EXIT:-}" ] || exit "$FAKE_BREW_EXIT"
case "$*" in *multipass*) [ -z "${SUDO_ASKPASS:-}" ] || "$SUDO_ASKPASS" > /dev/null || exit 1 ;; esac
for f in "$@"; do case $f in
    multipass) ln "$CASE/stubs/multipass" "$CASE/bin/" ;;
    android-platform-tools) : > "$STATE/adb" ;;
    whisper-cpp) ln "$CASE/stubs/whisper-server" "$CASE/bin/" ;;
    uv | caddy) ln "$CASE/stubs/$f" "$CASE/bin/" ;;
esac; done'
    stub whisper-server ':'
    stub uv ':'
    stub caddy ':'
    stub sysctl 'echo "${FAKE_RAM:-34359738368}"'
    stub sw_vers 'echo "${FAKE_MACOS:-15.2}"'
    # The internet, and an LLM endpoint: the answer to a URL is the file $CASE/state/web/<URL with / and : as _>; FAKE_KEY is the key it
    # takes. The key comes in the headers on stdin, never as an argument.
    stub curl 'url=; for a in "$@"; do url=$a; done
echo "curl $*" >> "$CALLS"
headers=$(cat)
[ -z "${FAKE_OFFLINE:-}" ] || { echo "curl: (6) Could not resolve host: ${url#*://}" >&2; exit 6; }
case $url in https://formulae.brew.sh*) exit 0 ;; esac
f="$CASE/state/web/$(printf %s "$url" | tr "/:" "__")"
[ -e "$f" ] || { echo "curl: (22) The requested URL returned error: 404" >&2; exit 22; }
[ -z "${FAKE_KEY:-}" ] || printf %s "$headers" | grep -qx "Authorization: Bearer $FAKE_KEY" || { echo "curl: (22) The requested URL returned error: 401" >&2; exit 22; }
cat "$f"' 
    stub df 'echo "Filesystem 1024-blocks Used Available Capacity Mounted"; echo "/dev/disk1 999 1 ${FAKE_FREE_KB:-100000000} 1% /"'
    stub sleep ':'
    stub pkill 'echo "pkill $*" >> "$CALLS"'
    stub open 'echo "open $*" >> "$CALLS"'
    stub pgrep 'case "$*" in *multipassd*) cat "$STATE/daemon-pid" 2> /dev/null ;; *) [ -e "$STATE/by-hand" ] ;; esac'
    # The administrator dialog: "OK" runs the command as this user, FAKE_ADMIN_CANCEL is the user's Cancel.
    stub osascript 'case "$*" in
    *"with administrator privileges"*)
        echo "osascript administrator" >> "$CALLS"
        [ -z "${FAKE_ADMIN_CANCEL:-}" ] || { echo "execution error: User canceled. (-128)" >&2; exit 1; }
        while [ "$1" = -e ]; do shift 2; done
        exec /bin/bash "$CASE/bin/asroot" "$@" ;;
    *) echo "osascript $*" >> "$CALLS"; [ -z "${FAKE_ASKPASS_CANCEL:-}" ] || exit 1 ;;
esac'
    # As root: chown to root needs root, so it is recorded instead (a function, as the root part sets its own PATH), and stat then
    # names root (uid 0) as the owner.
    stub asroot 'chown() { case "$1" in root:*) echo "chown $*" >> "$CALLS"; echo "$2" >> "$CASE/state/root-owned" ;; *) command chown "$@" ;; esac; }
export -f chown
exec "$@"'
    stub stat 'if [ "$1 $2" = "-f %u" ] && grep -qxF -- "$3" "$CASE/state/root-owned" 2> /dev/null; then echo 0; else exec /usr/bin/stat "$@"; fi'
    stub sudo 'echo "sudo $*" >> "$CALLS"'
    stub firewall 'case $1 in
    --getglobalstate) [ -z "${FAKE_FIREWALL_ON:-}" ] || echo "Firewall is enabled. (State = 1)" ;;
    --listapps) n=0; while read -r a; do n=$((n + 1)); echo "$n : $a "; echo "             (Allow incoming connections)"; done < "$CASE/state/permitted" 2> /dev/null ;;
    *) echo "firewall $* as $(/usr/bin/id -un)" >> "$CALLS"; [ "$1" != --unblockapp ] || echo "$2" >> "$CASE/state/permitted" ;;
esac'
    stub launchctl 'case $1 in
    print) [ -e "$STATE/job" ] && echo "state = running" ;;
    bootstrap) : > "$STATE/job" ;;
    bootout) rm -f "$STATE/job" ;;
esac'
    stub multipass 'case $1 in exec) ;; *) echo "multipass $*" >> "$CALLS" ;; esac
case $1 in
    set) case "$2" in local.passphrase=*) echo 2 > "$STATE/daemon-down"; echo 200 > "$STATE/daemon-pid" ;; esac ;;
    list) n=$(cat "$STATE/daemon-down" 2> /dev/null || echo 0); [ "$n" = 0 ] || { echo $((n - 1)) > "$STATE/daemon-down"; exit 1; } ;;
    info) case $2 in
        *.*) [ -e "$STATE/snapshot" ] && [ "$(cat "$STATE/snapshot")" = "${2#*.}" ] || exit 1 ;;
        *) [ -e "$STATE/vm" ] || exit 1; echo "State:          $(cat "$STATE/vm-state" 2> /dev/null || echo Running)"
           echo "Release:        Ubuntu 24.04 LTS"; echo "IPv4:           ${FAKE_VM_IP:-192.0.2.5}" ;;
        esac ;;
    stop) echo Stopped > "$STATE/vm-state" ;;
    start | restart) [ -z "${FAKE_START_EXIT:-}" ] || exit "$FAKE_START_EXIT"; echo Running > "$STATE/vm-state" ;;
    snapshot) [ "$(cat "$STATE/vm-state" 2> /dev/null)" = Stopped ] || { echo "snapshot: the VM runs" >&2; exit 1; }
        [ ! -e "$STATE/snapshot" ] || { echo "snapshot: one is there already" >&2; exit 1; }
        echo "$3" > "$STATE/snapshot"; cp -R "$CASE/vm" "$STATE/snapshot-vm" ;;
    delete) rm -rf "$STATE/snapshot" "$STATE/snapshot-vm" ;;
    restore) [ "$(cat "$STATE/vm-state" 2> /dev/null)" = Stopped ] && [ -e "$STATE/snapshot-vm" ] || exit 1
        rm -rf "$CASE/vm"; cp -R "$STATE/snapshot-vm" "$CASE/vm"; : > "$STATE/restored" ;;
    launch) [ -z "${FAKE_LAUNCH_EXIT:-}" ] || { : > "$STATE/vm"; exit "$FAKE_LAUNCH_EXIT"; }; : > "$STATE/vm" ;;
    exec) shift 3
        if [ "$1" = cat ]; then echo "ssh-ed25519 VMHOSTKEY root@openclaw"; exit; fi
        HOME="$CASE/vm" PATH="$CASE/vmbin:/usr/bin:/bin" "$@" ;;
esac'
    stub ssh 'echo "ssh $*${SSH_AUTH_SOCK:+ [with agent]}" >> "$CALLS"
case "$*" in *BatchMode*" true") exit ${FAKE_LOGIN_EXIT:-0} ;; esac
[ "$1" != -t ] || shift
shift
[ ! -e "$CASE/vm/xr-claw-model.env" ] || stat -f %Lp "$CASE/vm/xr-claw-model.env" >> "$STATE/model-file-mode"
cd "$CASE/vm" && HOME="$CASE/vm" bash -c "$*"'
    # scp [options] <file> <host>:<name> puts the file into the VM's home.
    stub scp 'echo "scp $*" >> "$CALLS"
while [ $# -gt 2 ]; do shift; done
cp "$1" "$CASE/vm/${2#*:}"'
    stub ssh-keygen 'echo "ssh-keygen $*" >> "$CALLS"
[ "$1" != -R ] || { grep -v "^$2 " "$4" > "$4.new"; mv "$4.new" "$4"; }
case "$*" in *-t*) while [ $# -gt 1 ]; do [ "$1" = -f ] && { echo PRIVATE > "$2"; echo "ssh-ed25519 XRCLAWKEY xrclaw" > "$2.pub"; }; shift; done ;; esac'
    vmstub sudo 'exec env "$@"'
    vmstub cloud-init ':'
    vmstub dpkg 'echo "vm dpkg $*" >> "$CALLS"
[ "$1" != -s ] || { [ -e "$STATE/podman" ] && echo "Status: install ok installed"; }'
    vmstub apt-get 'echo "vm apt-get $*" >> "$CALLS"
case "$*" in *install*podman*) [ -z "${FAKE_APT_EXIT:-}" ] || exit "$FAKE_APT_EXIT"; : > "$STATE/podman" ;; esac'
    # The installer of openclaw.ai, as curl gets it: it installs the version it is given.
    vmstub curl 'echo "vm curl $*" >> "$CALLS"
echo "mkdir -p \$HOME/.npm-global/bin; printf \"#!/bin/sh\\necho OpenClaw \$2\\n\" > \$HOME/.npm-global/bin/openclaw; chmod +x \$HOME/.npm-global/bin/openclaw"'
}

# fresh: a new Install XR Claw.app (#447) with its payload and the XR Claw.app inside it, opened from the DMG, a home, a VM (not created
# yet) and the stubs, in their own folder $d. $app is where the installer puts XR Claw.app ($d/Applications). $d/calls lists what was
# run, $d/vm is the VM's home, $d/state holds what exists (the VM, Podman and OpenClaw in it, adb). Its Mac has every tool; a case
# takes one away with missing.
fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX")
    h=$d/home sys=$d/sys app="$d/Applications/XR Claw.app"
    payload="$d/Volumes/XR Claw/Install XR Claw.app/Contents/Resources/payload"
    mkdir -p "$h" "$d/bin" "$d/stubs" "$d/vmbin" "$d/vm" "$d/state" "$payload/files/tools" "$payload/XR Claw.app/Contents/MacOS" "$d/Applications"
    echo "tray v1.2.3" > "$payload/XR Claw.app/Contents/MacOS/xr-claw-tray"
    ln "$scratch/common/bin/"* "$d/bin/"; ln "$scratch/common/vmbin/"* "$d/vmbin/"
    for f in multipass whisper-server uv caddy; do ln "$scratch/common/bin/$f" "$d/stubs/"; done
    : > "$d/calls"; : > "$d/state/adb"; echo 100 > "$d/state/daemon-pid"
    cp "$repo/xr-claw-installer/install-xr-claw.sh" "$payload/" 2>/dev/null
    echo v1.2.3 > "$payload/VERSION"
    echo "XRClaw-v1.2.3.apk" > "$payload/files/XRClaw-v1.2.3.apk"
    package v1.2.3 2026.10.10
    ln -s "$scratch/common/files/install-xr-claw-server.sh" "$scratch/common/files/xr-claw-autostart.sh" \
        "$scratch/common/files/start-xr-claw-services.sh" \
        "$scratch/common/files/install-xr-claw-headset.sh" "$payload/files/"
    ln -s "$scratch/common/files/tools/adb.sh" "$payload/files/tools/"
}
missing() { local f; for f in "$@"; do rm -f "$d/bin/$f"; [ "$f" != adb ] || rm -f "$d/state/adb"; done; }
stub() { rm -f "$d/bin/$1"; printf '#!/bin/sh\n%s\n' "$2" > "$d/bin/$1"; chmod +x "$d/bin/$1"; }
vmstub() { printf '#!/bin/sh\n%s\n' "$2" > "$d/vmbin/$1"; chmod +x "$d/vmbin/$1"; }
script() { rm -f "$payload/files/$1"; printf '#!/bin/sh\n%s\n' "$2" > "$payload/files/$1"; chmod +x "$payload/files/$1"; }
# package <version> <OpenClaw version>: the app's OpenClaw Server package, with the line that pins OpenClaw.
package() {
    local dir=$d/pkg/xr-claw-openclaw-server-$1
    mkdir -p "$dir"
    cat > "$dir/install.sh" << EOF
#!/usr/bin/env bash
OPENCLAW_VERSION=$2
package=$1
EOF
    cat >> "$dir/install.sh" << 'EOF'
case "$*" in
    --has-model) echo "has-model of $package" >> "$CALLS"; [ -e "$STATE/model" ]; exit ;;
    --ask-model) echo "ask-model of $package" >> "$CALLS"; exit 1 ;;
    --show-model) cat "$STATE/installed-model" 2> /dev/null; exit ;;
esac
echo "install.sh of $package OPENCLAW_SSH=${OPENCLAW_SSH:-}" >> "$CALLS"
echo "url=${XRCLAW_MODEL_URL:-} key=${XRCLAW_MODEL_API_KEY:-} model=${XRCLAW_MODEL:-}" > "$STATE/model-given"
[ ! -t 0 ] || : > "$STATE/install-on-terminal"
[ "${FAKE_INSTALL_EXIT:-0}" != 0 ] || : > "$STATE/model"
[ "${FAKE_INSTALL_EXIT:-0}" = 0 ] || { : > "$HOME/half-updated"; echo "Momo forgot" > "$HOME/MEMORY.md"; }
exit ${FAKE_INSTALL_EXIT:-0}
EOF
    chmod +x "$dir/install.sh"
    tar -czf "$payload/files/xr-claw-openclaw-server-$1.tar.gz" -C "$d/pkg" "xr-claw-openclaw-server-$1"
}
# run: the installer with the answers of the window as variables (an endpoint, its key and a model; no Login Item, no headset
# unless the case sets them) and no input (INPUT: a file as its input, what the window writes). NO_MODEL=1 gives no endpoint.
# CANCEL=1: the window's Cancel (#448). The case's stubs make the moment: one touches $d/state/at and waits for $d/state/go. Then the
# script, and only the script, gets the signal the window sends, and the stub goes on.
run() {
    mkdir -p "$d/tmp"
    if [ -z "${CANCEL:-}" ]; then out=$(invoke "$@" < "${INPUT:-/dev/null}" 2>&1); code=$?; return; fi
    rm -f "$d/state/at" "$d/state/go"
    invoke "$@" < "${INPUT:-/dev/null}" > "$d/out" 2>&1 &
    local pid=$!
    while [ ! -e "$d/state/at" ] && kill -0 "$pid" 2> /dev/null; do /bin/sleep 0.05; done
    kill -TERM "$pid" 2> /dev/null
    : > "$d/state/go"
    wait "$pid"; code=$?
    out=$(cat "$d/out")
}
invoke() {
    local url=${XRCLAW_MODEL_URL-https://llm.example.org/v1} key=${XRCLAW_MODEL_API_KEY-key secret-9} model=${XRCLAW_MODEL-site/m}
    [ -z "${NO_MODEL:-}" ] || url= key= model=
    PATH="$d/bin:/usr/bin:/bin" HOME="$h" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$d/launchagents" XRCLAW_APPLICATIONS_DIR="$d/Applications" TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" XRCLAW_FIREWALL="$d/bin/firewall" \
        UNITY_HUB_DIR="$d/nohub" ANDROID_HOME="$d/nosdk" SSH_AUTH_SOCK="$d/agent" FAKE_USER="${FAKE_USER:-$me}" \
        XRCLAW_MODEL_URL="$url" XRCLAW_MODEL_API_KEY="$key" XRCLAW_MODEL="$model" \
        XRCLAW_LOGIN_ITEM="${XRCLAW_LOGIN_ITEM:-n}" XRCLAW_HEADSET="${XRCLAW_HEADSET:-n}" \
        exec bash "$payload/install-xr-claw.sh" "$@"
}
# pause <stub> <body>: the stub stops at its start until the window's Cancel has come (CANCEL=1 run).
pause() { stub "$1" ": > \"\$CASE/state/at\"; while [ ! -e \"\$CASE/state/go\" ]; do /bin/sleep 0.05; done
$2"; }
called() { grep -q -- "$1" "$d/calls"; }
not_called() { ! called "$1"; }
says() { grep -qiF -- "$1" <<< "$out"; }
not_says() { ! says "$1"; }
unchanged() { [ -z "$(ls -A "$h")" ] && [ ! -e "$sys" ]; }
# The machine-readable lines of the steps (#446): "@@ step <n> <event> [<text>]".
step_line() { grep -qxF -- "$1" <<< "$out"; }
events() { grep '^@@ step ' <<< "$out" | grep -v '^@@ step [0-9]* part ' | awk '{print $3, $4}' | tr '\n' ' '; }

common


# realpackage: the app's OpenClaw Server package with the real install.sh, whose model discovery the models mode uses.
realpackage() {
    local dir=$d/pkg/xr-claw-openclaw-server-v1.2.3
    rm -rf "$dir"; mkdir -p "$dir"
    cp "$repo/openclaw-server-package/install.sh" "$dir/"
    tar -czf "$payload/files/xr-claw-openclaw-server-v1.2.3.tar.gz" -C "$d/pkg" "xr-claw-openclaw-server-v1.2.3"
}
# web <URL> <answer>: what the stubbed curl gets from the URL.
web() { mkdir -p "$d/state/web"; printf %s "$2" > "$d/state/web/$(printf %s "$1" | tr '/:' '__')"; }

# The machine-wide install record at $XRCLAW_SYSTEM_DIR/install (#437).
record() { sed -n "$1p" "$sys/install" 2>/dev/null; }

# An earlier version is installed; the app holds a later one.
upgrade() {
    fresh; run
    echo v1.3.0 > "$payload/VERSION"
    rm "$payload/files/XRClaw-v1.2.3.apk" "$payload/files/xr-claw-openclaw-server-v1.2.3.tar.gz"
    echo new > "$payload/files/XRClaw-v1.3.0.apk"; package v1.3.0 2026.10.10
    : > "$d/calls"
}

# The VM with Podman and the OpenClaw that the OpenClaw Server package pins, with no shell opened by the user.
vm_openclaw() { "$d/vm/.npm-global/bin/openclaw" --version 2> /dev/null; }

# After a failure, the record does not name the version, so the next run goes on.
unfinished() { [ "$(record 1)" != v1.2.3 ] && [ "$(record 2)" = "$sys/server" ] && [ "$(record 3)" = "$app" ]; }

# A key of XR Claw's own without a passphrase, authorised in the VM, that ssh takes for the VM without an agent (as at login).
authorized() { cat "$d/vm/.ssh/authorized_keys" 2> /dev/null; }

# Then the XR Claw Server: its own installer (models, token), the start in Wi-Fi mode and the check.
order() { grep -o "^install.sh\|^install-xr-claw-server.sh\|^xr-claw-autostart.sh [a-z]*\|^install-xr-claw-headset.sh" "$d/calls" | uniq | tr '\n' ' '; }

line() { grep -n -m1 -- "$1" "$d/calls" | cut -d: -f1; }
before() { [ -n "$(line "$1")" ] && [ -n "$(line "$2")" ] && [ "$(line "$1")" -lt "$(line "$2")" ]; }

# With the XR Claw Server's own scripts and tools/adb.sh in the app: what the installer gives them is enough.
real() {
    local f
    for f in install-xr-claw-server.sh:xr-claw-server-package/install-xr-claw-server.sh xr-claw-autostart.sh:xr-claw-autostart.sh \
        tools/xrclaw-paths.sh:tools/xrclaw-paths.sh tools/adb.sh:tools/adb.sh tools/unity-env.sh:tools/unity-env.sh tools/openclaw-server-ssh.sh:tools/openclaw-server-ssh.sh; do
        rm -f "$payload/files/${f%:*}"; cp "$repo/${f#*:}" "$payload/files/${f%:*}"
    done
    mkdir -p "$app"
    echo '{"gateway":{"auth":{"token":"secret-token-123"}}}' > "$d/openclaw.json"
    stub curl 'while [ $# -gt 0 ]; do [ "$1" != -o ] || [ "$2" = /dev/null ] || echo model > "$2"; shift; done'
    stub ssh 'echo "ssh $*${SSH_AUTH_SOCK:+ [with agent]}" >> "$CALLS"
case "$*" in
    *-O*) exit 1 ;;
    *BatchMode*" true") exit 0 ;;
    *"cat .openclaw/openclaw.json") cat "$CASE/openclaw.json"; exit ;;
esac
[ "$1" != -t ] || shift
shift
cd "$CASE/vm" && HOME="$CASE/vm" bash -c "$*"'
}

part1() {

# The requirement checks stop before any change.
fresh; FAKE_ARCH=x86_64 run
assert "an Intel Mac: it stops" [ $code != 0 ]
assert "... says it needs Apple silicon" says "Apple silicon"
assert "... and changes nothing" unchanged
fresh; FAKE_GROUPS='staff everyone' run
assert "no admin rights: it stops" [ $code != 0 ]
assert "... instructs an administrator to install" says "An administrator must install"
assert "... and changes nothing" unchanged
fresh; rm "$d/bin/brew"; run
assert "no Homebrew: it stops" [ $code != 0 ]
assert "... points to brew.sh" says "https://brew.sh"
assert "... and changes nothing" unchanged

fresh; FAKE_RAM=8589934592 run
assert "8 GB RAM: a warning that names it" says "Warning: this Mac has 8 GB RAM"
fresh; FAKE_FREE_KB=10000000 run
assert "10 GB free: a warning that names it" says "Warning: only 10 GB of disk space are free"
fresh; FAKE_RAM=17179869184 FAKE_FREE_KB=24414063 run
assert "16 GB RAM and 25 GB free: no warning" not_says "Warning:"

# Unattended (#446): the answers come as variables, nothing is read from the input.
fresh; run
assert "with its answers and no input: it succeeds" [ $code = 0 ]
assert "... asks no question" not_says "[y/N]"
assert "... server/ holds the app's files, and the job's plist" diff -r -x de.haw-kiel.xrclaw-server.plist "$payload/files" "$sys/server"
assert "... split layout directories exist" bash -c "[ -d '$sys/config' ] && [ -d '$sys/data/tls' ] && [ -d '$sys/data/held' ] && [ -d '$sys/models' ] && [ -d '$sys/cache/huggingface' ] && [ -d '$sys/cache/xrclaw-ecapa' ] && [ -d '$sys/cache/uv/cache' ] && [ -d '$sys/cache/uv/python' ]"
assert "... they belong to the installing account" [ "$(stat -f %Su "$sys" "$sys/config" "$sys/models" "$sys/data" "$sys/cache" | sort -u)" = "$me" ]
assert "... the record holds the version" [ "$(record 1)" = v1.2.3 ]
assert "... the server folder" [ "$(record 2)" = "$sys/server" ]
assert "... and the app" [ "$(record 3)" = "$app" ]
assert "... the record is mode 644 and group staff" bash -c "[ \"\$(stat -f %Lp '$sys/install')\" = 644 ] && [ \"\$(stat -f %Sg '$sys/install')\" = staff ]"
assert "... config/ is mode 750 and group staff" bash -c "[ \"\$(stat -f %Lp '$sys/config')\" = 750 ] && [ \"\$(stat -f %Sg '$sys/config')\" = staff ]"
assert "... multipass passphrase is generated, set on multipass, and stored mode 640 group staff" bash -c "[ -s '$sys/config/multipass-passphrase' ] && [ \"\$(stat -f %Lp '$sys/config/multipass-passphrase')\" = 640 ] && [ \"\$(stat -f %Sg '$sys/config/multipass-passphrase')\" = staff ] && grep -qxF \"multipass set local.passphrase=\$(cat '$sys/config/multipass-passphrase')\" '$d/calls'"
assert "... multipass, which restarts after a new passphrase, answers again before the VM step" bash -c "awk '/^multipass set local.passphrase=/ {s=1} s && /^multipass list/ {l=1} l && /^multipass (info|launch)/ {ok=1} END {exit !ok}' '$d/calls'"
assert "... data/tls/ is mode 770 and group staff" bash -c "[ \"\$(stat -f %Lp '$sys/data/tls')\" = 770 ] && [ \"\$(stat -f %Sg '$sys/data/tls')\" = staff ]"
assert "... data/ and cache/ have inherited staff ACLs" bash -c "ls -led '$sys/data' | grep -q 'group:staff allow .*file_inherit,directory_inherit' && ls -led '$sys/data/tls' | grep -q 'group:staff allow .*file_inherit,directory_inherit' && ls -led '$sys/cache' | grep -q 'group:staff allow .*file_inherit,directory_inherit'"
assert "... a file created under umask 022 inside data/ inherits staff write ACL" bash -c "(umask 022; : > '$sys/data/probe.tmp') && ls -le '$sys/data/probe.tmp' | grep -q 'group:staff inherited allow .*write' && rm -f '$sys/data/probe.tmp'"
assert "... server/, config/ and models/ let every administrator write, as does what is created in them" bash -c "for f in '$sys' '$sys/server' '$sys/config' '$sys/models'; do ls -led \"\$f\" | grep -q 'group:admin .*allow .*add_file.*delete_child' || exit 1; done; ls -le '$sys/server/XRClaw-v1.2.3.apk' | grep -q 'group:admin inherited allow .*write'"
assert "... data/ keeps only the staff ACL" bash -c "! ls -led '$sys/data' | grep -q 'group:admin'"
assert "... it says where XR Claw is" says "is in $sys/server"

# The steps of the installer window, 3 to 9, each reported in one line (#446).
fresh; run
assert "every step reports its start and end, in the window's order" [ "$(events)" = "3 start 3 done 4 start 4 done 5 start 5 done 6 start 6 done 7 start 7 done 8 start 8 done 9 skipped " ]
assert "... step 3 is named as in the window" step_line "@@ step 3 start Install prerequisites"
assert "... step 4" step_line "@@ step 4 start Install XR Claw"
assert "... step 5" step_line "@@ step 5 start Create OpenClaw VM"
assert "... step 6" step_line "@@ step 6 start Install OpenClaw in the VM"
assert "... step 7" step_line "@@ step 7 start Download speech models"
assert "... step 8" step_line "@@ step 8 start Start the XR Claw Server"
assert "... step 9, without a headset chosen, is skipped" step_line "@@ step 9 skipped"
assert "... the parts of a step are reported as they start" step_line "@@ step 4 part Shared folders in $sys"
fresh; FAKE_LAUNCH_EXIT=2 run
assert "a failing step reports the failure, with a reason" bash -c "grep -q '^@@ step 5 failed .' <<< \"$out\""
assert "... and no step after it starts" bash -c "! grep -q '^@@ step [6-9]' <<< \"$out\""

# No endpoint given: a fresh install stops before any change; one whose VM has a model keeps it (part4).
fresh; NO_MODEL=1 run
assert "no endpoint and no model to keep: it stops" [ $code != 0 ]
assert "... names the variable to set" says "XRCLAW_MODEL_URL"
assert "... and changes nothing" unchanged

}

part2() {
# A later version: server/ is atomically replaced (old scripts, APK and package go), while config/, data/, models/, and cache/ stay.
fresh; run
orig_pass=$(cat "$sys/config/multipass-passphrase" 2>/dev/null)
echo tok > "$sys/config/OpenClawToken.txt"
echo "ubuntu@192.0.2.5" > "$sys/config/OpenClawSsh.txt"
echo '{"Anna":[]}' > "$sys/data/voiceprints.json"
echo '{"ts":1}' > "$sys/data/utterances.jsonl"
echo cert > "$sys/data/tls/root.crt"
echo model > "$sys/models/ggml-large-v3-turbo-q5_0.bin"
echo cached > "$sys/cache/huggingface/marker"
echo stale > "$sys/server/obsolete-file.sh"
echo v1.3.0 > "$payload/VERSION"
rm "$payload/files/XRClaw-v1.2.3.apk" "$payload/files/xr-claw-openclaw-server-v1.2.3.tar.gz"
echo new > "$payload/files/XRClaw-v1.3.0.apk"; package v1.3.0 2026.10.10
: > "$d/calls"
run
assert "a later version: upgrades in place at fixed machine-wide root" [ "$code $(record 1) $(record 2)" = "0 v1.3.0 $sys/server" ]
assert "... the earlier APK and OpenClaw Server package go" [ "$(cd "$sys/server" && ls *.apk *.tar.gz | LC_ALL=C sort | tr '\n' ' ')" = "XRClaw-v1.3.0.apk xr-claw-openclaw-server-v1.3.0.tar.gz " ]
assert "... stale files in server/ are removed by atomic swap (no server.new/server.old left)" bash -c "[ ! -e '$sys/server/obsolete-file.sh' ] && [ ! -e '$sys/server.new' ] && [ ! -e '$sys/server.old' ]"
assert "... config/, data/, tls/, models/, and cache/ are preserved" bash -c "[ \"\$(cat '$sys/config/OpenClawToken.txt')\" = tok ] && [ \"\$(cat '$sys/data/voiceprints.json')\" = '{\"Anna\":[]}' ] && [ \"\$(cat '$sys/data/utterances.jsonl')\" = '{\"ts\":1}' ] && [ \"\$(cat '$sys/data/tls/root.crt')\" = cert ] && [ \"\$(cat '$sys/models/ggml-large-v3-turbo-q5_0.bin')\" = model ] && [ \"\$(cat '$sys/cache/huggingface/marker')\" = cached ]"
assert "... multipass passphrase is preserved unchanged on upgrade" bash -c "[ -n '$orig_pass' ] && [ \"\$(cat '$sys/config/multipass-passphrase')\" = '$orig_pass' ] && ! grep -q '^multipass set local.passphrase=' '$d/calls'"

# Pending upgrade run by a non-admin account refuses cleanly without touching the install.
upgrade; FAKE_GROUPS='staff everyone' run
assert "pending upgrade as non-admin: it stops" [ $code != 0 ]
assert "... instructs an administrator to install" says "An administrator must install"
assert "... and leaves the installed version untouched" [ "$(record 1)" = v1.2.3 ]

upgrade; run
assert "a re-run says which version it replaces" says "XR Claw v1.2.3 is installed there: this replaces it with v1.3.0"
assert "... and what it keeps" says "virtual machine openclaw, Momo's memory, the token and your voiceprints are kept"
assert "... the autostart job is stopped while the earlier version is still in place" called '^stopped with: XRClaw-v1.2.3.apk$'
assert "... and the running XR Claw Tray is quit" called '^pkill -x xr-claw-tray$'
assert "... then the new version is there" [ "$code $(record 1) $(cd "$sys/server" && ls *.apk)" = "0 v1.3.0 XRClaw-v1.3.0.apk" ]
upgrade; : > "$d/state/by-hand"; run
assert "an XR Claw Server started by hand: it stops and says to stop that" bash -c "[ $code != 0 ] && grep -q 'Ctrl+C' <<< \"$out\""
assert "... before it replaces anything" [ -f "$sys/server/XRClaw-v1.2.3.apk" ]
fresh; run
assert "a first install names nothing to replace" not_says "replaces"

# A downloaded app: its files carry the quarantine flag, which must not reach the scripts in the install folder.
fresh; xattr -r -w com.apple.quarantine '0083;0;Safari;' "$payload"; run
assert "the copied files carry no quarantine flag" bash -c "[ -f '$sys/server/xr-claw-autostart.sh' ] && ! xattr -r '$sys/server' | grep -q quarantine"

# One installer at a time.
fresh; mkdir -p "$d/tmp"
(exec 9>> "$d/tmp/xrclaw-installer.lock"; lockf -s -t 0 9; : > "$d/state/locked"; while [ -e "$d/state/locked" ]; do /bin/sleep 0.1; done) &
holder=$!
while [ ! -e "$d/state/locked" ]; do /bin/sleep 0.1; done
run
assert "while an installer runs, a second one stops" [ $code != 0 ]
assert "... says so" says "already running"
assert "... and changes nothing" bash -c "[ -z \"\$(ls -A '$h')\" ] && [ ! -e '$sys' ] && [ ! -s '$d/calls' ]"
rm "$d/state/locked"; wait "$holder"
run
assert "... once the first one has ended, it runs: the lock file left behind does not matter" [ "$code $(record 1)" = "0 v1.2.3" ]
# A process that the headset step leaves behind (the adb server) does not hold the lock.
fresh; script install-xr-claw-headset.sh '/bin/sleep 20 > /dev/null 2>&1 &
echo $! > "$STATE/left"'
XRCLAW_HEADSET=y run
assert "a process left by the headset step does not lock out the next run" bash -c "lockf -s -t 0 '$d/tmp/xrclaw-installer.lock' true"
kill "$(cat "$d/state/left")" 2> /dev/null

}

part3() {
# Install XR Claw.app opened from the DMG or translocated by macOS (#447): step 4 puts the XR Claw.app it holds into Applications,
# whose path stays, without the quarantine flag of the download.
fresh; xattr -r -w com.apple.quarantine '0083;0;Safari;' "$payload/XR Claw.app"; run
assert "from the DMG: it succeeds" [ $code = 0 ]
assert "... step 4 copies XR Claw to Applications" step_line "@@ step 4 part Copy XR Claw to Applications"
assert "... XR Claw.app is in Applications" grep -q "tray v1.2.3" "$app/Contents/MacOS/xr-claw-tray"
assert "... without the quarantine flag" bash -c "! xattr -r '$app' | grep -q quarantine"
assert "... through the administrator dialog" called '^osascript administrator$'
assert "... the record names the app in Applications" [ "$(record 3)" = "$app" ]
assert "... and the tray opens from there" called "^open $app\$"
echo "old" > "$app/Contents/MacOS/old-file"; echo v1.3.0 > "$payload/VERSION"; echo "tray v1.3.0" > "$payload/XR Claw.app/Contents/MacOS/xr-claw-tray"; run
assert "a later version replaces XR Claw.app as a whole" bash -c "grep -q 'tray v1.3.0' '$app/Contents/MacOS/xr-claw-tray' && [ ! -e '$app/Contents/MacOS/old-file' ]"
fresh; mkdir -p "$d/AppTranslocation/1"; mv "$d/Volumes/XR Claw/Install XR Claw.app" "$d/AppTranslocation/1/"; payload="$d/AppTranslocation/1/Install XR Claw.app/Contents/Resources/payload"; run
assert "translocated: it succeeds and puts XR Claw.app into Applications" bash -c "[ $code = 0 ] && [ -f '$app/Contents/MacOS/xr-claw-tray' ] && [ \"\$(sed -n 3p '$sys/install')\" = '$app' ]"
fresh; FAKE_ADMIN_CANCEL=1 run
assert "a cancelled administrator dialog leaves Applications as it was" [ ! -e "$app" ]

# --- step 3: the prerequisites, with Homebrew; multipass's package asks for the password in a dialog (#446) -------------
fresh; run
assert "with every tool there, Homebrew installs nothing" not_called '^brew'
fresh; missing multipass adb whisper-server uv caddy; run
assert "without the tools: it succeeds" [ $code = 0 ]
assert "... Homebrew installs multipass, with a dialog for sudo's password" called '^brew install -y --cask multipass \[askpass\]$'
assert "... and adb, without one" called '^brew install -y --cask android-platform-tools$'
assert "... and the XR Claw Server's tools" bash -c "grep -qx 'brew install -y whisper-cpp' '$d/calls' && grep -qx 'brew install -y uv' '$d/calls' && grep -qx 'brew install -y caddy' '$d/calls'"
assert "... all in step 3, before anything changes" before '^brew install -y caddy' '^osascript administrator'
assert "... it says why a password is asked" says "multipass asks for your password"
assert "... step 3 names its parts" bash -c "grep -q '^@@ step 3 part multipass' <<< \"$out\" && grep -q '^@@ step 3 part caddy' <<< \"$out\""
fresh; missing multipass; FAKE_BREW_EXIT=1 run
assert "Homebrew fails: step 3 fails" bash -c "[ $code != 0 ] && grep -q '^@@ step 3 failed' <<< \"$out\""
assert "... before anything changes" [ ! -e "$sys" ]
fresh; missing multipass; FAKE_ASKPASS_CANCEL=1 run
assert "the password dialog of step 3 cancelled: it stops, reporting the cancelled password (#448)" bash -c "[ $code != 0 ] && grep -qx '@@ step 3 cancelled password' <<< \"$out\" && ! grep -q '^@@ step 3 failed' <<< \"$out\""
assert "... before anything changes" [ ! -e "$sys" ]

# --- step 4: one administrator dialog for every change to the Mac, never sudo (#446) ---------------------------------------
fresh; run
assert "every change that needs root goes through one administrator dialog" [ "$(grep -c '^osascript administrator' "$d/calls")" = 1 ]
assert "... and nothing asks for a password with sudo" not_called '^sudo'
splist=$sys/server/de.haw-kiel.xrclaw-server.plist
assert "... the XR Claw Server's plist goes to root in it, for every account (#445)" called "^chown root:wheel $splist\$"
assert "... mode 644, without the administrators' ACL of server/" bash -c "[ \"\$(/usr/bin/stat -f %Lp '$splist')\" = 644 ] && [ \"\$(ls -le '$splist' | wc -l | tr -d ' ')\" = 1 ]"
fresh; FAKE_ADMIN_CANCEL=1 run
assert "the dialog cancelled: it stops" [ $code != 0 ]
assert "... step 4 reports the cancelled password, not a failure (#448)" bash -c "grep -qx '@@ step 4 cancelled password' <<< \"$out\" && ! grep -q '^@@ step 4 failed' <<< \"$out\""
assert "... the shared folders are not made" [ ! -e "$sys/server" ]
assert "... and multipass has no passphrase that is not stored" not_called '^multipass set'
run
assert "... the next run stores the passphrase that multipass gets" bash -c "[ $code = 0 ] && [ \"\$(grep -c '^multipass set local.passphrase=' '$d/calls')\" = 1 ] && grep -qxF \"multipass set local.passphrase=\$(cat '$sys/config/multipass-passphrase')\" '$d/calls'"
fresh; FAKE_FIREWALL_ON=1 run
assert "a firewall that is on: step 4 names the rule" step_line "@@ step 4 part Firewall rule for the reverse proxy"
assert "... gets the rule for the reverse proxy" called "^firewall --add $d/bin/caddy as "
assert "... and lets it in" called "^firewall --unblockapp $d/bin/caddy as "
fresh; run
assert "a firewall that is off gets no rule" not_called '^firewall --add'
assert "... and step 4 names none" not_says "part Firewall"

# --- step 5: the VM ------------------------------------------------------------------------------------------------------
fresh; run
assert "without a VM: it is created" called '^multipass launch 24.04 --name openclaw --cpus 4 --memory 4G --disk 10G$'
assert "... Podman is installed in it" called '^vm apt-get .*install -y podman$'
assert "... and OpenClaw in the package's version" [ "$(vm_openclaw)" = "OpenClaw 2026.10.10" ]
assert "... and the user opens no shell" not_called '^multipass shell'
: > "$d/calls"; run
assert "a re-run keeps the VM" not_called '^multipass launch\|^multipass delete'
assert "... and installs neither Podman nor OpenClaw again" not_called '^vm apt-get\|^vm curl'
package v1.2.3 2026.11.1; run
assert "a package that pins another OpenClaw: it is installed" [ "$(vm_openclaw)" = "OpenClaw 2026.11.1" ]
fresh; echo 3 > "$d/state/daemon-down"; run
assert "multipass not ready right after its install: it waits" [ $code = 0 ]
fresh; FAKE_LAUNCH_EXIT=2 run
assert "the launch fails halfway: it stops" [ $code != 0 ]
assert "... the record keeps folder and app, but not the version" unfinished
: > "$d/calls"; run
assert "... the next run takes the VM that is there and finishes" [ "$code $(record 1)" = "0 v1.2.3" ]
assert "... without a second launch" not_called '^multipass launch'
fresh; FAKE_APT_EXIT=100 run
assert "apt fails in the VM: it stops" [ $code != 0 ]
: > "$d/calls"; run
assert "... the next run repairs apt and installs Podman" called '^vm dpkg --configure -a$'
assert "... and finishes" [ $code = 0 ]
fresh; mkdir -p "$h/.ssh"; printf 'Host example\n    User me\n' > "$h/.ssh/config"; run
assert "a key without a passphrase is created" called '^ssh-keygen .*-t ed25519 -N  .*-f '"$h/.ssh/xrclaw_ed25519"'$'
assert "... and authorised in the VM" [ "$(authorized)" = "ssh-ed25519 XRCLAWKEY xrclaw" ]
assert "... ssh takes it for the VM's address" bash -c "grep -A3 '^Host 192.0.2.5$' '$h/.ssh/config' | grep -q 'IdentityFile ~/.ssh/xrclaw_ed25519'"
assert "... the other hosts of ~/.ssh/config stay" grep -q '^Host example$' "$h/.ssh/config"
assert "... the VM's host key, read from the VM, is known" grep -q '^192.0.2.5 ssh-ed25519 VMHOSTKEY' "$h/.ssh/known_hosts"
assert "... and the login is tried without prompt or agent" called '^ssh -o BatchMode=yes -o ConnectTimeout=10 ubuntu@192.0.2.5 true$'
: > "$d/calls"; FAKE_VM_IP=192.0.2.77 run
assert "a re-run keeps the key" not_called '^ssh-keygen .*-t '
assert "... authorised once" [ "$(authorized)" = "ssh-ed25519 XRCLAWKEY xrclaw" ]
assert "... and a new address of the VM replaces the old one in ~/.ssh/config" [ "$(grep '^Host ' "$h/.ssh/config" | tr '\n' ' ')" = "Host example Host 192.0.2.77 " ]
assert "... and in known_hosts" [ "$(cut -d' ' -f1 "$h/.ssh/known_hosts" | tr '\n' ' ')" = "192.0.2.77 " ]
fresh; FAKE_LOGIN_EXIT=255 run
assert "the key does not log in: it stops" bash -c "[ $code != 0 ]"

}

part4() {
# --- step 6: the OpenClaw Server package's installer runs in the VM, with the endpoint, key and model given --------------------
fresh; run
assert "the package's installer runs in the VM" called '^install.sh of v1.2.3 OPENCLAW_SSH=ubuntu@192.0.2.5$'
assert "... with the endpoint, key and model given" [ "$(cat "$d/state/model-given")" = "url=https://llm.example.org/v1 key=key secret-9 model=site/m" ]
assert "... and no terminal to ask on" [ ! -e "$d/state/install-on-terminal" ]
assert "the model file in the machine is only its user's to read" [ "$(sort -u "$d/state/model-file-mode")" = 600 ]
assert "... and is gone at the end" [ ! -e "$d/vm/xr-claw-model.env" ]
assert "the key is on no command line" bash -c "! grep -q 'secret-9' '$d/calls'"
assert "... in no output" not_says "secret-9"
assert "... and in no file on this Mac" bash -c "! grep -rq 'secret-9' '$h' '$sys' '$d/tmp'"
rm "$payload/files/xr-claw-openclaw-server-v1.2.3.tar.gz"; package v1.3.0 2026.10.10; echo v1.3.0 > "$payload/VERSION"
: > "$d/calls"; run
assert "a later version: its package's installer runs, not the earlier one" called '^install.sh of v1.3.0 '
assert "... once" [ "$(grep -c '^install.sh ' "$d/calls")" = 1 ]
fresh; FAKE_INSTALL_EXIT=1 run
assert "the package's installer fails: it stops, unfinished" bash -c "[ $code != 0 ] && ! grep -qx v1.2.3 '$sys/install'"
assert "... step 6 fails" bash -c "grep -q '^@@ step 6 failed' <<< \"$out\""
assert "... the model file is gone all the same" [ ! -e "$d/vm/xr-claw-model.env" ]
run
assert "... the next run finishes" [ "$code $(record 1)" = "0 v1.2.3" ]
# A re-run without an endpoint keeps the model of the OpenClaw Server there is.
fresh; run; : > "$d/calls"; NO_MODEL=1 run
assert "a re-run without an endpoint, with a model to keep: it succeeds" [ $code = 0 ]
assert "... it looked, with the virtual machine started" before '^multipass start openclaw' '^has-model'
assert "... and the package's installer keeps the model" grep -qx 'url= key= model=' "$d/state/model-given"
rm "$d/state/model"; : > "$d/calls"; NO_MODEL=1 run
assert "... without a model to keep it stops before any change" bash -c "[ $code != 0 ] && ! grep -q '^xr-claw-autostart.sh stop' '$d/calls'"

# --- steps 7 and 8: the XR Claw Server ----------------------------------------------------------------------------------------
fresh; OPENCLAW_SSH=someone@elsewhere run
assert "the XR Claw Server's installer runs in the install folder, with the VM as OpenClaw Server" called "^install-xr-claw-server.sh OPENCLAW_SSH=ubuntu@192.0.2.5 in $sys/server,"
assert "... when the record names the folder but not yet the version" called ', record: installing v1.2.3$'
assert "... its tools were installed in step 3, and the Login Item in step 4" grep -qx 'XRCLAW_BREW=y XRCLAW_LOGIN_ITEM=n' "$d/state/server-answers"
assert "the XR Claw Server starts, in Wi-Fi mode unless the job that is there says otherwise" called '^xr-claw-autostart.sh enable --keep OPENCLAW_SSH=ubuntu@192.0.2.5$'
assert "in this order: OpenClaw Server, XR Claw Server, start, check" [ "$(order)" = "xr-claw-autostart.sh status xr-claw-autostart.sh plist xr-claw-autostart.sh stop install.sh install-xr-claw-server.sh xr-claw-autostart.sh enable xr-claw-autostart.sh status " ]
assert "it ends saying that both servers answer" says "Both servers answer"
assert "... and opens XR Claw.app" called '^open .*XR Claw.app$'
fresh; FAKE_SERVER_EXIT=1 run
assert "the XR Claw Server's installer fails: step 7 fails and nothing starts" bash -c "[ $code != 0 ] && grep -q '^@@ step 7 failed' <<< \"$out\" && ! grep -q '^xr-claw-autostart.sh enable' '$d/calls'"
fresh; FAKE_TTS='no answer' run
assert "a service stays silent: it fails" [ $code != 0 ]
assert "... names it" says "TTS server (8100): no answer"
assert "... and says while it waits what it waits for" says "still waiting for:   TTS server (8100): no answer"
assert "... and the log" says "$sys/data/xrclaw-server.log"
assert "... step 8 fails" bash -c "grep -q '^@@ step 8 failed' <<< \"$out\""
assert "... and is unfinished" unfinished
# The first start downloads the models: the check waits for it.
fresh; script xr-claw-autostart.sh '[ "$1" = status ] || exit 0
echo "  Caddy HTTPS (18443): answers"
[ -e "$STATE/tts" ] && echo "  TTS server (8100): answers" || { echo "  TTS server (8100): no answer"; : > "$STATE/tts"; }'; run
assert "a service that answers only later: it waits and succeeds" [ $code = 0 ]

}

part5() {
# --- step 9: the headset (#412): optional, after the XR Claw Server has started in Wi-Fi mode ---------------------------
fresh; XRCLAW_HEADSET=y run
assert "with a headset chosen, the headset script waits for the headset, in the install folder" called "^install-xr-claw-headset.sh --wait OPENCLAW_SSH=ubuntu@192.0.2.5 in $sys/server,"
assert "... when the servers are set up and recorded" called ', record: v1.2.3$'
assert "... after the start and the check" [ "$(order)" = "xr-claw-autostart.sh status xr-claw-autostart.sh plist xr-claw-autostart.sh stop install.sh install-xr-claw-server.sh xr-claw-autostart.sh enable xr-claw-autostart.sh status install-xr-claw-headset.sh " ]
assert "... step 9 starts and ends" bash -c "grep -q '^@@ step 9 start Install on the headset' <<< \"$out\" && grep -q '^@@ step 9 done' <<< \"$out\""
fresh; run
assert "without a headset chosen, the headset is left alone, and the setup succeeds" bash -c "[ $code = 0 ] && ! grep -q '^install-xr-claw-headset.sh' '$d/calls'"
assert "... it says how to do it later" says "bash install-xr-claw-headset.sh --wait"
fresh; printf 's\n' > "$d/input"; INPUT=$d/input XRCLAW_HEADSET=y run
assert "the window's input reaches the headset script, and nothing before it reads it" called "^headset: XRCLAW_STEP=9 read s$"
fresh; FAKE_HEADSET_EXIT=3 XRCLAW_HEADSET=y run
assert "a skipped headset step: the setup succeeds" [ "$code $(record 1)" = "0 v1.2.3" ]
assert "... step 9 is reported skipped" step_line "@@ step 9 skipped"
fresh; FAKE_HEADSET_EXIT=1 XRCLAW_HEADSET=y run
assert "a failing headset step: the servers stay set up" [ "$(record 1)" = v1.2.3 ]
assert "... step 9 fails" bash -c "grep -q '^@@ step 9 failed' <<< \"$out\""
assert "... it says so, and how to try again" bash -c "grep -q 'The headset is not set up' <<< \"$out\" && grep -q 'bash install-xr-claw-headset.sh --wait' <<< \"$out\""
# A job switched to cable mode stays so: no Caddy to wait for, and no headset over Wi-Fi.
fresh; FAKE_MODE=cable XRCLAW_HEADSET=y run
assert "autostart in cable mode: the check needs no Caddy" [ $code = 0 ]
assert "... the headset step, which needs Wi-Fi mode, is skipped with the reason" bash -c "! grep -q '^install-xr-claw-headset.sh' '$d/calls' && grep -q '^@@ step 9 skipped .*Wi-Fi mode' <<< \"$out\""
assert "... it says how to install the client" says "./xr-claw-autostart.sh enable && bash install-xr-claw-headset.sh --wait"
assert "... how to set the Mac back to cable mode" says "./xr-claw-autostart.sh enable --cable"
assert "... and the headset: no Wi-Fi address in this version's app" says 'tools/adb.sh shell rm /sdcard/Android/data/de.hawkiel.xrclaw.v1_2_3/files/xrclaw.json'
assert "... and the ports over the cable" says 'for port in 8080 8090 8100 18789; do tools/adb.sh reverse tcp:$port tcp:$port; done'
# With the XR Claw Server's real scripts.
fresh; real; stub adb ':'; XRCLAW_LOGIN_ITEM=y run
assert "with the real scripts: it succeeds" [ $code = 0 ]
assert "... nothing asks for a password with sudo" not_called '^sudo'
assert "... the OpenClaw Server's token is in system config/ with mode 640" bash -c "[ \"\$(cat '$sys/config/OpenClawToken.txt' 2> /dev/null)\" = secret-token-123 ] && [ \"\$(stat -f %Lp '$sys/config/OpenClawToken.txt' 2> /dev/null)\" = 640 ]"
assert "... and the VM is its SSH target in system config/" [ "$(cat "$sys/config/OpenClawSsh.txt" 2> /dev/null)" = ubuntu@192.0.2.5 ]
assert "... and the models are in system models/" [ -s "$sys/models/ggml-large-v3-turbo-q5_0.bin" -a -s "$sys/models/ggml-silero-v5.1.2.bin" ]
assert "... the machine-wide tray LaunchAgent is written in step 4 (no osascript Login Item)" bash -c "[ -f '$d/launchagents/de.haw-kiel.xr-claw-tray.plist' ] && grep -qF '<string>$app</string>' '$d/launchagents/de.haw-kiel.xr-claw-tray.plist' && ! grep -q 'make login item' '$d/calls'"
assert "... the shared autostart job lives in server/ and runs in Wi-Fi mode" bash -c "[ -f '$sys/server/de.haw-kiel.xrclaw-server.plist' ] && grep -q '<string>--wifi</string>' '$sys/server/de.haw-kiel.xrclaw-server.plist' && [ ! -e '$h/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist' ]"
assert "... step 4 gave it to root, and step 8 found it as it would write it (#445)" bash -c "grep -q '^chown root:wheel $sys/server/de.haw-kiel.xrclaw-server.plist\$' '$d/calls' && ! grep -q OPENCLAW_SSH '$sys/server/de.haw-kiel.xrclaw-server.plist'"
: > "$d/calls"; XRCLAW_LOGIN_ITEM=y run
assert "... Start again with everything in place: step 4 is already done, without a dialog or sudo" bash -c "[ $code = 0 ] && grep -qx '@@ step 4 already done' <<< \"\$0\" && ! grep -q '^osascript administrator\|^sudo' '$d/calls'" "$out"
: > "$d/state/root-owned"; : > "$d/calls"; XRCLAW_LOGIN_ITEM=y run
assert "... the plist not root's: step 4 gives it to root again" bash -c "[ $code = 0 ] && grep -qx '@@ step 4 done' <<< \"\$0\" && grep -q '^chown root:wheel' '$d/calls' && ! grep -q '^sudo' '$d/calls'" "$out"
# Upgrading preserves --cable and --voiceprints from the old shared plist across the atomic server/ swap.
PATH="$d/bin:/usr/bin:/bin" HOME="$h" XRCLAW_SYSTEM_DIR="$sys" TMPDIR="$d/tmp" CASE="$d" CALLS="$d/calls" STATE="$d/state" XRCLAW_FIREWALL="$d/bin/firewall" "$sys/server/xr-claw-autostart.sh" enable --cable --voiceprints "/opt/demo/vp.json" > /dev/null 2>&1
echo v1.3.0 > "$payload/VERSION"
rm "$payload/files/XRClaw-v1.2.3.apk" "$payload/files/xr-claw-openclaw-server-v1.2.3.tar.gz"
echo new > "$payload/files/XRClaw-v1.3.0.apk"; package v1.3.0 2026.10.10
run
assert "upgrade preserves --cable and --voiceprints across atomic server/ swap" bash -c "[ $code = 0 ] && [ -f '$sys/server/de.haw-kiel.xrclaw-server.plist' ] && ! grep -q '<string>--wifi</string>' '$sys/server/de.haw-kiel.xrclaw-server.plist' && grep -qF '<string>/opt/demo/vp.json</string>' '$sys/server/de.haw-kiel.xrclaw-server.plist'"
fresh; real; stub adb ':'; run
assert "without the Login Item there is no tray LaunchAgent or Login Item, and the setup still finishes" bash -c "[ $code = 0 ] && [ ! -e '$d/launchagents/de.haw-kiel.xr-claw-tray.plist' ] && ! grep -q 'login item' '$d/calls'"
fresh; real; missing adb; run
assert "tools/adb.sh finds no adb: Homebrew installs it" called '^brew install -y --cask android-platform-tools$'

}

part6() {
# --- check: the system check of the installer window, step 1 (#447) ---------------------------------------------------
fresh; NO_MODEL=1 run check
assert "check on a Mac without XR Claw: it succeeds" [ $code = 0 ]
assert "... as step 1 of the window" step_line "@@ step 1 start System check"
assert "... with a part for each of its checks" bash -c "[ \"\$(grep '^@@ step 1 part ' <<< \"\$0\" | cut -d' ' -f5- | tr '\n' ',')\" = 'macOS version,An administrator account,Homebrew,Free disk space,Internet connection,Existing installation and VM,' ]" "$out"
assert "... and their results" bash -c "grep -qx '@@ step 1 result ok macOS 15.2 on Apple silicon' <<< \"\$0\" && grep -qx '@@ step 1 result ok Internet connection' <<< \"\$0\"" "$out"
assert "... step 1 is done" step_line "@@ step 1 done"
assert "... and nothing is installed" step_line "@@ existing nothing"
assert "... it changes nothing" bash -c "[ -z \"\$(ls -A '$h')\" ] && [ ! -e '$sys' ] && [ ! -e '$app' ]"
assert "... and runs neither Homebrew, a dialog nor a step of the install" bash -c "! grep -q '^brew\|^osascript\|^multipass launch' '$d/calls' && ! grep -q '^@@ step [3-9]' <<< \"\$0\"" "$out"
fresh; NO_MODEL=1 FAKE_RAM=8589934592 FAKE_FREE_KB=1000000 run check
assert "check with little memory and disk: it warns and goes on" bash -c "[ $code = 0 ] && grep -q '^@@ step 1 result warn this Mac has 8 GB RAM' <<< \"\$0\" && grep -q '^@@ step 1 result warn only 1 GB of disk space' <<< \"\$0\" && grep -qx '@@ existing nothing' <<< \"\$0\"" "$out"
fresh; NO_MODEL=1 FAKE_MACOS=12.7.4 run check
assert "check on macOS 12: step 1 fails, naming the version it needs" bash -c "[ $code != 0 ] && grep -q '^@@ step 1 failed .*macOS 13' <<< \"\$0\"" "$out"
fresh; NO_MODEL=1 FAKE_GROUPS="staff everyone" run check
assert "check from an account without admin rights: step 1 fails" bash -c "[ $code != 0 ] && grep -q '^@@ step 1 failed .*admin' <<< \"\$0\"" "$out"
fresh; missing brew; NO_MODEL=1 run check
assert "check without Homebrew: step 1 fails, naming brew.sh" bash -c "[ $code != 0 ] && grep -q '^@@ step 1 failed .*https://brew.sh' <<< \"\$0\"" "$out"
fresh; NO_MODEL=1 FAKE_OFFLINE=1 run check
assert "check without internet: step 1 fails" bash -c "[ $code != 0 ] && grep -q '^@@ step 1 failed .*internet' <<< \"\$0\"" "$out"
fresh; missing multipass; NO_MODEL=1 run check
assert "check without multipass: nothing is installed" step_line "@@ existing nothing"

# --- models: the endpoint's models for the Configuration, with the discovery of the OpenClaw Server package (#447) -------
fresh; realpackage; web https://llm.example.org/v1/models '{"data": [{"id": "big"}, {"id": "small"}]}'
FAKE_KEY="key secret-9" run models
assert "models of an endpoint on /v1/models: it lists them, as XRCLAW_MODEL takes them" bash -c "[ $code = 0 ] && [ \"\$(grep '^@@ model' <<< \"\$0\")\" = \"\$(printf '@@ model site/big\n@@ model site/small')\" ]" "$out"
assert "... the key is on no command line" not_called "secret-9"
assert "... and it changes nothing" bash -c "[ -z \"\$(ls -A '$h')\" ] && [ ! -e '$sys' ] && ! grep -q '^brew\|^osascript\|^multipass' '$d/calls'"
fresh; realpackage; web https://llm.example.org/models '{"data": [{"id": "only"}]}'
XRCLAW_MODEL_URL=https://llm.example.org FAKE_KEY="key secret-9" run models
assert "models of an endpoint only on /models: it lists them" bash -c "[ $code = 0 ] && grep -qx '@@ model site/only' <<< \"\$0\"" "$out"
assert "... after asking /v1/models first" before "https://llm.example.org/v1/models" "https://llm.example.org/models"
fresh; realpackage; web https://llm.example.org/v1/models '{"data": [{"id": "big"}]}'
FAKE_KEY=another run models
assert "models with a wrong key: it says the endpoint refuses the key" bash -c "[ $code != 0 ] && grep -qx '@@ models failed the endpoint refuses the API key' <<< \"\$0\" && ! grep -q '^@@ model ' <<< \"\$0\"" "$out"
fresh; realpackage; run models
assert "models of an endpoint that answers on neither: it says so" bash -c "[ $code != 0 ] && grep -q '^@@ models failed ' <<< \"\$0\"" "$out"
fresh; realpackage; FAKE_OFFLINE=1 run models
assert "models of an endpoint that does not answer: it says so" bash -c "[ $code != 0 ] && grep -qx '@@ models failed the endpoint does not answer at https://llm.example.org/v1' <<< \"\$0\"" "$out"
fresh; realpackage; XRCLAW_MODEL_URL=http://localhost:11434 run models
assert "models of an endpoint on this Mac's localhost: the VM cannot reach it" bash -c "[ $code != 0 ] && grep -q '^@@ models failed .*cannot reach' <<< \"\$0\"" "$out"
fresh; realpackage; NO_MODEL=1 run models
assert "models without an endpoint: it says so" bash -c "[ $code != 0 ] && grep -q '^@@ models failed .*no endpoint' <<< \"\$0\"" "$out"
}

part7() {
# --- Cancel and Start again (#448) -----------------------------------------------------------------------------------------
# The window's Cancel: a signal to the script, which stops at the next safe point, never in the middle of a command.
fresh; pause ssh-keygen 'echo "ssh-keygen $*" >> "$CALLS"
case "$*" in *-t*) while [ $# -gt 1 ]; do [ "$1" = -f ] && { echo PRIVATE > "$2"; echo "ssh-ed25519 XRCLAWKEY xrclaw" > "$2.pub"; }; shift; done ;; esac'
CANCEL=1 run
assert "Cancel during step 5: the command that runs ends" bash -c "[ -s '$h/.ssh/xrclaw_ed25519.pub' ]"
assert "... the script stops and reports step 5 cancelled" bash -c "[ $code != 0 ] && grep -qx '@@ step 5 cancelled' <<< \"\$0\"" "$out"
assert "... not failed" bash -c "! grep -q '^@@ step [0-9]* failed' <<< \"\$0\"" "$out"
assert "... and no later step starts" bash -c "! grep -q '^@@ step [6-9]' <<< \"\$0\"" "$out"
assert "... what is done stays: the record keeps folder and app" unfinished

# Cancel while step 9 waits for the headset: the wait ends, too (the window may close).
fresh; script install-xr-claw-headset.sh 'echo $$ > "$CASE/state/headset-pid"; : > "$CASE/state/at"; while :; do /bin/sleep 0.05; done'
XRCLAW_HEADSET=y CANCEL=1 run
assert "Cancel while step 9 waits: it reports step 9 cancelled" bash -c "[ $code != 0 ] && grep -qx '@@ step 9 cancelled' <<< \"\$0\"" "$out"
assert "... and the wait for the headset ends" bash -c "! kill -0 \$(cat '$d/state/headset-pid') 2> /dev/null"

# Start again: the same run with the same answers. Every step skips what is done and says so.
fresh; FAKE_LAUNCH_EXIT=2 run; : > "$d/calls"; run
assert "Start again after step 5 failed: it succeeds" [ $code = 0 ]
assert "... steps 3 and 4 are already done, step 5 goes on" [ "$(events)" = "3 start 3 already 4 start 4 already 5 start 5 done 6 start 6 done 7 start 7 done 8 start 8 done 9 skipped " ]
assert "... step 4 asks for no administrator password" not_called '^osascript administrator'
assert "... and stops nothing that runs" not_called '^xr-claw-autostart.sh stop\|^pkill'
assert "... Homebrew installs nothing" not_called '^brew'
assert "... the record names the version" [ "$(record 1)" = v1.2.3 ]
assert "... it says it goes on with the unfinished setup, not that it replaces it" bash -c "grep -qF 'The setup of XR Claw v1.2.3 there is unfinished: this goes on with it.' <<< \"\$0\" && ! grep -q replaces <<< \"\$0\"" "$out"
: > "$d/calls"; run
assert "once more: step 5 is already done, too" bash -c "grep -qx '@@ step 5 already done' <<< \"\$0\"" "$out"

# Step 4 is done only when every change it makes is there.
fresh; run; : > "$d/calls"; XRCLAW_LOGIN_ITEM=y run
assert "the Login Item chosen now: step 4 makes it, with the administrator dialog" bash -c "grep -qx '@@ step 4 done' <<< \"\$0\" && grep -q '^osascript administrator' '$d/calls' && [ -f '$d/launchagents/de.haw-kiel.xr-claw-tray.plist' ]" "$out"
: > "$d/calls"; XRCLAW_LOGIN_ITEM=y run
assert "... then it is already done" bash -c "grep -qx '@@ step 4 already done' <<< \"\$0\"" "$out"
fresh; run; : > "$d/calls"; FAKE_FIREWALL_ON=1 run
assert "a firewall turned on since: step 4 adds the rule" bash -c "grep -qx '@@ step 4 done' <<< \"\$0\" && grep -q '^firewall --add' '$d/calls'" "$out"
: > "$d/calls"; FAKE_FIREWALL_ON=1 run
assert "... then it is already done" bash -c "grep -qx '@@ step 4 already done' <<< \"\$0\"" "$out"
fresh; run; echo changed >> "$sys/server/XRClaw-v1.2.3.apk"; : > "$d/calls"; run
assert "a file in server/ changed: step 4 replaces server/" bash -c "grep -qx '@@ step 4 done' <<< \"\$0\" && ! grep -q changed '$sys/server/XRClaw-v1.2.3.apk'" "$out"
fresh; run; echo changed >> "$app/Contents/MacOS/xr-claw-tray"; : > "$d/calls"; run
assert "XR Claw.app changed: step 4 replaces it" bash -c "grep -qx '@@ step 4 done' <<< \"\$0\" && ! grep -q changed '$app/Contents/MacOS/xr-claw-tray'" "$out"
}

part8() {
# --- check: what is installed on this Mac, and the version comparison (#449) -------------------------------------------------
# installed <version>: the machine-wide record of an installation of that version.
installed() { mkdir -p "$sys/server"; printf '%s\n' "$1" "$sys/server" "$app" > "$sys/install"; }
# verdict: the system check's verdict line, without "@@ existing ".
verdict() { grep '^@@ existing ' <<< "$out" | cut -d' ' -f3-; }
fact() { grep -qxF -- "@@ installed $1" <<< "$out"; }
fresh; installed v1.2.2; : > "$d/state/vm"; NO_MODEL=1 run check
assert "check with an older installation: verdict older, with its version" [ "$code $(verdict)" = "0 older v1.2.2" ]
assert "... step 1 is done" step_line "@@ step 1 done"
assert "... with its folder" fact "folder $sys"
assert "... its OpenClaw Server, the VM openclaw" fact "vm Running"
assert "... and autostart off" fact "autostart off"
assert "... it changes nothing" bash -c "! grep -q '^brew\|^osascript\|^multipass \(launch\|stop\|start\|snapshot\|restore\|delete\)' '$d/calls'"
# The answers of the installation, for the Configuration: from its record (#445), without the API key.
printf '%s\n' "XRCLAW_MODEL_URL=https://llm.example.org/v1" "XRCLAW_MODEL=site/m" >> "$sys/install"
echo Stopped > "$d/state/vm-state"; : > "$d/calls"; NO_MODEL=1 run check
assert "... with the answers of its record, for the Configuration, also while the VM is stopped" bash -c "grep -qx '@@ answer XRCLAW_MODEL_URL https://llm.example.org/v1' <<< \"\$0\" && grep -qx '@@ answer XRCLAW_MODEL site/m' <<< \"\$0\"" "$out"
assert "... the check starts nothing" not_called '^multipass start'
# An installation from before the record had them: read in the VM, from the config of its OpenClaw Server, while it runs.
fresh; installed v1.2.2; : > "$d/state/vm"
printf '%s\n' "XRCLAW_MODEL_URL=https://llm.example.org/v1" "XRCLAW_MODEL_API_KEY=key secret-9" "XRCLAW_MODEL=site/m" > "$d/state/installed-model"
NO_MODEL=1 run check
assert "... or, without them in the record, from its OpenClaw Server" bash -c "grep -qx '@@ answer XRCLAW_MODEL_URL https://llm.example.org/v1' <<< \"\$0\" && grep -qx '@@ answer XRCLAW_MODEL site/m' <<< \"\$0\"" "$out"
assert "... never with the API key, on no line and no command line" bash -c "! grep -q 'secret-9\|XRCLAW_MODEL_API_KEY' <<< \"\$0\" && ! grep -q secret-9 '$d/calls'" "$out"
fresh; installed v1.2.3; mkdir -p "$d/launchagents"; : > "$d/launchagents/de.haw-kiel.xr-claw-tray.plist"; NO_MODEL=1 run check
assert "check with the same version: verdict same" [ "$code $(verdict)" = "0 same v1.2.3" ]
assert "... autostart on" fact "autostart on"
assert "... and no VM" fact "vm none"
fresh; installed "installing v1.2.3"; NO_MODEL=1 run check
assert "check with an unfinished setup of the same version: verdict same" [ "$(verdict)" = "same v1.2.3" ]
fresh; installed v1.3.0; NO_MODEL=1 run check
assert "check with a newer installation: verdict newer" [ "$(verdict)" = "newer v1.3.0" ]
assert "... step 1 fails: going back is not offered" bash -c "[ $code != 0 ] && grep -q '^@@ step 1 failed .*v1.3.0' <<< \"\$0\"" "$out"
assert "... with the machine-wide uninstaller for a broken installation" fact "uninstaller sudo \"$sys/server/uninstall-xr-claw-server.sh\""
fresh; mkdir -p "$h/.xrclaw"; printf '%s\n' v0.5.2 "$h/My XRClaw" "$app" > "$h/.xrclaw/install"; NO_MODEL=1 run check
assert "check with a 0.5.x installation for this account: verdict legacy" [ "$(verdict)" = "legacy v0.5.2" ]
assert "... step 1 fails, naming it" bash -c "[ $code != 0 ] && grep -q '^@@ step 1 failed .*0.5.2' <<< \"\$0\"" "$out"
assert "... with its own uninstaller, from its record" fact "uninstaller \"$h/My XRClaw/uninstall-xr-claw-server.sh\""
fresh; : > "$d/state/vm"; NO_MODEL=1 run check
assert "check with only a VM openclaw: verdict vm" [ "$code $(verdict)" = "0 vm" ]
assert "... with the VM's system and state" bash -c "grep -qx '@@ installed vm Running' <<< \"\$0\" && grep -qx '@@ installed release Ubuntu 24.04 LTS' <<< \"\$0\"" "$out"
assert "... and no OpenClaw in it" fact "openclaw none"
assert "... the VM is left as it is" not_called '^multipass \(stop\|start\|snapshot\|delete\|launch\)'
fresh; : > "$d/state/vm"; mkdir -p "$d/vm/.npm-global/bin"; printf '#!/bin/sh\necho OpenClaw 2026.10.10\n' > "$d/vm/.npm-global/bin/openclaw"; chmod +x "$d/vm/.npm-global/bin/openclaw"
NO_MODEL=1 run check
assert "check with a VM with OpenClaw in it: it says so" fact "openclaw OpenClaw 2026.10.10"
fresh; : > "$d/state/vm"; echo Stopped > "$d/state/vm-state"; NO_MODEL=1 run check
assert "check with a stopped VM: verdict vm, and the VM stays stopped" bash -c "[ \"\$1\" = vm ] && grep -qx '@@ installed vm Stopped' <<< \"\$0\" && grep -qx '@@ installed openclaw unknown' <<< \"\$0\" && ! grep -q '^multipass start' '$d/calls'" "$out" "$(verdict)"

# The version comparison: <installed> <this installer> <verdict>. A pre-release comes before its release, .dev (git tags such as
# v0.6.dev) before every other pre-release of that version, a build N commits after a tag (-N-gHASH) after the tag, and -dirty
# does not count.
while read -r was this want; do
    fresh; installed "$was"; echo "$this" > "$payload/VERSION"; NO_MODEL=1 run check
    assert "version $was installed, $this in the installer: $want" [ "$(verdict)" = "$want $was" ]
done << 'VERSIONS'
v1.2.2 v1.2.3 older
v1.2.3 v1.2.3 same
v1.10.0 v1.9.0 newer
v0.6.0-beta.2 v0.6.0 older
v0.6.0 v0.6.0-beta.2 newer
v0.6.0-beta.2 v0.6.0-rc1 older
v0.6.0-rc2 v0.6.0-rc10 older
v0.1.0-alpha v0.1.0 older
v0.5.2 v0.6.dev older
v0.6.dev v0.6.0-alpha older
v0.6.dev-12-g1a2b3c4 v0.6.dev newer
v0.6.0-rc1 v0.6.0-rc1-3-g3fe1b26 older
v0.6.0-rc1-3-g3fe1b26 v0.6.0-rc1 newer
v0.6.0-rc1-3-g3fe1b26 v0.6.0 older
v0.6.0-rc1-3-g3fe1b26-dirty v0.6.0-rc1-3-g3fe1b26 same
v0.6.0 v0.6.0-dirty same
VERSIONS
}

part9() {
# --- install with an action: Update, Re-install and Use this VM keep the VM, after a snapshot (#449) -------------------------
titles() { grep '^@@ step [0-9]* start ' <<< "$out" | cut -d' ' -f3,5- | tr '\n' ','; }
parts5() { grep '^@@ step 5 part ' <<< "$out" | cut -d' ' -f5- | tr '\n' ','; }
upgrade
echo tok > "$sys/config/OpenClawToken.txt"
echo '{"Anna":[]}' > "$sys/data/voiceprints.json"
echo "Momo remembers" > "$d/vm/MEMORY.md"
XRCLAW_ACTION=update run
assert "Update: it succeeds, with the new version recorded" [ "$code $(record 1)" = "0 v1.3.0" ]
assert "... steps 4 to 6 as an update" [ "$(titles)" = "3 Install prerequisites,4 Update XR Claw,5 Snapshot the OpenClaw VM,6 Update OpenClaw in the VM,7 Download speech models,8 Start the XR Claw Server," ]
assert "... step 4 runs, with the administrator dialog" bash -c "grep -qx '@@ step 4 done' <<< \"\$0\" && grep -q '^osascript administrator' '$d/calls'" "$out"
assert "... step 5: stop, snapshot, start, SSH" [ "$(parts5)" = "Stop the VM,Take a snapshot (replaces the previous one),Start the VM,SSH access from this account," ]
assert "... the snapshot is taken of the stopped VM" before '^multipass stop openclaw' '^multipass snapshot --name before-update openclaw'
assert "... then the VM starts again" before '^multipass snapshot' '^multipass start openclaw'
assert "... the VM is kept: not launched, Momo's memory there" bash -c "! grep -q '^multipass launch' '$d/calls' && [ \"\$(cat '$d/vm/MEMORY.md')\" = 'Momo remembers' ]"
assert "... OpenClaw is updated in place by the package's install.sh" called '^install.sh of v1.3.0'
assert "... configuration and voiceprints are kept" bash -c "[ \"\$(cat '$sys/config/OpenClawToken.txt')\" = tok ] && [ \"\$(cat '$sys/data/voiceprints.json')\" = '{\"Anna\":[]}' ]"
assert "... nothing is restored" [ ! -e "$d/state/restored" ]
: > "$d/calls"; XRCLAW_ACTION=re-install run
assert "Re-install then: it succeeds" [ $code = 0 ]
assert "... the previous snapshot goes, a new one is taken (only the latest is kept)" before '^multipass delete --purge openclaw.before-update' '^multipass snapshot --name before-update openclaw'
assert "... step 4 is named an update, too" step_line "@@ step 4 start Update XR Claw"
assert "... step 4 is already done, as nothing changed since the Update" step_line "@@ step 4 already done"
assert "... so step 5 stops the autostart job before it stops the VM, which the job would start again (#445)" before '^xr-claw-autostart.sh stop' '^multipass stop openclaw'

# A failed update of OpenClaw: the VM goes back to its snapshot, and step 6 fails saying so.
upgrade; echo "Momo remembers" > "$d/vm/MEMORY.md"
FAKE_INSTALL_EXIT=1 XRCLAW_ACTION=update run
assert "Update whose OpenClaw update fails: it stops" [ $code != 0 ]
assert "... the VM is restored from the snapshot of step 5" before '^install.sh of v1.3.0' '^multipass restore --destructive openclaw.before-update'
assert "... what the update changed in the VM is gone" bash -c "[ ! -e '$d/vm/half-updated' ] && [ \"\$(cat '$d/vm/MEMORY.md')\" = 'Momo remembers' ]"
assert "... the VM runs again" bash -c "[ \"\$(cat '$d/state/vm-state')\" = Running ]"
assert "... step 6 fails with that reason" step_line "@@ step 6 failed OpenClaw’s update did not finish. The VM went back to its snapshot from step 5, so OpenClaw and Momo’s memory are as before."
assert "... and no later step runs" bash -c "! grep -q '^@@ step [7-9]' <<< \"\$0\"" "$out"
upgrade; stub multipass "case \$1 in restore) echo \"multipass \$*\" >> \"\$CALLS\"; exit 1 ;; esac
$(cat "$d/bin/multipass")"
FAKE_INSTALL_EXIT=1 XRCLAW_ACTION=update run
assert "a snapshot that cannot be restored: step 6 fails, saying so" bash -c "[ $code != 0 ] && grep -q '^@@ step 6 failed OpenClaw’s update did not finish, and the VM did not go back to its snapshot' <<< \"\$0\"" "$out"

# Use this VM: a VM openclaw without an installation is kept as well.
fresh; : > "$d/state/vm"; echo "Momo remembers" > "$d/vm/MEMORY.md"; XRCLAW_ACTION=use-vm run
assert "Use this VM: it succeeds" [ "$code $(record 1)" = "0 v1.2.3" ]
assert "... XR Claw is installed, the VM snapshot taken and OpenClaw updated in it" [ "$(titles)" = "3 Install prerequisites,4 Install XR Claw,5 Snapshot the OpenClaw VM,6 Update OpenClaw in the VM,7 Download speech models,8 Start the XR Claw Server," ]
assert "... the VM is kept" bash -c "! grep -q '^multipass launch' '$d/calls' && [ -e '$d/state/snapshot' ] && [ \"\$(cat '$d/vm/MEMORY.md')\" = 'Momo remembers' ]"
fresh; : > "$d/state/vm"; echo Stopped > "$d/state/vm-state"; XRCLAW_ACTION=use-vm run
assert "Use this VM that is stopped: it is started after the snapshot" bash -c "[ $code = 0 ] && [ \"\$(cat '$d/state/vm-state')\" = Running ]"

# Update without a VM (it was deleted since): the VM is created, as on a first install.
upgrade; rm -f "$d/state/vm"; XRCLAW_ACTION=update run
assert "Update without a VM: it creates the VM" bash -c "[ $code = 0 ] && grep -qx '@@ step 5 start Create OpenClaw VM' <<< \"\$0\" && grep -q '^multipass launch' '$d/calls'" "$out"
assert "... and installs OpenClaw in it" step_line "@@ step 6 start Install OpenClaw in the VM"

fresh; XRCLAW_ACTION=downgrade run
assert "an unknown action: it stops and changes nothing" bash -c "[ $code != 0 ] && grep -q 'XRCLAW_ACTION' <<< \"\$0\" && [ -z \"\$(ls -A '$h')\" ] && [ ! -e '$sys' ]" "$out"
fresh; run
assert "no action: a first install, as before" bash -c "[ $code = 0 ] && grep -qx '@@ step 5 start Create OpenClaw VM' <<< \"\$0\" && ! grep -q '^multipass snapshot' '$d/calls'" "$out"
}

part10() {
# --- the answers of an installation (#445): in its record, without the key; models with the installed key ----------------------
answers() { sed -n '4,$p' "$sys/install"; }
fresh; run
assert "an install records the endpoint and the model, not the key" [ "$(answers)" = "$(printf '%s\n' XRCLAW_MODEL_URL=https://llm.example.org/v1 XRCLAW_MODEL=site/m)" ]
assert "... the record's first lines stay as they were" [ "$(record 1) $(record 2)" = "v1.2.3 $sys/server" ]
XRCLAW_MODEL_URL=https://other.example.org/v1 XRCLAW_ACTION=re-install FAKE_INSTALL_EXIT=1 run
assert "a Re-install whose OpenClaw update fails keeps the answers that work" [ "$(answers)" = "$(printf '%s\n' XRCLAW_MODEL_URL=https://llm.example.org/v1 XRCLAW_MODEL=site/m)" ]
XRCLAW_MODEL_URL=https://other.example.org/v1 XRCLAW_MODEL=site/n XRCLAW_MODEL_API_KEY= XRCLAW_ACTION=re-install run
assert "a Re-install with other answers records them" [ "$(answers)" = "$(printf '%s\n' XRCLAW_MODEL_URL=https://other.example.org/v1 XRCLAW_MODEL=site/n)" ]
assert "... without a key it gives the package none: the package keeps the installed one" [ "$(cat "$d/state/model-given")" = "url=https://other.example.org/v1 key= model=site/n" ]
NO_MODEL=1 run
assert "a run without answers keeps those recorded" [ "$(answers)" = "$(printf '%s\n' XRCLAW_MODEL_URL=https://other.example.org/v1 XRCLAW_MODEL=site/n)" ]

# models without a key, for the endpoint of the installation: with the installed key, read in the VM; it goes on no line.
fresh; run; realpackage; web https://llm.example.org/v1/models '{"data": [{"id": "big"}, {"id": "m"}]}'
printf '%s\n' "XRCLAW_MODEL_URL=https://llm.example.org/v1" "XRCLAW_MODEL_API_KEY=key secret-9" "XRCLAW_MODEL=site/m" > "$d/state/installed-model"
stub multipass "case \$1 in exec) [ \"\$4\" != bash ] || { cat > /dev/null; cat \"\$STATE/installed-model\"; exit; } ;; esac
$(cat "$d/bin/multipass")"
: > "$d/calls"; FAKE_KEY="key secret-9" XRCLAW_MODEL_API_KEY= run models
assert "models of the installed endpoint without a key: with the installed key" bash -c "[ $code = 0 ] && [ \"\$(grep '^@@ model' <<< \"\$0\")\" = \"\$(printf '@@ model site/big\n@@ model site/m')\" ]" "$out"
assert "... which goes on no line and no command line" bash -c "! grep -q secret-9 <<< \"\$0\" && ! grep -q secret-9 '$d/calls'" "$out"
FAKE_KEY="key secret-9" XRCLAW_MODEL_URL=https://other.example.org/v1 XRCLAW_MODEL_API_KEY= run models
assert "models of another endpoint without a key: not with the installed key" bash -c "[ $code != 0 ] && grep -q '^@@ models failed' <<< \"\$0\"" "$out"
# An installation from before the answers were recorded (v0.6.0-rc1): its endpoint is read in the VM too.
sed -i '' '4,$d' "$sys/install"
FAKE_KEY="key secret-9" XRCLAW_MODEL_URL=https://llm.example.org/v1/ XRCLAW_MODEL_API_KEY= run models
assert "models of the installed endpoint, not in the record: with the installed key" bash -c "[ $code = 0 ] && [ \"\$(grep '^@@ model' <<< \"\$0\")\" = \"\$(printf '@@ model site/big\n@@ model site/m')\" ]" "$out"
printf '%s\n' XRCLAW_MODEL_URL=https://llm.example.org/v1 XRCLAW_MODEL=site/m >> "$sys/install"
echo Stopped > "$d/state/vm-state"; : > "$d/calls"
FAKE_KEY="key secret-9" XRCLAW_MODEL_API_KEY= run models
assert "models of the installed endpoint while the VM is stopped: the installation's model, as the key cannot be read" bash -c "[ $code = 0 ] && [ \"\$(grep '^@@ model' <<< \"\$0\")\" = '@@ model site/m' ]" "$out"
assert "... the VM stays stopped" not_called '^multipass start'
}

# The parts do not depend on each other (each starts with fresh): they run side by side, as most of their time goes to waiting for macOS
# to check the first run of each new script (#431). Their output is joined in order.
for p in part1 part2 part3 part4 part5 part6 part7 part8 part9 part10; do ( "$p" ) > "$scratch/$p.out" 2>&1 & done
wait
for p in part1 part2 part3 part4 part5 part6 part7 part8 part9 part10; do cat "$scratch/$p.out"; done
pass=$(cat "$scratch"/part*.out | grep -c "^ok") fail=$(cat "$scratch"/part*.out | grep -c "^FAIL")
echo "$pass passed, $fail failed"
[ $fail = 0 ]
