#!/usr/bin/env bash
# Starts the XR Claw Server at login with a macOS LaunchAgent (#392), which launchd restarts until it runs.
#
#   ./xr-claw-autostart.sh enable [--cable] [--voiceprints <path>]   # switch it on and start now
#   ./xr-claw-autostart.sh disable                                   # stop it and remove the LaunchAgent
#   ./xr-claw-autostart.sh start | stop                              # stop lasts until the next login or start
#   ./xr-claw-autostart.sh status
#
# Wi-Fi mode is the default, --cable listens on loopback only. In Wi-Fi mode enable lets the servers through the macOS
# firewall (with sudo), since nobody answers its question about a background program. The start script supervises the services and the OpenClaw
# Server (#393); launchd restarts the start script itself. The LaunchAgent runs this folder: run enable again after moving or upgrading it, or after
# changing the OpenClaw Server's SSH target.
set -uo pipefail
shopt -u patsub_replacement 2> /dev/null   # bash 5.2 would read the & in xml() as the match

dir=$(cd "$(dirname "$0")" && pwd -P)
label=de.haw-kiel.xrclaw-server
job=gui/$(id -u)/$label
plist=$HOME/Library/LaunchAgents/$label.plist
log=$HOME/Library/Logs/xrclaw-server.log
socket=${TMPDIR:-/tmp}/xrclaw-openclaw-tunnel.sock   # as in start-xr-claw-services.sh

