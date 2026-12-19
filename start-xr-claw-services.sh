#!/bin/sh
# Starts the XR Claw Server (see docs/operations/README.md):
#   - SSH tunnel to the OpenClaw Server on http://127.0.0.1:18789
#   - whisper-server on http://127.0.0.1:8080
#   - voice analysis server on http://127.0.0.1:8090 (tools/voice_analysis/voice_analysis_server.py)
#   - TTS server on http://127.0.0.1:8100 (tools/tts/tts_server.py)
#   - cable mode only, with --remote-browser: the Remote Browser (headless Chrome with CDP on http://127.0.0.1:9222 and
#     adb reverse tcp:9222), started with the xrwebview package's Scripts~/start-remote-browser.sh from Library/PackageCache
#     (open the project in Unity once). The Headset Browser is the default, so the demo does not need it (#251).
# Each service but the Remote Browser is supervised (#393): one that exits or stops answering HTTP is restarted on its own.
# A dropped tunnel is opened again, and an OpenClaw Server that stays silent has its openclaw-gateway service restarted over
# SSH; when it is the local Multipass VM "openclaw", the VM is started, and restarted when SSH does not answer either.
# Ctrl+C stops all of them. ./xr-claw-autostart.sh runs it as a LaunchAgent that the XR Claw Tray starts (ADR 0031, #392).
#
# Held markers (#397): the empty files ~/.xrclaw/held/gateway and ~/.xrclaw/held/vm tell the supervisor that the user stopped
# that part: it is not restarted. A held VM keeps the Gateway down as well (no VM start, no tunnel, no openclaw-gateway
# restart over SSH). The XR Claw Tray writes a marker on Stop (`mkdir -p ~/.xrclaw/held; touch ~/.xrclaw/held/<part>`; Stop of the
# VM writes both) and removes it on Start or Restart. This script reads them on every round and deletes both at its own start,
# so a part stopped yesterday is not left unsupervised.
#
#   ./start-xr-claw-services.sh [--wifi] [--remote-browser] [--voiceprints <path>]
#
# --wifi (Wi-Fi mode, ADR 0032): all four backends stay bound strictly to 127.0.0.1, and Caddy serves them over HTTPS/WSS on
# port 18443 (XRCLAW_HTTPS_PORT) with a persistent local CA under ~/.xrclaw/tls (XRCLAW_TLS_DIR). Caddy enforces the OpenClaw
# Server token (OPENCLAW_GATEWAY_TOKEN or UserSettings/OpenClawToken.txt) on /whisper/*, and the voice analysis and TTS servers
# also require it as defense-in-depth. Without --wifi, no Caddy starts and the loopback backends need no token (cable mode).
# --remote-browser starts the Remote Browser for debugging; it needs cable mode, because its debugging port must not be exposed
# on the LAN (ADR 0017).
# --voiceprints <path> gives the voice analysis server another voiceprints file, e.g. one set of users for the demo (#203);
# without it the server keeps ~/.xrclaw/voiceprints.json.
set -e

WIFI=
REMOTE_BROWSER=
VOICEPRINTS=
usage() { echo "usage: $0 [--wifi] [--remote-browser] [--voiceprints <path>]" >&2; exit 2; }
while [ $# -gt 0 ]; do
    case "$1" in
        --wifi) WIFI=1 ;;
        --remote-browser) REMOTE_BROWSER=1 ;;
        --voiceprints) [ $# -ge 2 ] && [ -n "$2" ] && [ "${2#-}" = "$2" ] || usage; VOICEPRINTS=$2; shift ;;
        *) usage ;;
    esac
    shift
done
if [ -n "$WIFI" ] && [ -n "$REMOTE_BROWSER" ]; then
    echo "The Remote Browser needs cable mode: its debugging port must not be exposed on the LAN (ADR 0017)." >&2
    exit 2
fi

