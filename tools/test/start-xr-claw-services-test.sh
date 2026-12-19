#!/usr/bin/env bash
# Runs ./start-xr-claw-services.sh against stub ssh, uv, whisper-server and curl, and checks that TERM stops it and its children at once
# when it runs in the background (a trap waits for a foreground child), and that Ctrl+C stops it in a terminal. A background
# shell ignores INT for good, so INT is tested on a pty. The Remote Browser (the xrwebview package's start-remote-browser.sh,
# found in Library/PackageCache) is a stub in a fake copy of the repo: started with --remote-browser in cable mode with Unity's
# adb in $ADB, stopped with the rest, skipped without the flag, not started in Wi-Fi mode, and skipped with a warning when the
# package is missing. Supervision (#393), with short times: restarts of a server that exits or is silent, a tunnel opened
# again, and escalation to openclaw-gateway and the Multipass VM.
#   tools/test/start-xr-claw-services-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'cat "$fake"/pids.* 2>/dev/null | while read -r pid; do kill "$pid" 2>/dev/null; done; rm -rf "$fake"' EXIT
mkdir -p "$fake/bin" "$fake/home/models"
: > "$fake/home/models/ggml-large-v3-turbo-q5_0.bin"; : > "$fake/home/models/ggml-silero-v5.1.2.bin"

# A long-running child that records its pid, so the test can see whether it is gone.
cat > "$fake/sleeper" <<'SH'
#!/bin/sh
echo $$ >> "$FAKE_PIDS"
exec sleep 600
SH
# whisper-server also records its arguments when $FAKE_WHISPER_ARGS names a file.
printf '#!/bin/sh\n[ -n "$FAKE_WHISPER_ARGS" ] && printf "%%s\\n" "$@" > "$FAKE_WHISPER_ARGS"\nexec "%s/sleeper"\n' "$fake" > "$fake/bin/whisper-server"
# caddy records its env/args, copies the Caddyfile when $FAKE_CADDYFILE is set, and runs sleeper.
cat > "$fake/bin/caddy" <<SH
#!/bin/sh
if [ -n "\$FAKE_CADDY_LOG" ]; then
    {
        echo "ARGS: \$*"
        echo "XDG_DATA_HOME=\$XDG_DATA_HOME"
        echo "XDG_CONFIG_HOME=\$XDG_CONFIG_HOME"
        echo "XRCLAW_WHISPER_TOKEN=\$XRCLAW_WHISPER_TOKEN"
    } >> "\$FAKE_CADDY_LOG"
fi
if [ -n "\$FAKE_CADDYFILE" ]; then
    prev=
    for a in "\$@"; do
        [ "\$prev" = "--config" ] && cp "\$a" "\$FAKE_CADDYFILE" 2>/dev/null
        prev=\$a
    done
fi
[ -n "\$FAKE_CADDY_PIDS" ] && echo \$\$ >> "\$FAKE_CADDY_PIDS"
exec "$fake/sleeper"
SH
# networksetup and ipconfig give a deterministic Wi-Fi interface and IP ($fake/wifi_ip).
printf '#!/bin/sh\nprintf "Hardware Port: Wi-Fi\\nDevice: en0\\n"\n' > "$fake/bin/networksetup"
printf '#!/bin/sh\nif [ "$1" = getifaddr ]; then cat "%s/wifi_ip" 2>/dev/null || echo 192.168.1.42; exit 0; fi\nexit 1\n' "$fake" > "$fake/bin/ipconfig"
# uv also records its arguments when $FAKE_UV_ARGS names a file: one per line, so a split argument shows. One write per
# call, so the voice and TTS servers, which start together, do not interleave their lines.
printf '#!/bin/sh\n[ -n "$FAKE_UV_ARGS" ] && { printf "%%s\\n" "$@" > "$FAKE_UV_ARGS.$$"; cat "$FAKE_UV_ARGS.$$" >> "$FAKE_UV_ARGS"; rm "$FAKE_UV_ARGS.$$"; }\n[ -n "$FAKE_UV_ENV" ] && { printf "HF_HOME=%%s\\nXRCLAW_ECAPA_CACHE=%%s\\nUV_CACHE_DIR=%%s\\nUV_PYTHON_INSTALL_DIR=%%s\\nXRCLAW_CONFIG_DIR=%%s\\nXRCLAW_DATA_DIR=%%s\\n" "$HF_HOME" "$XRCLAW_ECAPA_CACHE" "$UV_CACHE_DIR" "$UV_PYTHON_INSTALL_DIR" "$XRCLAW_CONFIG_DIR" "$XRCLAW_DATA_DIR" > "$FAKE_UV_ENV.$$"; cat "$FAKE_UV_ENV.$$" >> "$FAKE_UV_ENV"; rm "$FAKE_UV_ENV.$$"; }\nexec "%s/sleeper"\n' "$fake" > "$fake/bin/uv"
# ssh answers "-O check" like a running tunnel while $fake/tunnel_running exists.
printf '#!/bin/sh\necho "$*" >> "%s/ssh.args"\ncase "$*" in *"-O check"*) [ -e "%s/tunnel_running" ]; exit;; *systemctl*) exit $(cat "%s/ssh_status" 2>/dev/null || echo 0);; esac\nexit 0\n' "$fake" "$fake" "$fake" > "$fake/bin/ssh"
# curl gets no answer from a port while $fake/silent.<port> exists.
printf '#!/bin/sh\nfor url; do :; done\nport=${url##*:}\n[ ! -e "%s/silent.${port%%%%/*}" ]\n' "$fake" > "$fake/bin/curl"
# multipass knows the VM while $fake/vm_address exists, with that address.
printf '#!/bin/sh\n[ "$1" = info ] && { [ -e "%s/vm_address" ] && echo "IPv4:           $(cat "%s/vm_address")"; exit; }\necho "$*" >> "%s/multipass.args"\n[ "$1" != restart ] || [ ! -e "%s/vm_slow" ] || exec sleep 60\n' "$fake" "$fake" "$fake" "$fake" > "$fake/bin/multipass"
# launchctl finds the autostart job while $fake/autostart_loaded exists.
printf '#!/bin/sh\n[ -e "%s/autostart_loaded" ]\n' "$fake" > "$fake/bin/launchctl"
chmod +x "$fake/sleeper" "$fake/bin/"*