die() { echo "xr-claw-autostart.sh: $*" >&2; exit 1; }
usage() { echo "usage: $0 enable [--cable] [--voiceprints <path>] | disable | start | stop | status" >&2; exit 2; }
loaded() { launchctl print "$job" > /dev/null 2>&1; }
# The tunnel's control socket answers.
tunnel_up() { ssh -S "$socket" -O check "$OPENCLAW_GATEWAY_SSH" 2> /dev/null; }
# macOS keeps background programs out of these folders.
blocked() { case "$1" in "$HOME/Downloads/"* | "$HOME/Desktop/"* | "$HOME/Documents/"*) true ;; *) false ;; esac; }
firewall=${XRCLAW_FIREWALL:-/usr/libexec/ApplicationFirewall/socketfilterfw}
# The file that runs as <program>: a framework Python (Homebrew, python.org) starts the one in its Python.app.
program_file() {
    local path app
    path=$(realpath "$1" 2> /dev/null) || return 0
    app=${path%/bin/*}/Resources/Python.app/Contents/MacOS/Python
    if [ -x "$app" ]; then echo "$app"; else echo "$path"; fi
}
# The programs that listen in Wi-Fi mode and have no rule that allows them, one per line; none while the firewall is off.
# macOS decides by the program file, so an upgrade of whisper-cpp or of uv's Python needs a new rule. --getappblocked
# calls a program without a rule permitted, so the list of rules is read.
firewall_missing() {
    local allowed program script
    "$firewall" --getglobalstate 2> /dev/null | grep -q enabled || return 0
    allowed=$("$firewall" --listapps 2> /dev/null | awk '/^[0-9]+ *: / { sub(/^[0-9]+ *: */, ""); sub(/ *$/, ""); p = $0; next }
        /Allow incoming/ && p != "" { print p; p = "" }')
    {
        command -v whisper-server
        for script in voice_analysis/voice_analysis_server.py tts/tts_server.py; do uv python find --script "$dir/tools/$script" 2> /dev/null; done
    } | while IFS= read -r program; do program_file "$program"; done | sort -u |
        while IFS= read -r program; do grep -qxF -- "$program" <<< "$allowed" || printf '%s\n' "$program"; done
}
# Asks for the sudo password; works by hand only.
allow_in_firewall() {
    local missing program
    missing=$(firewall_missing)
    [ -n "$missing" ] || return 0
    echo "The macOS firewall has no rule for these programs. Without one, the headset cannot reach a server that runs in the background:"
    echo "$missing"
    echo "Adding the rules needs your password (sudo)."
    # On descriptor 3, so sudo keeps the terminal as its input.
    while IFS= read -r program <&3; do
        sudo "$firewall" --add "$program" && sudo "$firewall" --unblockapp "$program" || return 1
    done 3<<< "$missing"
}
xml() { local s=${1//&/&amp;}; s=${s//</&lt;}; printf '%s' "${s//>/&gt;}"; }

stop() {
    local i
    loaded || return 0
    launchctl bootout "$job" 2> /dev/null
    # bootout returns before the job is gone, and a bootstrap right after it fails.
    for i in $(seq 100); do loaded || return 0; sleep 0.3; done
    die "launchd did not stop $label."
}

start() {
    [ -f "$plist" ] || die "autostart is off: ./xr-claw-autostart.sh enable"
    if ! loaded; then
        source "$dir/tools/openclaw-server-ssh.sh"
        ! tunnel_up || die "the XR Claw Server is running: stop it with Ctrl+C first."
    fi
    loaded || launchctl bootstrap "gui/$(id -u)" "$plist" || die "launchd did not load $plist."
}

enable() {
    local wifi=1 voiceprints= host args a tool
    while [ $# -gt 0 ]; do
        case "$1" in
            --cable) wifi= ;;
            --voiceprints) [ $# -ge 2 ] && [ -n "$2" ] && [ "${2#-}" = "$2" ] || usage; voiceprints=$2; shift ;;
            *) usage ;;
        esac
        shift
    done
    ! blocked "$dir/" || die "macOS blocks background programs from Downloads, Desktop and Documents. Move this folder elsewhere and run enable there."
    if [ -n "$voiceprints" ]; then
        [ "${voiceprints#/}" != "$voiceprints" ] || voiceprints=$PWD/$voiceprints
        ! blocked "$voiceprints" || die "macOS blocks background programs from Downloads, Desktop and Documents: keep the voiceprints file elsewhere."
    fi
    for tool in uv whisper-server; do command -v "$tool" > /dev/null || die "$tool not found: run install-xr-claw-server.sh."; done
    if [ -n "$wifi" ] && [ ! -s "$dir/UserSettings/OpenClawToken.txt" ]; then
        die "Wi-Fi mode needs the OpenClaw Server token in UserSettings/OpenClawToken.txt (or use --cable)."
    fi
    source "$dir/tools/openclaw-server-ssh.sh"
    if ! loaded && tunnel_up; then die "the XR Claw Server is running: stop it with Ctrl+C first."; fi
    # Without the agent: after a reboot it is empty, and only the key file and the keychain are left.
    env -u SSH_AUTH_SOCK ssh -o BatchMode=yes -o UseKeychain=yes -o ConnectTimeout=10 "$OPENCLAW_GATEWAY_SSH" true ||
        die "SSH login to $OPENCLAW_GATEWAY_SSH needs a prompt or fails. Run ./start-xr-claw-services.sh once by hand, or ssh-add --apple-use-keychain <key>, then enable again."

    [ -z "$wifi" ] || allow_in_firewall || die "could not add the firewall rules. Allow the programs in System Settings > Network > Firewall > Options, or use --cable."

    args=("$dir/xr-claw-autostart.sh" run)
    [ -z "$wifi" ] || args+=(--wifi)
    [ -z "$voiceprints" ] || args+=(--voiceprints "$voiceprints")

    stop
    mkdir -p "$(dirname "$plist")" "$(dirname "$log")"
    {
        echo '<?xml version="1.0" encoding="UTF-8"?>'
        echo '<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">'
        echo '<plist version="1.0"><dict>'
        echo "<key>Label</key><string>$label</string>"
        echo '<key>ProgramArguments</key><array>'
        for a in "${args[@]}"; do echo "<string>$(xml "$a")</string>"; done
        echo '</array>'
        echo '<key>EnvironmentVariables</key><dict>'
        # launchd's PATH has neither Homebrew nor uv.
        echo "<key>PATH</key><string>$(xml "$PATH")</string>"
        echo "<key>OPENCLAW_GATEWAY_SSH</key><string>$(xml "$OPENCLAW_GATEWAY_SSH")</string>"
        for a in HF_HOME HF_HUB_CACHE; do
            [ -z "${!a:-}" ] || echo "<key>$a</key><string>$(xml "${!a}")</string>"
        done
        echo '<key>XRCLAW_AUTOSTART</key><string>1</string>'
        echo '<key>PYTHONUNBUFFERED</key><string>1</string>'
        echo '</dict>'
        echo '<key>RunAtLoad</key><true/>'
        echo '<key>KeepAlive</key><true/>'
        echo '<key>ThrottleInterval</key><integer>30</integer>'
        echo "<key>StandardOutPath</key><string>$(xml "$log")</string>"
        echo "<key>StandardErrorPath</key><string>$(xml "$log")</string>"
        echo '</dict></plist>'
    } > "$plist"
    start
    echo "Autostart is on. Log: $log"
    if [ -n "$wifi" ]; then
        echo "*** Wi-Fi mode: the services stay open on every network this Mac joins, and whisper-server needs no token (--cable avoids this)."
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
    ssh -S "$socket" -O exit "$OPENCLAW_GATEWAY_SSH" 2> /dev/null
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
    local name port program
    if [ ! -f "$plist" ]; then echo "Autostart is off."; return 0; fi
    if launchctl print "$job" 2> /dev/null | grep -q 'state = running'; then echo "Autostart is on and running."
    elif loaded; then echo "Autostart is on, but the server is not running: it is retried every 30 s (see the log)."
    else echo "Autostart is on, stopped until the next login or start."; fi
    if grep -q '<string>--wifi</string>' "$plist"; then
        echo "Mode: Wi-Fi"
        firewall_missing | while IFS= read -r program; do echo "  Firewall: no rule allows $program; run enable again."; done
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
    disable) [ $# = 0 ] || usage; stop; rm -f "$plist"; echo "Autostart is off." ;;
    start) [ $# = 0 ] || usage; start ;;
    stop) [ $# = 0 ] || usage; stop ;;
    status) [ $# = 0 ] || usage; status ;;
    run) run "$@" ;;
    *) usage ;;
esac