. "$(dirname "${BASH_SOURCE[0]}")/tools/xrclaw-paths.sh"
source "$(dirname "${BASH_SOURCE[0]}")/tools/openclaw-server-ssh.sh"
GATEWAY_PORT=${XRCLAW_GATEWAY_PORT:-18789}
WHISPER_MODEL="$XRCLAW_MODELS_DIR/ggml-large-v3-turbo-q5_0.bin"
WHISPER_VAD_MODEL="$XRCLAW_MODELS_DIR/ggml-silero-v5.1.2.bin"
WHISPER_LANGUAGE=en   # en, de or auto
WHISPER_PORT=${XRCLAW_WHISPER_PORT:-8080}
VOICE_PORT=${XRCLAW_VOICE_PORT:-8090}
TTS_PORT=${XRCLAW_TTS_PORT:-8100}
HTTPS_PORT=${XRCLAW_HTTPS_PORT:-18443}
TLS_DIR=$XRCLAW_TLS_DIR
if [ "$XRCLAW_INSTALLED" = 1 ]; then
    export XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_ECAPA_CACHE
    export HF_HOME="$XRCLAW_HF_HOME"
    export UV_CACHE_DIR="$XRCLAW_UV_CACHE_DIR"
    export UV_PYTHON_INSTALL_DIR="$XRCLAW_UV_PYTHON_INSTALL_DIR"
fi
# Supervision (#393), in seconds; the environment variables are for the tests.
PROBE_SECONDS=${XRCLAW_PROBE_SECONDS:-10}       # between two probes of a service
PROBE_TIMEOUT=5
PROBE_FAILURES=${XRCLAW_PROBE_FAILURES:-6}      # probes without an answer in a row: hung
GRACE_SECONDS=${XRCLAW_GRACE_SECONDS:-600}      # for a first answer; a first run downloads models
RESTART_SECONDS=${XRCLAW_RESTART_SECONDS:-30}   # at least, between two starts of a service
SILENT_SECONDS=${XRCLAW_SILENT_SECONDS:-180}    # OpenClaw Server silent: escalate
ESCALATION_SECONDS=${XRCLAW_ESCALATION_SECONDS:-600}   # at least, between two escalations

# All four backends bind strictly to loopback in both Cable and Wi-Fi mode (ADR 0032).
BIND_HOST=127.0.0.1
GATEWAY_TOKEN=
if [ -n "$WIFI" ]; then
    SERVER_OPTIONS="--host $BIND_HOST --require-token"
    GATEWAY_TOKEN=${OPENCLAW_GATEWAY_TOKEN:-}
    token_file="$XRCLAW_CONFIG_DIR/OpenClawToken.txt"
    if [ -n "$GATEWAY_TOKEN" ] && [ -s "$token_file" ]; then
        file_token=$(tr -d '[:space:]' < "$token_file")
        if [ -n "$file_token" ] && [ "$file_token" != "$(printf %s "$GATEWAY_TOKEN" | tr -d '[:space:]')" ]; then
            echo "*** WARNING: OPENCLAW_GATEWAY_TOKEN in your environment overrides a different $token_file (unset it to use the file)." >&2
        fi
    fi
    if [ -z "$GATEWAY_TOKEN" ] && [ -s "$token_file" ]; then
        GATEWAY_TOKEN=$(tr -d '\r\n' < "$token_file")
    fi
    if [ -z "$GATEWAY_TOKEN" ]; then
        echo "Wi-Fi mode needs the OpenClaw Server token: set OPENCLAW_GATEWAY_TOKEN or create $token_file." >&2
        exit 1
    fi
    if ! command -v caddy > /dev/null 2>&1; then
        echo "Wi-Fi mode needs caddy: run install-xr-claw-server.sh (or brew install caddy)." >&2
        exit 1
    fi
else
    SERVER_OPTIONS=
fi