# A copy of the repo's scripts, with the package script as a stub of the Remote Browser that records its adb.
unset XRCLAW_SYSTEM_DIR XRCLAW_LAUNCH_AGENTS_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_MODELS_DIR XRCLAW_CACHE_DIR XRCLAW_ECAPA_CACHE HF_HOME UV_CACHE_DIR UV_PYTHON_INSTALL_DIR
mkdir -p "$fake/repo/tools" "$fake/repo/ProjectSettings"
cp "$repo/start-xr-claw-services.sh" "$fake/repo/"; cp "$repo/tools/unity-env.sh" "$repo/tools/openclaw-server-ssh.sh" "$repo/tools/xrclaw-paths.sh" "$fake/repo/tools/"; export OPENCLAW_SSH=test@gateway.example
echo "m_EditorVersion: 1.0.0" > "$fake/repo/ProjectSettings/ProjectVersion.txt"
package="$fake/repo/Library/PackageCache/de.haw-kiel.de.xrwebview@0123abc/Scripts~"
mkdir -p "$package"
cat > "$package/start-remote-browser.sh" <<'SH'
#!/bin/sh
echo "$ADB" > "$FAKE_REMOTE_BROWSER"
exec "$(dirname "$0")/../../../../../sleeper"
SH
chmod +x "$package/start-remote-browser.sh"
ln -s "$fake/sleeper" "$fake/repo/sleeper"
export UNITY_EDITOR_DIR="$fake/unity"

# The script as the foreground job of a terminal: waits for the ready line, types Ctrl+C, expects the script to exit.
cat > "$fake/ctrl_c.py" <<'PY'
import os, pty, select, sys, time
pid, fd = pty.fork()
if pid == 0:
    os.execv(sys.argv[1], [sys.argv[1]] + sys.argv[2:])
seen, deadline = b"", time.time() + 10
while b"The XR Claw Server is up" not in seen and time.time() < deadline:
    if select.select([fd], [], [], 0.2)[0]:
        try:
            seen += os.read(fd, 4096)
        except OSError:
            break
if b"The XR Claw Server is up" not in seen:
    os.kill(pid, 9)
    sys.exit(1)
# The ready line can come before every child has written its pid (a busy machine, e.g. a pre-commit run): wait for all 4.
deadline = time.time() + 10
while time.time() < deadline and sum(1 for _ in open(os.environ["FAKE_PIDS"])) < 4:
    time.sleep(0.1)
os.write(fd, b"\x03")
deadline = time.time() + 5
while time.time() < deadline:
    if select.select([fd], [], [], 0.2)[0]:
        try:
            os.read(fd, 4096)
        except OSError:
            pass
    done, _ = os.waitpid(pid, os.WNOHANG)
    if done:
        sys.exit(0)
os.kill(pid, 9)
sys.exit(1)
PY

# The children recorded for a case ($fake/pids.<case>) are all gone.
children_gone() { sleep 0.3; while read -r pid; do kill -0 "$pid" 2>/dev/null && return 1; done < "$fake/pids.$1"; return 0; }

stops_on_term() {
    local script_pid i
    : > "$fake/pids.term"
    : > "$fake/out"
    PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.term" FAKE_REMOTE_BROWSER="$fake/rb.term" "$fake/repo/start-xr-claw-services.sh" --remote-browser > "$fake/out" 2>&1 &
    script_pid=$!
    for i in $(seq 50); do grep -q 'The XR Claw Server is up' "$fake/out" && break; sleep 0.2; done
    grep -q 'The XR Claw Server is up' "$fake/out" || { kill -KILL "$script_pid" 2>/dev/null; return 1; }
    for i in $(seq 25); do [ -s "$fake/rb.term" ] && break; sleep 0.2; done
    kill -TERM "$script_pid"
    for i in $(seq 25); do kill -0 "$script_pid" 2>/dev/null || break; sleep 0.2; done
    if kill -0 "$script_pid" 2>/dev/null; then kill -KILL "$script_pid" 2>/dev/null; return 1; fi
    children_gone term
}
stops_on_ctrl_c() {
    : > "$fake/pids.ctrl_c"
    PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.ctrl_c" FAKE_REMOTE_BROWSER="$fake/rb.ctrl_c" python3 -I "$fake/ctrl_c.py" "$fake/repo/start-xr-claw-services.sh" --remote-browser || return 1
    children_gone ctrl_c
}

