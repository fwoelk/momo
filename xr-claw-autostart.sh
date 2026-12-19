#!/usr/bin/env bash
# Installs the XR Claw Server as a macOS LaunchAgent (#392) that launchd keeps running (KeepAlive) while it is loaded. The job has
# no RunAtLoad (ADR 0031, #397): nothing starts at login by itself; the Login Item of XR Claw.app (XR Claw Tray) runs `start`.
# Run enable once more after the update to drop RunAtLoad from an installed job.
#
#   ./xr-claw-autostart.sh enable [--keep] [--cable|--wifi] [--voiceprints <path>]   # switch it on and start now
#   ./xr-claw-autostart.sh plist [--keep] [--cable|--wifi] [--voiceprints <path>]    # print the plist that enable would write
#   ./xr-claw-autostart.sh disable                                   # stop it and remove the LaunchAgent
#   ./xr-claw-autostart.sh start | stop                              # stop lasts until the next start
#   ./xr-claw-autostart.sh status
#
# Wi-Fi mode is the default, --cable listens on loopback only. In Wi-Fi mode enable lets Caddy (the HTTPS reverse proxy, ADR 0032) through the macOS
# firewall (as root, see below), since nobody answers its question about a background program. --keep takes cable mode and the voiceprints file
# from the job that is installed, as the XR Claw Installer does on a re-run; --cable or --wifi after it sets the mode (the XR Claw
# Tray's mode switch, #456). enable asks for root (the firewall rules, a machine-wide plist) once, before it changes anything: with sudo,
# or with XRCLAW_ADMIN_DIALOG=1 in one macOS administrator dialog, which needs no terminal. The start script supervises the services and the OpenClaw
# Server (#393) and honours the held markers ~/.xrclaw/held/gateway and ~/.xrclaw/held/vm (see its header); launchd restarts the
# start script itself. The LaunchAgent runs this folder: run enable again after moving or upgrading it, or (in a checkout) after
# changing the OpenClaw Server's SSH target; a machine-wide install's job reads it from config/OpenClawSsh.txt.
# In a machine-wide install the plist must be root's (#416): the installer's administrator dialog gives it to root (#445), and enable
# asks for sudo only when the plist it writes differs from that one.
set -uo pipefail
shopt -u patsub_replacement 2> /dev/null   # bash 5.2 would read the & in xml() as the match

dir=$(cd "$(dirname "$0")" && pwd -P)
root=$dir
# The installer prints the plist of the folder it installs into, before that folder is there (#445).
[ "${1:-}" != plist ] || root=${XRCLAW_APP_ROOT:-$dir}
if [ -f "$dir/tools/xrclaw-paths.sh" ]; then
    XRCLAW_APP_ROOT="$root" . "$dir/tools/xrclaw-paths.sh"
fi
server=${XRCLAW_SERVER_DIR:-$dir}
label=de.haw-kiel.xrclaw-server
job=gui/$(id -u)/$label
if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    plist="$XRCLAW_SERVER_DIR/$label.plist"
    # System Settings names an unsigned job after the file it starts, so the job starts this one, which runs its arguments.
    launcher="$XRCLAW_SERVER_DIR/XR Claw"
    log="$XRCLAW_LOG_FILE"
else
    plist=$HOME/Library/LaunchAgents/$label.plist
    # System Settings names an unsigned job after the file it starts, so the job starts this one, which runs its arguments.
    launcher="$HOME/Library/Application Support/de.haw-kiel.xr-claw/XR Claw"
    log=$HOME/Library/Logs/xrclaw-server.log
fi
socket=${TMPDIR:-/tmp}/xrclaw-openclaw-tunnel.sock   # as in start-xr-claw-services.sh