if [ -z "${XRCLAW_AUTOSTART:-}" ] && launchctl print "gui/$(id -u)/de.haw-kiel.xrclaw-server" > /dev/null 2>&1; then
    echo "Autostart runs the XR Claw Server. Stop it first: ./xr-claw-autostart.sh stop" >&2
    exit 1
fi

SOCKET="${TMPDIR:-/tmp}/xrclaw-openclaw-tunnel.sock"

if [ ! -f "$WHISPER_MODEL" ]; then
    echo "Whisper model not found: $WHISPER_MODEL. Run install-xr-claw-server.sh (beside this script; in a checkout, in xr-claw-server-package/)." >&2
    exit 1
fi
if [ ! -f "$WHISPER_VAD_MODEL" ]; then
    echo "Whisper VAD model not found: $WHISPER_VAD_MODEL. Run install-xr-claw-server.sh (beside this script; in a checkout, in xr-claw-server-package/)." >&2
    exit 1
fi

# A second tunnel on this socket would run without a control socket ("disabling multiplexing"): its exit would close the first
# tunnel through the socket, and itself would run on for good, out of reach of -O exit. The binds 127.0.0.1 (cable) and 0.0.0.0
# (Wi-Fi) do not clash, so ExitOnForwardFailure does not stop it.
if ssh -S "$SOCKET" -O check "$OPENCLAW_SSH" 2>/dev/null; then
    echo "*** An OpenClaw tunnel is already running (control socket $SOCKET). Stop it, or the script that started it, first: ssh -S \"$SOCKET\" -O exit $OPENCLAW_SSH" >&2
    exit 1
fi

log() { echo "*** $(date '+%Y-%m-%d %H:%M:%S') $*" >&2; }

# The local Multipass VM that is the OpenClaw Server, if any. A stopped VM has no address, so the address seen last is
# recorded; without that, a leftover VM would be started beside a remote OpenClaw Server.
VM=
find_vm() {
    local address record="$XRCLAW_DATA_DIR/multipass-vm"
    command -v multipass > /dev/null 2>&1 || return 0
    address=$(multipass info openclaw 2> /dev/null | awk '/^IPv4:/ {print $2}') || return 0
    if [ "$address" = "$OPENCLAW_SSH_HOST" ]; then
        VM=openclaw
        mkdir -p "$XRCLAW_DATA_DIR" && echo "$address" > "$record"
    elif [ "${address:---}" = -- ] && [ "$(cat "$record" 2> /dev/null)" = "$OPENCLAW_SSH_HOST" ]; then
        VM=openclaw
    fi
}
# A trap runs only between commands, or during a wait: run what can take long with run_waited, so TERM stops it.
CHILD=
run_waited() {
    local status
    "$@" &
    CHILD=$!
    wait $CHILD
    status=$?
    CHILD=
    return $status
}
start_vm() { [ -z "$VM" ] || held vm || run_waited multipass start "$VM" || log "multipass start $VM failed."; }
# over_ssh <command>: runs it on the OpenClaw Server. When ssh itself fails and the server is the local VM, restarts the VM.
over_ssh() {
    local status out="${TMPDIR:-/tmp}/xrclaw-ssh.$$"
    run_waited ssh -S none -o BatchMode=yes -o UseKeychain=yes -o ConnectTimeout=10 -o ServerAliveInterval=15 \
        "$OPENCLAW_SSH" "$1" > "$out" 2>&1
    status=$?
    [ $status = 0 ] || cat "$out" >&2
    # 255 is ssh itself failing; a refused login shows that the server runs.
    if [ $status = 255 ] && [ -n "$VM" ] && ! held vm && ! grep -qE 'Permission denied|Host key verification failed' "$out"; then
        log "SSH does not answer; restarting the Multipass VM $VM."
        # A hung VM does not answer a restart either: power it off then.
        run_waited multipass restart --timeout 120 "$VM" ||
            { run_waited multipass stop --force "$VM"; run_waited multipass start "$VM"; } ||
            log "Restarting $VM failed."
        status=0
    fi
    rm -f "$out"
    return $status
}
# Held markers (#397), see the header. Both are cleared by a fresh start.
HELD="$XRCLAW_DATA_DIR/held"
held() { [ -e "$HELD/$1" ]; }
rm -f "$HELD/gateway" "$HELD/vm"
if [ "$XRCLAW_INSTALLED" = 1 ] && [ -x "$(dirname "${BASH_SOURCE[0]}")/tools/xrclaw-account-bootstrap.sh" ]; then
    "$(dirname "${BASH_SOURCE[0]}")/tools/xrclaw-account-bootstrap.sh" || exit 1