# Whether the Remote Browser stub ran (and with which adb) in the TERM case, and that it got the Unity adb.
remote_browser_started_with_unity_adb() { [ "$(cat "$fake/rb.term" 2>/dev/null)" = "$fake/unity/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb" ]; }
# The stub's pid is recorded in pids.ctrl_c like every child, and children_gone has checked that all of them are gone.
remote_browser_started_and_stopped_on_ctrl_c() { [ -s "$fake/rb.ctrl_c" ] && [ "$(wc -l < "$fake/pids.ctrl_c")" -ge 4 ]; }

# A Remote Browser that exits at once (no Chrome) keeps "The XR Claw Server is up" from printing and says why.
no_ready_line_for_a_failed_remote_browser() {
    local script_pid i
    printf '#!/bin/sh\necho no chrome >&2\nexit 1\n' > "$package/start-remote-browser.sh"
    : > "$fake/pids.failed"
    PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.failed" FAKE_REMOTE_BROWSER="$fake/rb.failed" \
        "$fake/repo/start-xr-claw-services.sh" --remote-browser > "$fake/out.failed" 2>&1 &
    script_pid=$!
    for i in $(seq 50); do grep -q 'NOT ready' "$fake/out.failed" && break; sleep 0.2; done
    kill -TERM "$script_pid"; wait "$script_pid" 2>/dev/null
    grep -q 'NOT ready' "$fake/out.failed" && ! grep -q 'The XR Claw Server is up' "$fake/out.failed"
}

# Runs the script with the given arguments until it prints "The XR Claw Server is up", then stops it; true when it got there.
run_until_ready() {
    local case_name=$1; shift
    local script_pid i
    : > "$fake/pids.$case_name"
    PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.$case_name" FAKE_REMOTE_BROWSER="$fake/rb.$case_name" \
        "$fake/repo/start-xr-claw-services.sh" "$@" > "$fake/out.$case_name" 2>&1 &
    script_pid=$!
    for i in $(seq 50); do grep -q 'The XR Claw Server is up' "$fake/out.$case_name" && break; sleep 0.2; done
    kill -TERM "$script_pid"; wait "$script_pid" 2>/dev/null
    grep -q 'The XR Claw Server is up' "$fake/out.$case_name"
}

# Wi-Fi mode: the script runs until it is stopped, so give it a moment, then check that the stub never ran.
skips_in_wifi_mode() { ( export OPENCLAW_GATEWAY_TOKEN=t; run_until_ready wifi --wifi ) && [ ! -e "$fake/rb.wifi" ]; }

# Without the package the script warns and still starts everything else.
skips_without_package() {
    local ready
    mv "$fake/repo/Library" "$fake/Library.away"
    run_until_ready nopkg --remote-browser; ready=$?
    mv "$fake/Library.away" "$fake/repo/Library"
    [ $ready = 0 ] && grep -qi 'remote browser' "$fake/out.nopkg" && [ ! -e "$fake/rb.nopkg" ]
}

# Cable mode without --remote-browser starts everything else and leaves the browser alone: the Headset Browser is the default (#251).
skips_without_flag() { run_until_ready noflag && [ ! -e "$fake/rb.noflag" ]; }

# --remote-browser cannot work in Wi-Fi mode: its debugging port must stay off the LAN (ADR 0017).
rejects_remote_browser_in_wifi() {
    local status
    "$fake/repo/start-xr-claw-services.sh" --wifi --remote-browser > "$fake/out.wifirb" 2>&1
    status=$?
    [ "$status" = 2 ] && grep -qi 'remote browser' "$fake/out.wifirb" && [ ! -e "$fake/rb.wifirb" ]
}

# A tunnel already runs (its control socket answers): the script stops before it starts a second one or any service.
refuses_a_second_tunnel() {
    local status
    : > "$fake/tunnel_running"; : > "$fake/pids.second"
    PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.second" "$fake/repo/start-xr-claw-services.sh" > "$fake/out.second" 2>&1
    status=$?
    rm -f "$fake/tunnel_running"
    [ "$status" = 1 ] && grep -q 'tunnel is already running' "$fake/out.second" && [ ! -s "$fake/pids.second" ]
}

# While autostart runs, a start by hand stops before it starts anything.
refuses_beside_autostart() {
    local status
    : > "$fake/autostart_loaded"; : > "$fake/pids.auto"
    PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.auto" "$fake/repo/start-xr-claw-services.sh" > "$fake/out.auto" 2>&1
    status=$?
    rm -f "$fake/autostart_loaded"
    [ "$status" = 1 ] && grep -q 'xr-claw-autostart.sh stop' "$fake/out.auto" && [ ! -s "$fake/pids.auto" ]
}