die() { echo "xr-claw-autostart.sh: $*" >&2; exit 1; }
usage() { echo "usage: $0 enable|plist [--keep] [--cable|--wifi] [--voiceprints <path>] | disable | start | stop | status" >&2; exit 2; }
loaded() { launchctl print "$job" > /dev/null 2>&1; }
# The tunnel's control socket answers.
tunnel_up() { ssh -S "$socket" -O check "$OPENCLAW_SSH" 2> /dev/null; }
# macOS keeps background programs out of these folders.
blocked() { case "$1" in "$HOME/Downloads/"* | "$HOME/Desktop/"* | "$HOME/Documents/"*) true ;; *) false ;; esac; }
firewall=${XRCLAW_FIREWALL:-/usr/libexec/ApplicationFirewall/socketfilterfw}
# The file that runs as <program> (macOS decides firewall rules by the resolved binary path).
program_file() {
    realpath "$1" 2> /dev/null || return 0
}
# The programs that listen on non-loopback in Wi-Fi mode and have no rule that allows them, one per line; none while the firewall is off.
# In Wi-Fi mode all four backends stay on loopback and only Caddy listens on the network (ADR 0032). macOS decides by the program file,
# so a Homebrew upgrade of caddy needs a new rule. --getappblocked calls a program without a rule permitted, so the list of rules is read.
firewall_missing() {
    local allowed program
    "$firewall" --getglobalstate 2> /dev/null | grep -q enabled || return 0
    allowed=$("$firewall" --listapps 2> /dev/null | awk '/^[0-9]+ *: / { sub(/^[0-9]+ *: */, ""); sub(/ *$/, ""); p = $0; next }
        /Allow incoming/ && p != "" { print p; p = "" }')
    program=$(command -v caddy 2> /dev/null) || return 0
    program=$(program_file "$program")
    [ -n "$program" ] || return 0
    grep -qxF -- "$program" <<< "$allowed" || printf '%s\n' "$program"
}
# as_admin <command>...: runs each command (words quoted as printf %q quotes them) as root, in order, until one fails: with sudo, or
# with XRCLAW_ADMIN_DIALOG=1 all in one macOS administrator dialog (#456).
as_admin() {
    local command script
    if [ -n "${XRCLAW_ADMIN_DIALOG:-}" ]; then
        script=$(printf '%s && ' "$@")
        script=${script% && }
        script=${script//\\/\\\\}
        osascript -e "do shell script \"${script//\"/\\\"}\" with administrator privileges" > /dev/null
    else
        for command in "$@"; do eval "sudo $command" || return 1; done
    fi
}
xml() { local s=${1//&/&amp;}; s=${s//</&lt;}; printf '%s' "${s//>/&gt;}"; }
# job_voiceprints: the voiceprints file of the installed job, unescaped; empty when it has none.
job_voiceprints() {
    awk 'found { print; exit } $0 == "<string>--voiceprints</string>" { found = 1 }' "$plist" |
        sed 's/^<string>//; s/<\/string>$//; s/&lt;/</g; s/&gt;/>/g; s/&amp;/\&/g'
}

stop() {
    local i target
    if [ -n "${SUDO_UID:-}" ] && [ "$SUDO_UID" != "$(id -u)" ]; then
        target="gui/$SUDO_UID/$label"
        if launchctl print "$target" > /dev/null 2>&1; then
            launchctl bootout "$target" 2> /dev/null || true
            for i in $(seq 100); do launchctl print "$target" > /dev/null 2>&1 || break; sleep 0.3; done
        fi
    fi
    loaded || return 0
    launchctl bootout "$job" 2> /dev/null
    # bootout returns before the job is gone, and a bootstrap right after it fails.
    for i in $(seq 100); do loaded || return 0; sleep 0.3; done
    die "launchd did not stop $label."
}

start() {
    [ -f "$plist" ] || die "autostart is off: ./xr-claw-autostart.sh enable"
    if ! loaded; then
        if [ "${XRCLAW_INSTALLED:-0}" = 1 ] && [ -x "$dir/tools/xrclaw-account-bootstrap.sh" ]; then
            "$dir/tools/xrclaw-account-bootstrap.sh" || exit 1
        fi
        source "$dir/tools/openclaw-server-ssh.sh"
        ! tunnel_up || die "the XR Claw Server is running: stop it with Ctrl+C first."
    fi
    loaded || launchctl bootstrap "gui/$(id -u)" "$plist" || die "launchd did not load $plist."
}

# flags [--keep] [--cable] [--voiceprints <path>]: sets wifi and voiceprints, as enable and plist take them.
flags() {
    wifi=1 voiceprints=
    while [ $# -gt 0 ]; do
        case "$1" in
            --cable) wifi= ;;
            --wifi) wifi=1 ;;
            --keep) if [ -f "$plist" ]; then
                    grep -qx '<string>--wifi</string>' "$plist" || wifi=
                    voiceprints=$(job_voiceprints)
                fi ;;
            --voiceprints) [ $# -ge 2 ] && [ -n "$2" ] && [ "${2#-}" = "$2" ] || usage; voiceprints=$2; shift ;;
            *) usage ;;
        esac
        shift
    done
    [ -z "$voiceprints" ] || [ "${voiceprints#/}" != "$voiceprints" ] || voiceprints=$PWD/$voiceprints
}

# plist_text: the plist of the job for $wifi and $voiceprints. In a machine-wide install it depends on nothing but them and this Mac's
# layout (no SSH target, #445), so the installer can write it before the VM is there.
plist_text() {
    local args a plist_path=$PATH
    args=("$launcher" "$server/xr-claw-autostart.sh" run)
    [ -z "$wifi" ] || args+=(--wifi)
    [ -z "$voiceprints" ] || args+=(--voiceprints "$voiceprints")
    if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
        plist_path=$(printf '%s' "$PATH" | awk -v RS=: -v ORS=: -v h="$HOME" '$0 != "" && $0 != h && index($0, h "/") != 1' | sed 's/:$//')
        [ -n "$plist_path" ] || plist_path=/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin
    else
        source "$dir/tools/openclaw-server-ssh.sh"
    fi
    echo '<?xml version="1.0" encoding="UTF-8"?>'
    echo '<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">'
    echo '<plist version="1.0"><dict>'
    echo "<key>Label</key><string>$label</string>"
    echo '<key>ProgramArguments</key><array>'
    for a in "${args[@]}"; do echo "<string>$(xml "$a")</string>"; done
    echo '</array>'
    echo '<key>EnvironmentVariables</key><dict>'
    # launchd's PATH has neither Homebrew nor uv.
    echo "<key>PATH</key><string>$(xml "$plist_path")</string>"
    if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
        echo "<key>XRCLAW_SYSTEM_DIR</key><string>$(xml "$XRCLAW_SYSTEM_DIR")</string>"
        echo "<key>HF_HOME</key><string>$(xml "$XRCLAW_SYSTEM_DIR/cache/huggingface")</string>"
        echo "<key>XRCLAW_ECAPA_CACHE</key><string>$(xml "$XRCLAW_SYSTEM_DIR/cache/xrclaw-ecapa")</string>"
        echo "<key>UV_CACHE_DIR</key><string>$(xml "$XRCLAW_SYSTEM_DIR/cache/uv/cache")</string>"
        echo "<key>UV_PYTHON_INSTALL_DIR</key><string>$(xml "$XRCLAW_SYSTEM_DIR/cache/uv/python")</string>"
        echo "<key>XRCLAW_TLS_DIR</key><string>$(xml "$XRCLAW_SYSTEM_DIR/data/tls")</string>"
        [ -z "${XRCLAW_HTTPS_PORT:-}" ] || echo "<key>XRCLAW_HTTPS_PORT</key><string>$(xml "$XRCLAW_HTTPS_PORT")</string>"
    else
        echo "<key>OPENCLAW_SSH</key><string>$(xml "$OPENCLAW_SSH")</string>"
        for a in HF_HOME HF_HUB_CACHE XRCLAW_HTTPS_PORT XRCLAW_TLS_DIR; do
            [ -z "${!a:-}" ] || echo "<key>$a</key><string>$(xml "${!a}")</string>"
        done
    fi
    echo '<key>XRCLAW_AUTOSTART</key><string>1</string>'
    echo '<key>PYTHONUNBUFFERED</key><string>1</string>'
    echo '</dict>'
    echo '<key>KeepAlive</key><true/>'
    echo '<key>AssociatedBundleIdentifiers</key><string>de.haw-kiel.xr-claw</string>'   # one entry, XR Claw.app, under Allow in the Background
    echo '<key>ThrottleInterval</key><integer>30</integer>'
    echo "<key>StandardOutPath</key><string>$(xml "$log")</string>"
    echo "<key>StandardErrorPath</key><string>$(xml "$log")</string>"
    echo '</dict></plist>'
}

enable() {
    local wifi voiceprints tool
    flags "$@"
    ! blocked "$dir/" || die "macOS blocks background programs from Downloads, Desktop and Documents. Move this folder elsewhere and run enable there."
    if [ -n "$voiceprints" ]; then
        ! blocked "$voiceprints" || die "macOS blocks background programs from Downloads, Desktop and Documents: keep the voiceprints file elsewhere."
    fi
    for tool in uv whisper-server; do command -v "$tool" > /dev/null || die "$tool not found: run install-xr-claw-server.sh."; done
    if [ -n "$wifi" ]; then
        command -v caddy > /dev/null || die "caddy not found: run install-xr-claw-server.sh."
        [ -s "${XRCLAW_CONFIG_DIR:-$dir/UserSettings}/OpenClawToken.txt" ] ||
            die "Wi-Fi mode needs the OpenClaw Server token in ${XRCLAW_CONFIG_DIR:-$dir/UserSettings}/OpenClawToken.txt (or use --cable)."
    fi
    source "$dir/tools/openclaw-server-ssh.sh"
    if ! loaded && tunnel_up; then die "the XR Claw Server is running: stop it with Ctrl+C first."; fi
    # Without the agent: after a reboot it is empty, and only the key file and the keychain are left.
    env -u SSH_AUTH_SOCK ssh -o BatchMode=yes -o UseKeychain=yes -o ConnectTimeout=10 "$OPENCLAW_SSH" true ||
        die "SSH login to $OPENCLAW_SSH needs a prompt or fails. Run ./start-xr-claw-services.sh once by hand, or ssh-add --apple-use-keychain <key>, then enable again."

    # What needs root, asked for at once before anything changes: a Cancel leaves the job running as it was.
    local admin=() missing= program
    [ -z "$wifi" ] || missing=$(firewall_missing)
    if [ -n "$missing" ]; then
        echo "The macOS firewall has no rule for these programs. Without one, the headset cannot reach a server that runs in the background:"
        echo "$missing"
        while IFS= read -r program; do
            admin+=("$(printf '%q ' "$firewall" --add "$program")" "$(printf '%q ' "$firewall" --unblockapp "$program")")
        done <<< "$missing"
    fi
    mkdir -p "$(dirname "$plist")" "$(dirname "$log")" "$(dirname "$launcher")"
    plist_text > "$plist.new" || die "could not write $plist."
    if [ "${XRCLAW_INSTALLED:-0}" = 1 ] && [ "$(stat -f %u "$plist" 2> /dev/null)" = 0 ] && cmp -s "$plist.new" "$plist"; then
        # The installer's administrator dialog gave this very plist to root (#445): nothing to change, no password.
        rm -f "$plist.new"
    elif [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
        # Written beside it and moved: a plist of root's from an earlier enable cannot be written over. launchd loads a LaunchAgent
        # only from a plist of root's or of the account's own, so every macOS account needs it to be root's; the admin ACL it
        # inherited from server/ would let others write it (#416).
        admin+=("$(printf '%q ' mv -f "$plist.new" "$plist")" "$(printf '%q ' chmod 644 "$plist")" "$(printf '%q ' chmod -N "$plist")"
            "$(printf '%q ' chown root:wheel "$plist")")
    fi
    if [ ${#admin[@]} -gt 0 ] && ! as_admin "${admin[@]}"; then
        rm -f "$plist.new"
        [ -z "$missing" ] || die "could not add the firewall rules. Allow the programs in System Settings > Network > Firewall > Options, or use --cable."
        die "could not give $plist to root."
    fi

    stop
    printf '#!/bin/sh\nexec "$@"\n' > "$launcher" && chmod +x "$launcher" || die "could not write $launcher."
    # Its Finder icon is the one System Settings shows; the job runs without it.
    osascript -l JavaScript -e 'ObjC.import("AppKit"); function run(a) { var i = $.NSImage.alloc.initWithContentsOfFile(a[0]); if (i.isNil() || !$.NSWorkspace.sharedWorkspace.setIconForFileOptions(i, a[1], 0)) throw new Error("no icon") }' \
        "$dir/tray/app-icon.png" "$launcher" > /dev/null || echo "Could not set the icon of $launcher."
    if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
        chgrp staff "$launcher" 2> /dev/null || true
        # The launcher is another administrator's after their install, and the installer set its mode (#416).
        chmod 755 "$launcher" 2> /dev/null || true
    fi
    [ ! -e "$plist.new" ] || mv -f "$plist.new" "$plist" || die "could not write $plist."
    start
    echo "Autostart is on. Log: $log"
    if [ -n "$wifi" ]; then
        echo "*** Wi-Fi mode: Caddy serves the XR Claw Server over HTTPS (port ${XRCLAW_HTTPS_PORT:-18443}) on every network this Mac joins, protected by the OpenClaw Server token (--cable avoids this)."
    fi
}

# The log is opened for appending and would grow without end.
cap_log() { [ "$(wc -c 2> /dev/null < "$log" || echo 0)" -lt 10000000 ] || : > "$log"; }

# What launchd runs.
run() {
    local pid
    cap_log
    source "$dir/tools/openclaw-server-ssh.sh"
    # A start by hand is refused while this job is loaded, so a tunnel here is a leftover of a killed run, which would stop this one.
    ssh -S "$socket" -O exit "$OPENCLAW_SSH" 2> /dev/null
    "$dir/start-xr-claw-services.sh" "$@" &
    pid=$!
    trap 'kill $pid 2> /dev/null; wait $pid; exit 0' TERM INT
    while kill -0 $pid 2> /dev/null; do
        sleep "${XRCLAW_LOG_CHECK_SECONDS:-60}" &
        wait $!
        cap_log
    done
    wait $pid
}

status() {
    local name port program https_port
    if [ ! -f "$plist" ]; then echo "Autostart is off."; return 0; fi
    if launchctl print "$job" 2> /dev/null | grep -q 'state = running'; then echo "Autostart is on and running."
    elif loaded; then echo "Autostart is on, but the server is not running: it is retried every 30 s (see the log)."
    else echo "Autostart is on, stopped until the next start."; fi
    if grep -q '<string>--wifi</string>' "$plist"; then
        echo "Mode: Wi-Fi"
        firewall_missing | while IFS= read -r program; do echo "  Firewall: no rule allows $program; run enable again."; done
        https_port=$(awk -F'[<>]' '/<key>XRCLAW_HTTPS_PORT<\/key>/ { print $7; exit }' "$plist")
        https_port=${https_port:-${XRCLAW_HTTPS_PORT:-18443}}
        if curl -sk -o /dev/null -m 2 "https://127.0.0.1:$https_port"; then echo "  Caddy HTTPS ($https_port): answers"
        else echo "  Caddy HTTPS ($https_port): no answer"; fi
    else echo "Mode: cable"; fi
    for name in "OpenClaw tunnel:18789" "whisper-server:8080" "voice analysis server:8090" "TTS server:8100"; do
        port=${name##*:}
        if curl -s -o /dev/null -m 2 "http://127.0.0.1:$port"; then echo "  ${name%:*} ($port): answers"
        else echo "  ${name%:*} ($port): no answer"; fi
    done
    echo "Log: $log"
}

[ $# -gt 0 ] || usage
command=$1; shift
case "$command" in
    enable) enable "$@" ;;
    plist) flags "$@"; plist_text ;;
    disable) [ $# = 0 ] || usage; stop
        if [ "${XRCLAW_INSTALLED:-0}" = 1 ] && { [ ! -w "$(dirname "$plist")" ] || { [ -e "$plist" ] && [ ! -w "$plist" ]; } || { [ -e "$launcher" ] && [ ! -w "$launcher" ]; }; }; then
            sudo rm -f "$plist" "$launcher"
        else
            rm -f "$plist" "$launcher"
        fi
        echo "Autostart is off." ;;
    start) [ $# = 0 ] || usage; start ;;
    stop) [ $# = 0 ] || usage; stop ;;
    status) [ $# = 0 ] || usage; status ;;
    run) run "$@" ;;
    *) usage ;;
esac