fi
find_vm
start_vm

# -f goes to the background only after login, so password/passphrase prompts still work.
open_tunnel() {
    ssh -f -N -M -S "$SOCKET" -o ExitOnForwardFailure=yes \
        -o AddKeysToAgent=yes -o UseKeychain=yes -o ServerAliveInterval=15 "$@" \
        -L "$BIND_HOST:$GATEWAY_PORT:127.0.0.1:$GATEWAY_PORT" "$OPENCLAW_SSH"
}
rm -f "$SOCKET"   # left by a killed tunnel, it would make the new one run without a control socket
# A hung VM refuses the first tunnel: restart it once.
open_tunnel || { [ -n "$VM" ] && over_ssh true && open_tunnel; } || exit 1
# The supervisors stop their services and are waited for, so none opens the tunnel again after it is closed. The Remote
# Browser removes its adb reverse rule and its Chrome profile on TERM, so wait for it too.
PIDS=
cleanup() {
    set +e
    kill $PIDS 2>/dev/null
    wait $PIDS 2>/dev/null
    ssh -S "$SOCKET" -O exit "$OPENCLAW_SSH" 2>/dev/null
    echo "OpenClaw tunnel closed."
}
trap cleanup EXIT
trap 'exit 130' INT TERM
echo "OpenClaw tunnel: http://$BIND_HOST:$GATEWAY_PORT"

if [ -n "$WIFI" ]; then
    echo "*** Wi-Fi mode: Caddy serves HTTPS on port $HTTPS_PORT (local CA in $TLS_DIR/caddy/pki/authorities/local/root.crt)."
    echo "*** Backends (tunnel $GATEWAY_PORT, whisper-server $WHISPER_PORT, voice analysis $VOICE_PORT, TTS $TTS_PORT) bind to 127.0.0.1 only; all routes require the OpenClaw Server token."
    # A VPN that routes the local subnet breaks the connection to the headset without any message (ADR 0017).
    wifi_device=$(networksetup -listallhardwareports 2>/dev/null | awk '/Wi-Fi|AirPort/{f=1} f&&/Device:/{print $2; exit}')
    router=$(ipconfig getoption "$wifi_device" router 2>/dev/null || true)
    if [ -n "$router" ]; then
        route_device=$(route -n get "$router" 2>/dev/null | awk '/interface:/{print $2}')
        if [ "$route_device" != "$wifi_device" ]; then
            echo "*** WARNING: the route to the local network ($router) runs through $route_device, not through Wi-Fi ($wifi_device)." >&2
            echo "*** A VPN probably routes the local subnet; the headset will not reach the XR Claw Server. Turn the VPN off or exclude the subnet." >&2
        fi
    else
        echo "*** WARNING: the laptop has no Wi-Fi connection; the headset cannot reach the XR Claw Server." >&2
    fi
fi

answers() { curl -s -o /dev/null -m "$PROBE_TIMEOUT" "$1"; }
answers_tls() { curl -sk -o /dev/null -m "$PROBE_TIMEOUT" "$1"; }
# A trap runs only between commands, or during a wait.
pause() { sleep "$1" & wait $!; }

wifi_ip() {
    local dev
    dev=$(networksetup -listallhardwareports 2>/dev/null | awk '/Wi-Fi|AirPort/{f=1} f&&/Device:/{print $2; exit}')
    ipconfig getifaddr "${dev:-en0}" 2>/dev/null || true
}