# --voiceprints <path> reaches the voice analysis server (#203); without it the server keeps its default.
voiceprints_reach_the_voice_server() {
    ( export FAKE_UV_ARGS="$fake/uv.voiceprints"; run_until_ready voiceprints --voiceprints "$fake/demo prints.json" ) &&
        [ "$(grep -x -A1 -- '--voiceprints' "$fake/uv.voiceprints")" = "--voiceprints
$fake/demo prints.json" ]
}
no_voiceprints_by_default() {
    ( export FAKE_UV_ARGS="$fake/uv.default"; run_until_ready default ) && ! grep -q -- '--voiceprints' "$fake/uv.default"
}
rejects_voiceprints_without_a_path() {
    "$fake/repo/start-xr-claw-services.sh" --voiceprints > "$fake/out.noprints" 2>&1 || [ $? = 2 ] || return 1
    "$fake/repo/start-xr-claw-services.sh" --voiceprints --wifi > "$fake/out.noprints" 2>&1 || [ $? = 2 ]
}

# The tunnel goes to the gateway from OPENCLAW_SSH, not to a host of the script's own (#324, ADR 0030).
tunnels_to_the_configured_gateway() {
    : > "$fake/ssh.args"
    run_until_ready target && grep -q -- '-L 127.0.0.1:18789:127.0.0.1:18789 test@gateway.example' "$fake/ssh.args" && ! grep -q '159\.195' "$fake/ssh.args"
}
# Without a target the script stops at once, names the setting, and starts nothing.
stops_without_a_gateway_target() {
    local status
    : > "$fake/pids.notarget"
    ( unset OPENCLAW_SSH; PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.notarget" "$fake/repo/start-xr-claw-services.sh" > "$fake/out.notarget" 2>&1 )
    status=$?
    [ "$status" = 1 ] && grep -q 'OPENCLAW_SSH' "$fake/out.notarget" && [ ! -s "$fake/pids.notarget" ]
}

# A missing model stops the script at once; the message names the installer of the XR Claw Server package, which is all a user has.
stops_without_a_model() {
    local status
    mv "$fake/home/models/ggml-silero-v5.1.2.bin" "$fake/silero.bin"
    PATH="$fake/bin:$PATH" HOME="$fake/home" "$fake/repo/start-xr-claw-services.sh" > "$fake/out.nomodel" 2>&1
    status=$?
    mv "$fake/silero.bin" "$fake/home/models/ggml-silero-v5.1.2.bin"
    [ "$status" = 1 ] && grep -q 'VAD model not found' "$fake/out.nomodel" && grep -q 'install-xr-claw-server.sh' "$fake/out.nomodel"
}

# supervised <case>: the script with short supervision times in the background, until stop_supervised.
supervised() {
    : > "$fake/pids.$1"; : > "$fake/ssh.args"; : > "$fake/multipass.args"
    PATH="$fake/bin:$PATH" HOME="$fake/home" FAKE_PIDS="$fake/pids.$1" XRCLAW_PROBE_SECONDS=1 XRCLAW_PROBE_FAILURES=2 \
        XRCLAW_RESTART_SECONDS=1 XRCLAW_SILENT_SECONDS=2 "$fake/repo/start-xr-claw-services.sh" > "$fake/out.$1" 2>&1 &
    supervised_pid=$!
}
stop_supervised() { kill -TERM "$supervised_pid"; wait "$supervised_pid" 2>/dev/null; rm -f "$fake"/silent.* "$fake/ssh_status" "$fake/vm_address"; }
# await <command...>: true as soon as the command is, within 15 s.
await() { local i; for i in $(seq 75); do "$@" && return 0; sleep 0.2; done; return 1; }
started() { [ "$(wc -l < "$fake/pids.$1")" -ge "$2" ]; }

restarts_an_exited_server() {
    local ok
    supervised exited
    await started exited 3 && kill "$(head -n 1 "$fake/pids.exited")" && await started exited 4; ok=$?
    stop_supervised
    [ $ok = 0 ] && grep -q 'exited; restarting' "$fake/out.exited" && children_gone exited
}
restarts_a_silent_server() {
    local ok
    supervised hung
    await started hung 3 && sleep 2 && : > "$fake/silent.8100" && await grep -q 'TTS server does not answer' "$fake/out.hung" &&
        await started hung 4; ok=$?
    stop_supervised
    [ $ok = 0 ] && ! grep -qE '(whisper-server|voice analysis server) (does not|exited)' "$fake/out.hung" && children_gone hung
}
waits_for_a_first_answer() {
    local ok
    : > "$fake/silent.8100"
    supervised loading
    await started loading 3 && sleep 5; ok=$?
    stop_supervised
    [ $ok = 0 ] && ! grep -q 'restarting it' "$fake/out.loading"
}
reopens_a_dropped_tunnel() {
    local ok
    supervised tunnel
    await grep -q 'BatchMode=yes.*-L 127.0.0.1:18789' "$fake/ssh.args"; ok=$?
    stop_supervised
    [ $ok = 0 ]
}
restarts_openclaw_gateway() {
    local ok
    : > "$fake/silent.18789"; echo 10.0.0.2 > "$fake/vm_address"
    OPENCLAW_SSH=test@10.0.0.2 supervised gateway
    await grep -q 'systemctl --user restart openclaw-gateway' "$fake/ssh.args"; ok=$?
    sleep 1
    stop_supervised
    [ $ok = 0 ] && ! grep -q restart "$fake/multipass.args"
}
# vm_after_ssh_status <case> <status>: a silent VM whose SSH command ends with <status>.
vm_after_ssh_status() {
    : > "$fake/silent.18789"; echo 10.0.0.2 > "$fake/vm_address"; echo "$2" > "$fake/ssh_status"
    OPENCLAW_SSH=test@10.0.0.2 supervised "$1"
    await grep -q 'systemctl' "$fake/ssh.args"
    sleep 1
    cp "$fake/multipass.args" "$fake/multipass.$1"
    stop_supervised
}
restarts_the_vm_without_ssh() { vm_after_ssh_status novm 255; grep -q '^restart .*openclaw' "$fake/multipass.novm"; }
keeps_the_vm_when_ssh_works() { vm_after_ssh_status failedunit 1; ! grep -q restart "$fake/multipass.failedunit"; }
# A restart of the VM that takes long does not hold up TERM.
stops_during_a_vm_restart() {
    local ok
    : > "$fake/silent.18789"; : > "$fake/vm_slow"; echo 10.0.0.2 > "$fake/vm_address"; echo 255 > "$fake/ssh_status"
    OPENCLAW_SSH=test@10.0.0.2 supervised slowvm
    await grep -q '^restart' "$fake/multipass.args"; ok=$?
    SECONDS=0
    stop_supervised
    rm -f "$fake/vm_slow"
    [ $ok = 0 ] && [ "$SECONDS" -lt 10 ] && children_gone slowvm
}
starts_a_recorded_stopped_vm() {
    mkdir -p "$fake/home/.xrclaw"; echo 10.0.0.2 > "$fake/home/.xrclaw/multipass-vm"; echo -- > "$fake/vm_address"
    : > "$fake/multipass.args"
    ( export OPENCLAW_SSH=test@10.0.0.2; run_until_ready stopped )
    grep -qx 'start openclaw' "$fake/multipass.args" || return 1
    : > "$fake/multipass.args"
    run_until_ready remote
    rm -f "$fake/vm_address"
    [ ! -s "$fake/multipass.args" ]
}

# Held markers (#397): ~/.xrclaw/held/gateway and ~/.xrclaw/held/vm, written by the tray when the user stops that part.
held="$fake/home/.xrclaw/held"
# hold <part>...: marks the parts held, as the tray does.
hold() { mkdir -p "$held"; local part; for part; do : > "$held/$part"; done; }
# A held Gateway is not restarted, though silent; the unheld case is restarts_openclaw_gateway.
skips_a_held_gateway() {
    local ok
    echo 10.0.0.2 > "$fake/vm_address"
    OPENCLAW_SSH=test@10.0.0.2 supervised heldgw
    await started heldgw 3; ok=$?
    hold gateway; : > "$fake/silent.18789"; : > "$fake/ssh.args"
    sleep 5
    cp "$fake/ssh.args" "$fake/ssh.heldgw"
    stop_supervised; rm -rf "$held"
    [ $ok = 0 ] && ! grep -q systemctl "$fake/ssh.heldgw"
}
# A held VM is not started or restarted, and the Gateway behind it is left alone too.
skips_a_held_vm() {
    local ok
    echo 10.0.0.2 > "$fake/vm_address"; echo 255 > "$fake/ssh_status"
    OPENCLAW_SSH=test@10.0.0.2 supervised heldvm
    await started heldvm 3; ok=$?
    hold vm; : > "$fake/silent.18789"; : > "$fake/ssh.args"; : > "$fake/multipass.args"
    sleep 5
    cp "$fake/ssh.args" "$fake/ssh.heldvm"; cp "$fake/multipass.args" "$fake/multipass.heldvm"
    stop_supervised; rm -rf "$held"
    [ $ok = 0 ] && ! grep -q systemctl "$fake/ssh.heldvm" && [ ! -s "$fake/multipass.heldvm" ]
}
# A fresh start forgets every held marker.
clears_held_markers_on_start() {
    local ok
    hold gateway vm
    supervised cleared
    await started cleared 3; ok=$?
    stop_supervised
    [ $ok = 0 ] && [ ! -e "$held/gateway" ] && [ ! -e "$held/vm" ]
}

# Wi-Fi HTTPS via Caddy (#403, ADR 0032).
wifi_mode_binds_backends_to_loopback_only() {
    : > "$fake/ssh.args"
    rm -f "$fake/whisper.wifi" "$fake/uv.wifi"
    ( export OPENCLAW_GATEWAY_TOKEN=tok-wifi-123 FAKE_WHISPER_ARGS="$fake/whisper.wifi" FAKE_UV_ARGS="$fake/uv.wifi"
      run_until_ready wifiloop --wifi ) || return 1
    grep -q -- '-L 127.0.0.1:18789:127.0.0.1:18789' "$fake/ssh.args" &&
        ! grep -q '0\.0\.0\.0' "$fake/ssh.args" &&
        grep -qx -- '--host' "$fake/whisper.wifi" &&
        grep -qx '127.0.0.1' "$fake/whisper.wifi" &&
        ! grep -q '0\.0\.0\.0' "$fake/whisper.wifi" &&
        grep -qx -- '--require-token' "$fake/uv.wifi" &&
        ! grep -q '0\.0\.0\.0' "$fake/uv.wifi"
}
wifi_mode_runs_caddy_with_tls_dir_and_routes() {
    echo 192.168.1.42 > "$fake/wifi_ip"
    rm -f "$fake/caddy.log" "$fake/Caddyfile.out"
    ( export OPENCLAW_GATEWAY_TOKEN=tok-wifi-123 FAKE_CADDY_LOG="$fake/caddy.log" FAKE_CADDYFILE="$fake/Caddyfile.out"
      run_until_ready wificaddy --wifi ) || return 1
    grep -q 'ARGS: run --config .* --adapter caddyfile' "$fake/caddy.log" &&
        grep -qx "XDG_DATA_HOME=$fake/home/.xrclaw/tls" "$fake/caddy.log" &&
        grep -qx 'XRCLAW_WHISPER_TOKEN=tok-wifi-123' "$fake/caddy.log" &&
        ! grep -q 'tok-wifi-123' "$fake/Caddyfile.out" &&
        grep -q 'https://127.0.0.1:18443, https://192.168.1.42:18443' "$fake/Caddyfile.out" &&
        grep -q 'tls internal' "$fake/Caddyfile.out" &&
        grep -q 'admin off' "$fake/Caddyfile.out" &&
        grep -q 'auto_https disable_redirects' "$fake/Caddyfile.out" &&
        grep -q 'skip_install_trust' "$fake/Caddyfile.out" &&
        grep -q 'reverse_proxy 127.0.0.1:18789' "$fake/Caddyfile.out" &&
        grep -q 'reverse_proxy 127.0.0.1:8080' "$fake/Caddyfile.out" &&
        grep -q 'reverse_proxy 127.0.0.1:8090' "$fake/Caddyfile.out" &&
        grep -q 'reverse_proxy 127.0.0.1:8100' "$fake/Caddyfile.out" &&
        grep -q 'uri strip_prefix /openclaw' "$fake/Caddyfile.out" &&
        grep -q 'uri strip_prefix /whisper' "$fake/Caddyfile.out" &&
        grep -q 'uri strip_prefix /voice' "$fake/Caddyfile.out" &&
        grep -q 'uri strip_prefix /tts' "$fake/Caddyfile.out" &&
        grep -q 'respond .*401' "$fake/Caddyfile.out" &&
        grep -q 'respond 404' "$fake/Caddyfile.out"
}
wifi_mode_respects_custom_https_port_and_tls_dir() {
    echo 192.168.1.42 > "$fake/wifi_ip"
    rm -f "$fake/caddy.custom.log" "$fake/Caddyfile.custom"
    ( export OPENCLAW_GATEWAY_TOKEN=tok-wifi-123 XRCLAW_HTTPS_PORT=28443 XRCLAW_TLS_DIR="$fake/custom-tls" \
             FAKE_CADDY_LOG="$fake/caddy.custom.log" FAKE_CADDYFILE="$fake/Caddyfile.custom"
      run_until_ready wificustom --wifi ) || return 1
    grep -qx "XDG_DATA_HOME=$fake/custom-tls" "$fake/caddy.custom.log" &&
        grep -q 'https://127.0.0.1:28443, https://192.168.1.42:28443' "$fake/Caddyfile.custom"
}
cable_mode_starts_no_caddy() {
    rm -f "$fake/caddy.cable.log"
    ( export FAKE_CADDY_LOG="$fake/caddy.cable.log"; run_until_ready cablecaddy ) && [ ! -e "$fake/caddy.cable.log" ]
}
wifi_mode_fails_without_caddy() {
    local pid status i
    mv "$fake/bin/caddy" "$fake/caddy.away"
    OPENCLAW_GATEWAY_TOKEN=tok-wifi-123 PATH="$fake/bin:/usr/bin:/bin" HOME="$fake/home" \
        "$fake/repo/start-xr-claw-services.sh" --wifi > "$fake/out.nocaddy" 2>&1 &
    pid=$!
    for i in $(seq 25); do kill -0 "$pid" 2>/dev/null || break; sleep 0.2; done
    if kill -0 "$pid" 2>/dev/null; then
        kill -TERM "$pid" 2>/dev/null; wait "$pid" 2>/dev/null
        mv "$fake/caddy.away" "$fake/bin/caddy"
        return 1
    fi
    wait "$pid"; status=$?
    mv "$fake/caddy.away" "$fake/bin/caddy"
    [ "$status" = 1 ] && grep -qi 'caddy' "$fake/out.nocaddy"
}
supervised_wifi() {
    : > "$fake/pids.$1"; : > "$fake/caddy.pids.$1"; : > "$fake/ssh.args"; : > "$fake/multipass.args"
    OPENCLAW_GATEWAY_TOKEN=tok-wifi-123 PATH="$fake/bin:$PATH" HOME="$fake/home" \
        FAKE_PIDS="$fake/pids.$1" FAKE_CADDY_PIDS="$fake/caddy.pids.$1" FAKE_CADDYFILE="$fake/Caddyfile.$1" \
        XRCLAW_PROBE_SECONDS=1 XRCLAW_PROBE_FAILURES=2 XRCLAW_RESTART_SECONDS=1 XRCLAW_SILENT_SECONDS=2 \
        "$fake/repo/start-xr-claw-services.sh" --wifi > "$fake/out.$1" 2>&1 &
    supervised_pid=$!
}
caddy_started() { [ "$(wc -l < "$fake/caddy.pids.$1")" -ge "$2" ]; }
restarts_an_exited_caddy() {
    local ok
    echo 192.168.1.42 > "$fake/wifi_ip"
    supervised_wifi caddyexit
    await caddy_started caddyexit 1 && kill "$(head -n 1 "$fake/caddy.pids.caddyexit")" && await caddy_started caddyexit 2; ok=$?
    stop_supervised
    [ $ok = 0 ] && grep -q 'Caddy exited; restarting' "$fake/out.caddyexit" && children_gone caddyexit
}
reloads_caddy_when_wifi_ip_changes() {
    local ok
    echo 192.168.1.42 > "$fake/wifi_ip"
    supervised_wifi caddyip
    await caddy_started caddyip 1 && echo 192.168.1.99 > "$fake/wifi_ip" && await caddy_started caddyip 2; ok=$?
    stop_supervised
    [ $ok = 0 ] && grep -q 'Wi-Fi IP changed' "$fake/out.caddyip" &&
        grep -q 'https://192.168.1.99:18443' "$fake/Caddyfile.caddyip" && children_gone caddyip
}
installed_copy_uses_machine_wide_paths_and_group_writable_tls() {
    local sys="$fake/sys" sys_real home2="$fake/home2" pid status i
    mkdir -p "$sys/server/tools" "$sys/config" "$sys/data" "$sys/models" "$sys/cache" "$home2"
    sys_real=$(cd "$sys" && pwd -P)
    cp "$repo/start-xr-claw-services.sh" "$sys/server/"
    cp "$repo/tools/xrclaw-paths.sh" "$repo/tools/openclaw-server-ssh.sh" "$repo/tools/unity-env.sh" "$sys/server/tools/"
    echo "ubuntu@192.0.2.5" > "$sys/config/OpenClawSsh.txt"
    echo "shared-tok-437" > "$sys/config/OpenClawToken.txt"
    : > "$sys/models/ggml-large-v3-turbo-q5_0.bin"
    : > "$sys/models/ggml-silero-v5.1.2.bin"
    echo 192.168.1.42 > "$fake/wifi_ip"
    rm -f "$fake/pids.inst" "$fake/whisper.inst" "$fake/caddy.inst" "$fake/uv.env.inst"
    env -u OPENCLAW_SSH -u OPENCLAW_GATEWAY_TOKEN -u XRCLAW_TLS_DIR \
        PATH="$fake/bin:/usr/bin:/bin" HOME="$home2" XRCLAW_SYSTEM_DIR="$sys" \
        FAKE_PIDS="$fake/pids.inst" FAKE_WHISPER_ARGS="$fake/whisper.inst" \
        FAKE_CADDY_LOG="$fake/caddy.inst" FAKE_UV_ENV="$fake/uv.env.inst" \
        "$sys/server/start-xr-claw-services.sh" --wifi > "$fake/out.inst" 2>&1 &
    pid=$!
    for i in $(seq 40); do
        grep -q 'The XR Claw Server is up' "$fake/out.inst" 2>/dev/null && break
        kill -0 "$pid" 2>/dev/null || break
        sleep 0.25
    done
    kill -TERM "$pid" 2>/dev/null; wait "$pid" 2>/dev/null
    grep -q 'The XR Claw Server is up' "$fake/out.inst" &&
        grep -qxF "$sys_real/models/ggml-large-v3-turbo-q5_0.bin" "$fake/whisper.inst" &&
        grep -qxF "$sys_real/models/ggml-silero-v5.1.2.bin" "$fake/whisper.inst" &&
        grep -qxF "XDG_DATA_HOME=$sys_real/data/tls" "$fake/caddy.inst" &&
        grep -qxF "XRCLAW_WHISPER_TOKEN=shared-tok-437" "$fake/caddy.inst" &&
        [ "$(stat -f %Lp "$sys_real/data/tls" 2>/dev/null)" = 770 ] &&
        [ "$(stat -f %Lp "$sys_real/data/tls/Caddyfile" 2>/dev/null)" = 660 ] &&
        grep -qxF "HF_HOME=$sys_real/cache/huggingface" "$fake/uv.env.inst" &&
        grep -qxF "XRCLAW_ECAPA_CACHE=$sys_real/cache/xrclaw-ecapa" "$fake/uv.env.inst" &&
        grep -qxF "UV_CACHE_DIR=$sys_real/cache/uv/cache" "$fake/uv.env.inst" &&
        grep -qxF "UV_PYTHON_INSTALL_DIR=$sys_real/cache/uv/python" "$fake/uv.env.inst" &&
        grep -qxF "XRCLAW_CONFIG_DIR=$sys_real/config" "$fake/uv.env.inst" &&
        grep -qxF "XRCLAW_DATA_DIR=$sys_real/data" "$fake/uv.env.inst" &&
        [ ! -e "$home2/.xrclaw" ]
}
dev_checkout_stays_isolated_when_machine_install_exists() {
    echo 192.168.1.42 > "$fake/wifi_ip"
    rm -f "$fake/whisper.dev" "$fake/caddy.dev"
    ( export OPENCLAW_GATEWAY_TOKEN=dev-tok XRCLAW_SYSTEM_DIR="$fake/sys" \
             FAKE_WHISPER_ARGS="$fake/whisper.dev" FAKE_CADDY_LOG="$fake/caddy.dev"
      run_until_ready devisol --wifi ) || return 1
    grep -qxF "$fake/home/models/ggml-large-v3-turbo-q5_0.bin" "$fake/whisper.dev" &&
        grep -qxF "XDG_DATA_HOME=$fake/home/.xrclaw/tls" "$fake/caddy.dev"
}

pass=0 fail=0
check() { if "$2"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1"; fi; }
check "A missing model stops the script and names install-xr-claw-server.sh" stops_without_a_model
check "TERM stops the script and its children" stops_on_term
check "Ctrl+C in a terminal stops the script and its children" stops_on_ctrl_c
check "Cable mode with --remote-browser starts the Remote Browser with Unity's adb" remote_browser_started_with_unity_adb
check "Ctrl+C stops the Remote Browser with the other children" remote_browser_started_and_stopped_on_ctrl_c
check "Cable mode without --remote-browser skips the Remote Browser" skips_without_flag
check "Wi-Fi mode does not start the Remote Browser" skips_in_wifi_mode
check "Wi-Fi mode rejects --remote-browser" rejects_remote_browser_in_wifi
check "A Remote Browser that exits blocks the ready line" no_ready_line_for_a_failed_remote_browser
check "A missing package warns and skips the Remote Browser" skips_without_package
check "A running tunnel stops a second start before it starts anything" refuses_a_second_tunnel
check "A start beside autostart is refused and names how to stop it" refuses_beside_autostart
check "--voiceprints <path> is passed to the voice analysis server" voiceprints_reach_the_voice_server
check "Without --voiceprints the voice analysis server keeps its default" no_voiceprints_by_default
check "--voiceprints without a path is a usage error" rejects_voiceprints_without_a_path
check "The tunnel goes to the gateway named by OPENCLAW_SSH" tunnels_to_the_configured_gateway
check "Without a gateway target the script stops and names the setting" stops_without_a_gateway_target
check "A server that exits is restarted" restarts_an_exited_server
check "A silent server is restarted, alone" restarts_a_silent_server
check "A server that has not answered yet gets its grace time" waits_for_a_first_answer
check "A dropped tunnel is opened again without prompts" reopens_a_dropped_tunnel
check "A silent OpenClaw Server has openclaw-gateway restarted" restarts_openclaw_gateway
check "Without SSH the Multipass VM is restarted" restarts_the_vm_without_ssh
check "A failing restart command leaves the VM alone" keeps_the_vm_when_ssh_works
check "TERM stops the script during a VM restart" stops_during_a_vm_restart
check "A stopped VM is started only when it was the SSH target" starts_a_recorded_stopped_vm
check "A held Gateway is not restarted" skips_a_held_gateway
check "A held VM is not restarted, and keeps the Gateway down" skips_a_held_vm
check "A fresh start clears the held markers" clears_held_markers_on_start
check "Wi-Fi mode binds all four backends strictly to loopback" wifi_mode_binds_backends_to_loopback_only
check "Wi-Fi mode runs Caddy with isolated TLS dir and all four routes" wifi_mode_runs_caddy_with_tls_dir_and_routes
check "Wi-Fi mode respects XRCLAW_HTTPS_PORT and XRCLAW_TLS_DIR" wifi_mode_respects_custom_https_port_and_tls_dir
check "Cable mode starts no Caddy" cable_mode_starts_no_caddy
check "Wi-Fi mode fails cleanly when Caddy is missing" wifi_mode_fails_without_caddy
check "An exited Caddy is restarted" restarts_an_exited_caddy
check "A Wi-Fi IP change regenerates the Caddyfile and restarts Caddy" reloads_caddy_when_wifi_ip_changes
check "An installed copy uses machine-wide models, config, data, caches, and 770/660 TLS" installed_copy_uses_machine_wide_paths_and_group_writable_tls
check "A dev checkout stays isolated even when a machine-wide install exists" dev_checkout_stays_isolated_when_machine_install_exists
echo "$pass passed, $fail failed"
[ $fail = 0 ]