CADDYFILE="$TLS_DIR/Caddyfile"
write_caddyfile() {
    local ip=$1 hosts tls_mode=700 caddy_umask=077
    if [ "$XRCLAW_INSTALLED" = 1 ]; then
        tls_mode=770
        caddy_umask=007
    fi
    mkdir -p "$TLS_DIR" "$TLS_DIR/config"
    chmod "$tls_mode" "$TLS_DIR" 2>/dev/null || true
    hosts="https://127.0.0.1:$HTTPS_PORT"
    if [ -n "$ip" ] && [ "$ip" != "127.0.0.1" ]; then
        hosts="$hosts, https://$ip:$HTTPS_PORT"
    fi
    (
        umask "$caddy_umask"
        cat > "$CADDYFILE" <<EOF
{
    admin off
    auto_https disable_redirects
    skip_install_trust
}

$hosts {
    tls internal

    @openclaw path /openclaw /openclaw/*
    handle @openclaw {
        uri strip_prefix /openclaw
        reverse_proxy 127.0.0.1:$GATEWAY_PORT {
            header_up Host {upstream_hostport}
            header_up -X-Forwarded-For
            header_up -X-Forwarded-Proto
            header_up -X-Forwarded-Host
            header_up -Forwarded
        }
    }

    @whisper path /whisper /whisper/*
    handle @whisper {
        @whisper_unauth not header Authorization "Bearer {\$XRCLAW_WHISPER_TOKEN}"
        respond @whisper_unauth 401
        uri strip_prefix /whisper
        reverse_proxy 127.0.0.1:$WHISPER_PORT
    }

    @voice path /voice /voice/*
    handle @voice {
        uri strip_prefix /voice
        reverse_proxy 127.0.0.1:$VOICE_PORT
    }

    @tts path /tts /tts/*
    handle @tts {
        uri strip_prefix /tts
        reverse_proxy 127.0.0.1:$TTS_PORT
    }

    handle {
        respond 404
    }
}
EOF
    )
}

# Supervises Caddy in Wi-Fi mode: restarts it on exit or hang, and regenerates/restarts when the Wi-Fi IP changes (ADR 0032).
supervise_caddy() {
    set +e
    local pid= started probed answered failures current_ip ip ip_changed
    trap '[ -z "$pid" ] || stop_child $pid; exit 0' TERM
    while :; do
        current_ip=$(wifi_ip)
        write_caddyfile "$current_ip"
        started=$SECONDS probed=$SECONDS answered= failures=0 ip_changed=
        XDG_DATA_HOME="$TLS_DIR" XDG_CONFIG_HOME="$TLS_DIR/config" XRCLAW_WHISPER_TOKEN="$GATEWAY_TOKEN" \
            caddy run --config "$CADDYFILE" --adapter caddyfile &
        pid=$!
        while kill -0 $pid 2>/dev/null; do
            pause 1
            [ $((SECONDS - probed)) -ge "$PROBE_SECONDS" ] || continue
            ip=$(wifi_ip)
            if [ "$ip" != "$current_ip" ]; then
                ip_changed=1
                log "Wi-Fi IP changed (${current_ip:-none} -> ${ip:-none}); reloading Caddy."
                break
            fi
            if answers_tls "https://127.0.0.1:$HTTPS_PORT"; then
                answered=1 failures=0
            elif [ -n "$answered" ] || [ $((SECONDS - started)) -ge "$GRACE_SECONDS" ]; then
                failures=$((failures + 1))
            fi
            probed=$SECONDS
            [ $failures -lt "$PROBE_FAILURES" ] || break
        done
        if [ -z "$ip_changed" ]; then
            if kill -0 $pid 2>/dev/null; then log "Caddy does not answer; restarting it."
            else log "Caddy exited; restarting it."; fi
        fi
        stop_child $pid
        pid=
        if [ -z "$ip_changed" ]; then
            while [ $((SECONDS - started)) -lt "$RESTART_SECONDS" ]; do pause 1; done
        fi
    done
}

# TERM, then KILL for a process that ignores it, with its children: a killed "uv run" would leave its server on the port.
stop_child() {
    local i
    kill "$1" 2>/dev/null
    for i in $(seq 50); do kill -0 "$1" 2>/dev/null || break; sleep 0.2; done
    if kill -0 "$1" 2>/dev/null; then
        pkill -KILL -P "$1"
        kill -KILL "$1" 2>/dev/null
    fi
    wait "$1" 2>/dev/null
}

# supervise <name> <url> <command...>: runs the command and starts it again when it exits or <url> stops answering.
supervise() {
    set +e
    local name=$1 url=$2 pid= started probed answered failures
    shift 2
    trap '[ -z "$pid" ] || stop_child $pid; exit 0' TERM
    while :; do
        started=$SECONDS probed=$SECONDS answered= failures=0
        "$@" &
        pid=$!
        while kill -0 $pid 2>/dev/null; do
            pause 1
            [ $((SECONDS - probed)) -ge "$PROBE_SECONDS" ] || continue
            if answers "$url"; then
                answered=1 failures=0
            elif [ -n "$answered" ] || [ $((SECONDS - started)) -ge "$GRACE_SECONDS" ]; then
                failures=$((failures + 1))
            fi
            probed=$SECONDS
            [ $failures -lt "$PROBE_FAILURES" ] || break
        done
        if kill -0 $pid 2>/dev/null; then log "$name does not answer; restarting it."
        else log "$name exited; restarting it."; fi
        stop_child $pid
        pid=
        while [ $((SECONDS - started)) -lt "$RESTART_SECONDS" ]; do pause 1; done
    done
}

# The tunnel is opened again when it is gone (without prompts), and the OpenClaw Server behind it is probed like a service.
supervise_openclaw_server() {
    set +e
    local opened=$SECONDS silent_since= escalated= down
    trap '[ -z "$CHILD" ] || kill $CHILD 2>/dev/null; exit 0' TERM
    while :; do
        pause "$PROBE_SECONDS"
        down=
        # A held VM keeps the Gateway down: nothing to open, probe or restart.
        if held vm; then silent_since=; continue; fi
        if ! ssh -S "$SOCKET" -O check "$OPENCLAW_SSH" 2>/dev/null; then
            down=1
            if [ $((SECONDS - opened)) -ge "$RESTART_SECONDS" ]; then
                log "The OpenClaw tunnel is gone; opening it again."
                opened=$SECONDS
                start_vm
                rm -f "$SOCKET"
                run_waited open_tunnel -o BatchMode=yes -o ConnectTimeout=10 && down=
            fi
        fi
        # Without a tunnel a remote server may be fine and the network not; the local VM needs no network.
        if answers "http://127.0.0.1:$GATEWAY_PORT" || { [ -n "$down" ] && [ -z "$VM" ]; }; then
            silent_since=
            continue
        fi
        [ -n "$silent_since" ] || silent_since=$SECONDS
        [ $((SECONDS - silent_since)) -ge "$SILENT_SECONDS" ] || continue
        ! held gateway || continue
        [ -z "$escalated" ] || [ $((SECONDS - escalated)) -ge "$ESCALATION_SECONDS" ] || continue
        log "The OpenClaw Server does not answer; restarting openclaw-gateway."
        over_ssh 'systemctl --user restart openclaw-gateway'
        escalated=$SECONDS
    done
}

supervise_openclaw_server &
PIDS=$!
# shellcheck disable=SC2086  # SERVER_OPTIONS is a list of options
supervise "voice analysis server" "http://127.0.0.1:$VOICE_PORT" \
    uv run "$(dirname "$0")/tools/voice_analysis/voice_analysis_server.py" --port "$VOICE_PORT" $SERVER_OPTIONS ${VOICEPRINTS:+--voiceprints "$VOICEPRINTS"} &
PIDS="$PIDS $!"
# MLX runs the model without PyTorch, so transformers need not advise (at every start) that PyTorch was not found.
# shellcheck disable=SC2086
supervise "TTS server" "http://127.0.0.1:$TTS_PORT" \
    env TRANSFORMERS_NO_ADVISORY_WARNINGS=1 uv run "$(dirname "$0")/tools/tts/tts_server.py" --port "$TTS_PORT" $SERVER_OPTIONS &
PIDS="$PIDS $!"
if [ -n "$WIFI" ]; then
    supervise_caddy &
    PIDS="$PIDS $!"
fi

# The Remote Browser (#215), with the adb of the Editor that builds the app (another adb version restarts the adb server and drops the reverse rules).
REMOTE_BROWSER_PORT=9222
REMOTE_BROWSER_PID=
if [ -n "$REMOTE_BROWSER" ]; then
    # The package script needs Unity's adb (another adb version restarts the adb server and drops the reverse rules).
    . "$(dirname "$0")/tools/unity-env.sh"
    export ADB
    # The hash in the package folder changes with each pinned commit.
    REMOTE_BROWSER_SCRIPT=$(ls "$(dirname "$0")"/Library/PackageCache/de.haw-kiel.de.xrwebview@*/Scripts~/start-remote-browser.sh 2>/dev/null | head -n 1)
    if [ -n "$REMOTE_BROWSER_SCRIPT" ]; then
        "$REMOTE_BROWSER_SCRIPT" &
        REMOTE_BROWSER_PID=$!
        PIDS="$PIDS $!"
    else
        echo "*** Remote Browser not started: package de.haw-kiel.de.xrwebview not found in Library/PackageCache (open the project in Unity once)." >&2
    fi
fi

# Print a note once every service answers HTTP requests (any status counts, as in ServiceCheck).
(
    urls="http://127.0.0.1:$GATEWAY_PORT http://127.0.0.1:$WHISPER_PORT http://127.0.0.1:$VOICE_PORT http://127.0.0.1:$TTS_PORT"
    [ -n "$WIFI" ] && urls="$urls https://127.0.0.1:$HTTPS_PORT"
    [ -n "$REMOTE_BROWSER_PID" ] && urls="$urls http://127.0.0.1:$REMOTE_BROWSER_PORT/json/version"
    # A Remote Browser that exited (no Chrome, adb error) never answers: no ready line, so the demo does not start without it.
    remote_browser_alive() { [ -z "$REMOTE_BROWSER_PID" ] || kill -0 "$REMOTE_BROWSER_PID" 2>/dev/null; }
    for url in $urls; do
        until remote_browser_alive && curl -sk -o /dev/null "$url"; do
            if ! remote_browser_alive; then
                echo "*** The Remote Browser stopped (see its message above); the XR Claw Server is NOT ready. Ctrl+C and fix it, then start again." >&2
                exit 1
            fi
            sleep 2
        done
    done
    remote_browser_alive || { echo "*** The Remote Browser stopped (see its message above); the XR Claw Server is NOT ready. Ctrl+C and fix it, then start again." >&2; exit 1; }
    echo "*** The XR Claw Server is up and running. The XR Claw client can be started now. ***"
) &
PIDS="$PIDS $!"
supervise whisper-server "http://127.0.0.1:$WHISPER_PORT" \
    whisper-server -m "$WHISPER_MODEL" -l "$WHISPER_LANGUAGE" --host "$BIND_HOST" --port "$WHISPER_PORT" --vad -vm "$WHISPER_VAD_MODEL" &
WHISPER_PID=$!
PIDS="$PIDS $WHISPER_PID"

# Waited for, not run in the foreground: a shell holds a trapped signal until its foreground child exits. The supervisors run
# until they are stopped.
wait $WHISPER_PID
