#!/usr/bin/env bash
# Runs xr-claw-server-package/uninstall-xr-claw-server.sh in a scratch home with stub brew, pgrep, pkill, multipass and osascript (none
# may reach the server, the tray or the VM of this Mac): it asks per group, removes only
# the files of the groups answered with y, refuses while the XR Claw Server runs, and touches nothing else in the home (#324).
# Unattended (#452) it reads no answer, removes the always-removed set and exactly the flagged groups, and prints one line per group.
#   tools/test/uninstall-xr-claw-server-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT
unset XRCLAW_TLS_DIR HF_HOME HF_HUB_CACHE XRCLAW_SYSTEM_DIR XRCLAW_LAUNCH_AGENTS_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_MODELS_DIR XRCLAW_CACHE_DIR XRCLAW_ECAPA_CACHE UV_CACHE_DIR UV_PYTHON_INSTALL_DIR

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

# fresh: a new unpacked package and a home with everything the installer and the server leave.
fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX")
    h=$d/home hub=$d/home/.cache/huggingface/hub
    mkdir -p "$d/pkg/UserSettings" "$d/bin" "$h/models" "$h/.xrclaw" "$h/.cache/xrclaw-ecapa" \
        "$hub/models--audeering--wav2vec2-large-robust-12-ft-emotion-msp-dim" "$hub/models--mlx-community--Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit" \
        "$hub/models--speechbrain--spkrec-ecapa-voxceleb" "$hub/models--other--model"
    cp "$repo/xr-claw-server-package/uninstall-xr-claw-server.sh" "$d/pkg/" 2>/dev/null
    for f in models/ggml-large-v3-turbo-q5_0.bin models/ggml-silero-v5.1.2.bin models/mine.bin .xrclaw/voiceprints.json .xrclaw/utterances.jsonl .xrclaw/multipass-vm; do echo x > "$h/$f"; done
    for f in OpenClawToken.txt OpenClawSsh.txt xrclaw.json; do echo x > "$d/pkg/UserSettings/$f"; done
    : > "$d/calls"
    printf '#!/bin/sh\necho "brew $*" >> "$CALLS"\necho "brew autoremove off: ${HOMEBREW_NO_AUTOREMOVE:-}" >> "$CALLS"\n' > "$d/bin/brew"
    # FAKE_RUNNING: a server started by hand; FAKE_AUTOSTART: one that autostart's job runs.
    printf '#!/bin/sh\ncase "$*" in *start-xr-claw-services.sh*) [ -n "${FAKE_RUNNING:-}${FAKE_AUTOSTART:-}" ] ;; *"xr-claw-autostart.sh run"*) [ -n "${FAKE_AUTOSTART:-}" ] ;; *) exit 1 ;; esac\n' > "$d/bin/pgrep"
    printf '#!/bin/sh\necho "osascript $*" >> "$CALLS"\n' > "$d/bin/osascript"
    printf '#!/bin/sh\necho "pkill $*" >> "$CALLS"\n' > "$d/bin/pkill"
    # The VM exists unless FAKE_NO_VM is set.
    printf '#!/bin/sh\n[ "$1" != info ] || exit ${FAKE_NO_VM:-0}\necho "multipass $*" >> "$CALLS"\n' > "$d/bin/multipass"
    chmod +x "$d/bin/"*
}
# run <stdin>: one answer per question, in the order models, voice and TTS models, voiceprints, settings, Homebrew.
run() {
    out=$(printf '%b' "$1" | PATH="$d/bin:/usr/bin:/bin" HOME="$h" CALLS="$d/calls" bash "$d/pkg/uninstall-xr-claw-server.sh" 2>&1); code=$?
}
gone() { [ ! -e "$h/$1" ]; }
kept() { [ -e "$h/$1" ]; }

fresh; run 'y\ny\ny\ny\ny\n'
assert "all yes: it succeeds" [ $code = 0 ]
assert "the speech-to-text models are gone" bash -c "[ ! -e '$h/models/ggml-large-v3-turbo-q5_0.bin' ] && [ ! -e '$h/models/ggml-silero-v5.1.2.bin' ]"
assert "the voice and TTS models are gone" bash -c "[ ! -e '$hub/models--audeering--wav2vec2-large-robust-12-ft-emotion-msp-dim' ] && [ ! -e '$hub/models--mlx-community--Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit' ] && [ ! -e '$hub/models--speechbrain--spkrec-ecapa-voxceleb' ] && [ ! -e '$h/.cache/xrclaw-ecapa' ]"
assert "the voiceprints and the utterance log are gone, and the empty folder" gone .xrclaw
assert "the token and the SSH target are gone" bash -c "[ ! -e '$d/pkg/UserSettings/OpenClawToken.txt' ] && [ ! -e '$d/pkg/UserSettings/OpenClawSsh.txt' ]"
assert "brew uninstalls whisper-cpp, uv and caddy" bash -c "grep -qx 'brew uninstall whisper-cpp uv caddy' '$d/calls'"
assert "... with Homebrew's autoremove off, so only the named formulae go" grep -qx 'brew autoremove off: 1' "$d/calls"
assert "a file of the user in ~/models stays" kept models/mine.bin
assert "another model in the Hugging Face cache stays" [ -d "$hub/models--other--model" ]
assert "the other file in UserSettings stays" [ -e "$d/pkg/UserSettings/xrclaw.json" ]

fresh; run 'n\nn\nn\nn\nn\n'
assert "all no: it succeeds" [ $code = 0 ]
assert "... and removes nothing" bash -c "[ -e '$h/models/ggml-silero-v5.1.2.bin' ] && [ -d '$hub/models--speechbrain--spkrec-ecapa-voxceleb' ] && [ -e '$h/.xrclaw/voiceprints.json' ] && [ -e '$d/pkg/UserSettings/OpenClawToken.txt' ]"
assert "... and runs no brew" bash -c "! grep -q . '$d/calls'"

fresh; run 'n\nn\ny\nn\nn\n'
assert "... but the VM record, which the start script wrote" [ ! -e "$h/.xrclaw/multipass-vm" ]
assert "only the voiceprints answered y: they go, the models stay" bash -c "[ ! -e '$h/.xrclaw/voiceprints.json' ] && [ -e '$h/models/ggml-silero-v5.1.2.bin' ]"

fresh; run ''
assert "no answers (end of input): nothing is removed" bash -c "[ -e '$h/models/ggml-silero-v5.1.2.bin' ] && [ -e '$h/.xrclaw/voiceprints.json' ]"

# Autostart of this folder is switched off; another folder's stays.
autostart() {
    mkdir -p "$h/Library/LaunchAgents"
    echo "<string>$1/xr-claw-autostart.sh</string>" > "$h/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist"
    printf '#!/bin/sh\necho "autostart $*" >> "$CALLS"\n' > "$d/pkg/xr-claw-autostart.sh"; chmod +x "$d/pkg/xr-claw-autostart.sh"
}
fresh; autostart "$(cd "$d/pkg" && pwd -P)"; run ''
assert "this folder's autostart is switched off" grep -qx 'autostart disable' "$d/calls"
fresh; mkdir "$d/pkg/XR Claw.app"; run ''
assert "with XR Claw.app, its Login Item is removed" grep -q 'delete (every login item whose name is "XR Claw")' "$d/calls"
fresh; run ''
assert "without XR Claw.app, no Login Item is touched" bash -c "! grep -q osascript '$d/calls'"
record() { printf '%s\n' v1.2.3 "$1" "/Applications/XR Claw.app" > "$h/.xrclaw/install"; }
fresh; record "$(cd "$d/pkg" && pwd -P)"; run ''
assert "installed by the XR Claw Installer into this folder, its Login Item is removed" grep -q 'delete (every login item whose name is "XR Claw")' "$d/calls"
fresh; record /elsewhere; run ''
assert "installed into another folder, the Login Item stays" bash -c "! grep -q osascript '$d/calls'"
fresh; autostart /elsewhere; run ''
assert "another folder's autostart stays" bash -c "! grep -q autostart '$d/calls'"

# The certificate authority of Wi-Fi mode: its own question, after the voiceprints.
tls() { mkdir -p "$h/.xrclaw/tls/caddy/pki" "$h/.xrclaw/tls/config"; echo x > "$h/.xrclaw/tls/Caddyfile"; }
fresh; tls; run 'n\nn\nn\ny\nn\nn\n'
assert "TLS data answered y: it goes, the rest stays" bash -c "[ ! -e '$h/.xrclaw/tls' ] && [ -e '$h/.xrclaw/voiceprints.json' ]"
fresh; tls; run 'n\nn\nn\nn\nn\nn\n'
assert "TLS data answered n: it stays" [ -e "$h/.xrclaw/tls/Caddyfile" ]
fresh; tls; run 'y\ny\ny\ny\ny\ny\n'
assert "with everything answered y, ~/.xrclaw is gone" gone .xrclaw

# Installed by the XR Claw Installer into this folder (#412): SSH access, headset app, app, install folder and the VM, each asked.
# The answers: models, voice and TTS models, voiceprints, settings, Homebrew, headset, SSH, VM, app, folder.
installed() {
    folder=$(cd "$d/pkg" && pwd -P) app="$d/Applications/XR Claw.app"
    mkdir -p "$app/Contents" "$h/.ssh"
    printf '%s\n' v1.2.3 "$folder" "$app" > "$h/.xrclaw/install"
    printf '#!/bin/sh\necho "autostart $*" >> "$CALLS"\n' > "$d/pkg/xr-claw-autostart.sh"; chmod +x "$d/pkg/xr-claw-autostart.sh"
    echo 'echo "headset-uninstall $*" >> "$CALLS"; exit ${FAKE_HEADSET_EXIT:-0}' > "$d/pkg/uninstall-xr-claw-headset.sh"
    echo PRIVATE > "$h/.ssh/xrclaw_ed25519"; echo PUBLIC > "$h/.ssh/xrclaw_ed25519.pub"; echo other > "$h/.ssh/id_ed25519"
    printf '%s\n' "Host example" "    User me" "# XR Claw Installer: begin" "Host 192.0.2.5" "    IdentityFile ~/.ssh/xrclaw_ed25519" \
        "# XR Claw Installer: end" > "$h/.ssh/config"
    printf '%s\n' "example ssh-ed25519 OTHER" "192.0.2.5 ssh-ed25519 VMHOSTKEY root@openclaw xrclaw-installer" > "$h/.ssh/known_hosts"
}
called() { grep -q -- "$1" "$d/calls"; }
no='n\nn\nn\nn\nn\n'
fresh; installed; run "${no}y\ny\ny\ny\ny\n"
assert "an install, all yes: it succeeds" [ $code = 0 ]
assert "... the XR Claw Tray is quit" called '^pkill -x xr-claw-tray$'
assert "... the XR Claw client is removed from the headset by its uninstall script" called '^headset-uninstall $'
assert "... XR Claw's SSH key is gone, another key stays" bash -c "[ ! -e '$h/.ssh/xrclaw_ed25519' ] && [ ! -e '$h/.ssh/xrclaw_ed25519.pub' ] && [ -e '$h/.ssh/id_ed25519' ]"
assert "... its entry in ~/.ssh/config, the others stay" [ "$(cat "$h/.ssh/config")" = "Host example
    User me" ]
assert "... and in known_hosts" [ "$(cat "$h/.ssh/known_hosts")" = "example ssh-ed25519 OTHER" ]
assert "... the VM is deleted" called '^multipass delete --purge openclaw$'
assert "... the app" [ ! -e "$app" ]
assert "... the install folder and its record" bash -c "[ ! -e '$folder' ] && [ ! -e '$h/.xrclaw/install' ]"
fresh; installed; run "${no}n\nn\nn\nn\nn\n"
assert "an install, all no: nothing goes" bash -c "[ -e '$h/.ssh/xrclaw_ed25519' ] && [ -e '$h/.xrclaw/install' ] && [ -e '$app' ] && [ -e '$folder/uninstall-xr-claw-server.sh' ] && ! grep -qE '^multipass delete|^headset-uninstall' '$d/calls'"
fresh; installed; run "${no}n\ny\n\ny\ny\n"
assert "Enter at the VM question keeps the VM, whatever else is answered y" bash -c "! grep -q '^multipass delete' '$d/calls' && [ ! -e '$folder' ]"
fresh; installed; run ''
assert "end of input: the VM and the install stay" bash -c "! grep -q '^multipass delete' '$d/calls' && [ -e '$folder' ]"
fresh; installed; FAKE_NO_VM=1 run "${no}n\nn\ny\ny\n"
assert "without a VM there is no VM question" bash -c "[ ! -e '$folder' ] && ! grep -q 'virtual machine' <<< \"$out\""
fresh; installed; FAKE_HEADSET_EXIT=1 run "${no}y\nn\nn\nn\nn\n"
assert "no headset connected: it says so and goes on" bash -c "[ $code = 0 ] && grep -q 'The headset still has the XR Claw client' <<< \"$out\""
# A package folder beside an install elsewhere: none of the install's groups.
fresh; installed; printf '%s\n' v1.2.3 /elsewhere "$app" > "$h/.xrclaw/install"; run "${no}y\ny\ny\ny\ny\n"
assert "a folder that the record does not name: SSH key, VM, app and record are left alone" bash -c "[ -e '$h/.ssh/xrclaw_ed25519' ] && [ -e '$app' ] && [ -e '$h/.xrclaw/install' ] && [ -e '$folder' ] && ! grep -qE '^multipass delete|^pkill' '$d/calls'"

fresh; FAKE_RUNNING=1 run 'y\ny\ny\ny\ny\n'
assert "while the server runs, it stops" [ $code != 0 ]
assert "... and removes nothing" kept models/ggml-silero-v5.1.2.bin
fresh; installed; FAKE_RUNNING=1 run "${no}y\ny\ny\ny\ny\n"
assert "an install while a server started by hand runs: it stops before it changes anything" bash -c "[ $code != 0 ] && ! grep -q . '$d/calls' && [ -e '$app' ]"
fresh; installed; FAKE_AUTOSTART=1 run "${no}n\nn\nn\nn\nn\n"
assert "an install while autostart's server runs: it goes on" [ $code = 0 ]

# --- Machine-wide installation (#416, #439) -------------------------------------------------------------------------
machine_wide() {
    d=$(mktemp -d "$scratch/mw.XXXXXX")
    h=$d/admin-home
    other=$d/other-account-home
    sys=$d/system/XRClaw
    la=$d/Library/LaunchAgents
    app="$d/Applications/XR Claw.app"
    mkdir -p "$d/bin" "$h/.ssh" "$other/.ssh" "$app/Contents" "$la" \
        "$sys/server/tools" "$sys/config" "$sys/data/tls/caddy/pki" "$sys/data/tls/config" "$sys/data/held" \
        "$sys/models" "$sys/cache/huggingface/hub/models--audeering--wav2vec2-large-robust-12-ft-emotion-msp-dim" \
        "$sys/cache/xrclaw-ecapa" "$sys/cache/uv/cache" "$sys/cache/uv/python"
    cp "$repo/xr-claw-server-package/uninstall-xr-claw-server.sh" "$sys/server/"
    cp "$repo/tools/xrclaw-paths.sh" "$sys/server/tools/"
    printf '%s\n' v1.2.3 "$(cd "$sys/server" && pwd -P)" "$app" > "$sys/install"
    echo '<plist/>' > "$sys/server/de.haw-kiel.xrclaw-server.plist"
    echo '<plist/>' > "$la/de.haw-kiel.xr-claw-tray.plist"
    printf '#!/bin/sh\necho "autostart $*" >> "$CALLS"\n[ -z "${SUDO_UID:-}" ] || echo "autostart for uid $SUDO_UID" >> "$CALLS"\n' > "$sys/server/xr-claw-autostart.sh"
    chmod +x "$sys/server/xr-claw-autostart.sh"
    echo 'echo "headset-uninstall $*" >> "$CALLS"; exit ${FAKE_HEADSET_EXIT:-0}' > "$sys/server/uninstall-xr-claw-headset.sh"
    echo x > "$sys/models/ggml-large-v3-turbo-q5_0.bin"
    echo x > "$sys/models/ggml-silero-v5.1.2.bin"
    echo x > "$sys/cache/xrclaw-ecapa/model"
    echo x > "$sys/cache/uv/cache/pkg"
    echo x > "$sys/data/voiceprints.json"
    echo x > "$sys/data/utterances.jsonl"
    echo x > "$sys/data/xrclaw-server.log"
    echo x > "$sys/data/multipass-vm"
    echo x > "$sys/data/tls/Caddyfile"
    echo x > "$sys/config/OpenClawToken.txt"
    echo x > "$sys/config/OpenClawSsh.txt"
    echo secret > "$sys/config/multipass-passphrase"
    echo PRIVATE > "$h/.ssh/xrclaw_ed25519"; echo PUBLIC > "$h/.ssh/xrclaw_ed25519.pub"; echo keep > "$h/.ssh/id_ed25519"
    printf '%s\n' "Host example" "    User admin" "# XR Claw Installer: begin" "Host 192.0.2.5" "    IdentityFile ~/.ssh/xrclaw_ed25519" \
        "# XR Claw Installer: end" > "$h/.ssh/config"
    printf '%s\n' "example ssh-ed25519 OTHER" "192.0.2.5 ssh-ed25519 VMHOSTKEY root@openclaw xrclaw-installer" > "$h/.ssh/known_hosts"
    # Second macOS account's home: must never be modified or deleted by uninstall.
    echo OTHER_PRIVATE > "$other/.ssh/xrclaw_ed25519"
    echo OTHER_PUBLIC > "$other/.ssh/xrclaw_ed25519.pub"
    printf '%s\n' "# XR Claw Installer: begin" "Host 192.0.2.5" "# XR Claw Installer: end" > "$other/.ssh/config"
    : > "$d/calls"
    printf '#!/bin/sh\necho "brew $*" >> "$CALLS"\necho "brew autoremove off: ${HOMEBREW_NO_AUTOREMOVE:-}" >> "$CALLS"\n' > "$d/bin/brew"
    # FAKE_RUNNING: a server started by hand; FAKE_AUTOSTART: one that autostart's job runs.
    printf '#!/bin/sh\ncase "$*" in *start-xr-claw-services.sh*) [ -n "${FAKE_RUNNING:-}${FAKE_AUTOSTART:-}" ] ;; *"xr-claw-autostart.sh run"*) [ -n "${FAKE_AUTOSTART:-}" ] ;; *) exit 1 ;; esac\n' > "$d/bin/pgrep"
    printf '#!/bin/sh\necho "osascript $*" >> "$CALLS"\nexit ${FAKE_OSASCRIPT_EXIT:-0}\n' > "$d/bin/osascript"
    printf '#!/bin/sh\necho "pkill $*" >> "$CALLS"\n' > "$d/bin/pkill"
    printf '#!/bin/sh\necho "launchctl $*" >> "$CALLS"\n' > "$d/bin/launchctl"
    printf '#!/bin/sh\n[ "$1" != info ] || exit ${FAKE_NO_VM:-0}\necho "multipass $*" >> "$CALLS"\n' > "$d/bin/multipass"
    printf '#!/bin/sh\ncase "$1" in -u) if [ -n "${2:-}" ]; then echo "${FAKE_USER_UID:-502}"; else echo "${FAKE_UID:-501}"; fi ;; -Gn) echo "${FAKE_GROUPS:-staff everyone admin}" ;; *) /usr/bin/id "$@" ;; esac\n' > "$d/bin/id"
    # sudo -u <user> -H <cmd...> runs <cmd> after noting the user; plain sudo runs its command.
    # Like the real one, sudo -u does not pass the caller's environment on.
    printf '#!/bin/sh\necho "sudo $*" >> "$CALLS"\n[ "$1" != -u ] || { echo "as $2" >> "$CALLS"; shift 3; exec env -i PATH="$PATH" CALLS="$CALLS" "$@"; }\nexec "$@"\n' > "$d/bin/sudo"
    printf '#!/bin/sh\necho "NFSHomeDirectory: $FAKE_USER_HOME"\n' > "$d/bin/dscl"
    # The firewall has a rule for caddy.
    printf '#!/bin/sh\n' > "$d/bin/caddy"
    printf '#!/bin/sh\ncase "$1" in --listapps) printf "ALF: total number of apps = 1\\n\\n1 : %%s\\n \\t( Allow incoming connections )\\n" "$(realpath "$(command -v caddy)")" ;; *) echo "firewall $*" >> "$CALLS"; exit ${FAKE_FIREWALL_EXIT:-0} ;; esac\n' > "$d/bin/socketfilterfw"
    chmod +x "$d/bin/"*
}
run_mw() {
    out=$(printf '%b' "$1" | PATH="$d/bin:/usr/bin:/bin" HOME="$h" CALLS="$d/calls" \
        XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$la" XRCLAW_FIREWALL="$d/bin/socketfilterfw" \
        bash "$sys/server/uninstall-xr-claw-server.sh" 2>&1); code=$?
}
# run_un <args...>: unattended; every answer on stdin would be y, $out is stdout only (stderr in $d/err).
run_un() {
    out=$(printf '%b' 'y\ny\ny\ny\ny\ny\ny\ny\ny\ny\ny\n' | PATH="$d/bin:/usr/bin:/bin" HOME="$h" CALLS="$d/calls" FAKE_USER_HOME="$h" \
        XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$la" XRCLAW_FIREWALL="$d/bin/socketfilterfw" \
        bash "$sys/server/uninstall-xr-claw-server.sh" "$@" 2> "$d/err"); code=$?
}

# Answers: models, cache, data, tls, config, brew, headset, ssh, vm, app, server+record
machine_wide; run_mw 'y\ny\ny\ny\ny\ny\ny\ny\ny\ny\ny\n'
assert "machine-wide all yes: succeeds" [ $code = 0 ]
assert "... disables shared server autostart" called '^autostart disable$'
assert "... removes machine-wide tray LaunchAgent" [ ! -e "$la/de.haw-kiel.xr-claw-tray.plist" ]
assert "... does not use System Events osascript in machine-wide mode" bash -c "! grep -q 'System Events' '$d/calls'"
assert "... removes models, cache, data, tls, config, server, install record, and empty system root" [ ! -e "$sys" ]
assert "... removes XR Claw.app" [ ! -e "$app" ]
assert "... removes running admin SSH key and marked config/known_hosts blocks" bash -c "[ ! -e '$h/.ssh/xrclaw_ed25519' ] && [ ! -e '$h/.ssh/xrclaw_ed25519.pub' ] && [ -e '$h/.ssh/id_ed25519' ] && [ \"\$(cat '$h/.ssh/config')\" = 'Host example
    User admin' ] && [ \"\$(cat '$h/.ssh/known_hosts')\" = 'example ssh-ed25519 OTHER' ]"
assert "... leaves other macOS account home untouched" bash -c "[ -e '$other/.ssh/xrclaw_ed25519' ] && [ -e '$other/.ssh/xrclaw_ed25519.pub' ] && grep -q 'XR Claw Installer: begin' '$other/.ssh/config'"
assert "... prints note about per-account SSH keys in other macOS accounts" grep -q 'xrclaw_ed25519' <<< "$out"

# Machine-wide all no: tray LaunchAgent and server autostart are switched off, but all per-group files stay.
machine_wide; run_mw 'n\nn\nn\nn\nn\nn\nn\nn\nn\nn\nn\n'
assert "machine-wide all no: succeeds" [ $code = 0 ]
assert "... keeps models, cache, data, tls, config, server, install record, app, and SSH key" bash -c "[ -e '$sys/models/ggml-large-v3-turbo-q5_0.bin' ] && [ -e '$sys/cache/uv/cache/pkg' ] && [ -e '$sys/data/voiceprints.json' ] && [ -e '$sys/data/tls/Caddyfile' ] && [ -e '$sys/config/multipass-passphrase' ] && [ -e '$sys/server/uninstall-xr-claw-server.sh' ] && [ -e '$sys/install' ] && [ -e '$app' ] && [ -e '$h/.ssh/xrclaw_ed25519' ]"

# Machine-wide selective: delete models (1), config (5), server+record (11); keep cache (2), data (3), tls (4), app (10).
machine_wide; run_mw 'y\nn\nn\nn\ny\nn\nn\nn\nn\nn\ny\n'
assert "machine-wide selective: succeeds" [ $code = 0 ]
assert "... removes selected groups (models, config, server, install record)" bash -c "[ ! -e '$sys/models' ] && [ ! -e '$sys/config' ] && [ ! -e '$sys/server' ] && [ ! -e '$sys/install' ]"
assert "... keeps unselected groups (cache, data, tls, app, SSH key) and non-empty system root" bash -c "[ -d '$sys' ] && [ -e '$sys/cache/uv/cache/pkg' ] && [ -e '$sys/data/voiceprints.json' ] && [ -e '$sys/data/tls/Caddyfile' ] && [ -e '$app' ] && [ -e '$h/.ssh/xrclaw_ed25519' ]"

# Machine-wide non-admin refusal: refuses cleanly without changing anything.
machine_wide; FAKE_UID=502 FAKE_GROUPS='staff everyone' run_mw 'y\ny\ny\ny\ny\ny\ny\ny\ny\ny\ny\n'
assert "machine-wide non-admin: refuses" [ $code != 0 ]
assert "... says administrator privileges are required" grep -qi 'administrator' <<< "$out"
assert "... leaves machine-wide install and tray LaunchAgent untouched" bash -c "[ -e '$la/de.haw-kiel.xr-claw-tray.plist' ] && [ -e '$sys/server/de.haw-kiel.xrclaw-server.plist' ] && [ -e '$sys/models/ggml-large-v3-turbo-q5_0.bin' ] && [ -e '$sys/install' ]"

# Machine-wide under sudo: boots out both server and tray LaunchAgents in gui/$SUDO_UID as well as gui/$(id -u).
machine_wide; FAKE_UID=0 SUDO_UID=501 run_mw 'n\nn\nn\nn\nn\nn\nn\nn\nn\nn\nn\n'
assert "machine-wide under sudo: succeeds" [ $code = 0 ]
assert "... boots out server LaunchAgent in gui/SUDO_UID" called '^launchctl bootout gui/501/de\.haw-kiel\.xrclaw-server$'
assert "... boots out tray LaunchAgent in gui/SUDO_UID" called '^launchctl bootout gui/501/de\.haw-kiel\.xr-claw-tray$'

# --- Unattended (#452): the XR Claw Tray runs it as root behind one administrator dialog ---------------------------------
always_gone() {
    [ ! -e "$app" ] && [ ! -e "$sys/server" ] && [ ! -e "$sys/install" ] && [ ! -e "$la/de.haw-kiel.xr-claw-tray.plist" ] &&
        [ ! -e "$sys/data/tls" ] && [ ! -e "$sys/config" ] && [ ! -e "$sys/data/multipass-vm" ] &&
        [ ! -e "$h/.ssh/xrclaw_ed25519" ] && [ "$(cat "$h/.ssh/config")" = "Host example
    User admin" ] && [ "$(cat "$h/.ssh/known_hosts")" = 'example ssh-ed25519 OTHER' ] && [ -e "$h/.ssh/id_ed25519" ]
}
voiceprints_kept() { [ -e "$sys/data/voiceprints.json" ] && [ -e "$sys/data/utterances.jsonl" ] && [ -e "$sys/data/xrclaw-server.log" ]; }
models_kept() { [ -e "$sys/models/ggml-large-v3-turbo-q5_0.bin" ] && [ -e "$sys/cache/xrclaw-ecapa/model" ] && [ -d "$sys/cache/huggingface/hub/models--audeering--wav2vec2-large-robust-12-ft-emotion-msp-dim" ]; }
vm_kept() { ! called '^multipass delete'; }
brew_kept() { ! called '^brew uninstall'; }

machine_wide; run_un --unattended
assert "unattended, no flags: succeeds" [ $code = 0 ]
assert "... removes the always-removed set" always_gone
assert "... switches autostart off and removes the firewall rule for caddy" bash -c "grep -q '^autostart disable$' '$d/calls' && grep -q '^firewall --remove .*/bin/caddy$' '$d/calls'"
assert "... keeps voiceprints and logs, without reading the y answers" voiceprints_kept
assert "... keeps the speech models" models_kept
assert "... keeps the VM" vm_kept
assert "... keeps whisper-cpp, uv and caddy" brew_kept
assert "... never calls the headset uninstaller" bash -c "! grep -q '^headset-uninstall' '$d/calls'"
assert "... prints one line per group, all kept" [ "$out" = "kept: Voiceprints and logs
kept: Speech models
kept: The VM, with Momo's memory
kept: whisper-cpp, uv and caddy" ]
assert "... leaves other macOS accounts alone" [ -e "$other/.ssh/xrclaw_ed25519" ]
machine_wide; mkdir -p "$h/.xrclaw/held"; : > "$h/.xrclaw/held/vm"; echo x > "$h/.xrclaw/voiceprints.json"; FAKE_UID=0 run_un --unattended --user alice
assert "unattended: the held markers of the account go" [ ! -e "$h/.xrclaw/held" ]
assert "... its older data in ~/.xrclaw stays" [ -e "$h/.xrclaw/voiceprints.json" ]

for flag in --voiceprints --speech-models --vm --homebrew; do
    machine_wide; run_un --unattended "$flag"
    assert "unattended $flag: succeeds" [ $code = 0 ]
    assert "... removes the always-removed set" always_gone
    case $flag in
        --voiceprints) assert "... removes voiceprints and logs, keeps the other data" bash -c "[ ! -e '$sys/data/voiceprints.json' ] && [ ! -e '$sys/data/utterances.jsonl' ] && [ ! -e '$sys/data/xrclaw-server.log' ]"
            others() { models_kept && vm_kept && brew_kept; } ;;
        --speech-models) assert "... removes the speech models" bash -c "[ ! -e '$sys/models' ] && [ ! -e '$sys/cache' ]"
            others() { voiceprints_kept && vm_kept && brew_kept; } ;;
        --vm) assert "... deletes the VM" called '^multipass delete --purge openclaw$'
            others() { voiceprints_kept && models_kept && brew_kept; } ;;
        --homebrew) assert "... uninstalls whisper-cpp, uv and caddy" called '^brew uninstall whisper-cpp uv caddy$'
            others() { voiceprints_kept && models_kept && vm_kept; } ;;
    esac
    assert "... and nothing of the other groups" others
done
assert "... its line says removed, the others kept" [ "$out" = "kept: Voiceprints and logs
kept: Speech models
kept: The VM, with Momo's memory
removed: whisper-cpp, uv and caddy" ]

machine_wide; run_un --unattended --voiceprints --speech-models --vm --homebrew
assert "unattended, all flags: succeeds and everything goes" bash -c "[ $code = 0 ] && [ ! -e '$sys' ] && [ ! -e '$app' ]"
assert "... every line says removed" [ "$out" = "removed: Voiceprints and logs
removed: Speech models
removed: The VM, with Momo's memory
removed: whisper-cpp, uv and caddy" ]

machine_wide; printf '#!/bin/sh\necho "brew $*" >> "$CALLS"; exit 1\n' > "$d/bin/brew"; run_un --unattended --homebrew
assert "unattended, brew fails: it says so and fails" bash -c "[ $code != 0 ] && grep -qx 'failed: whisper-cpp, uv and caddy' <<< \"\$1\"" _ "$out"

# As root (from the tray's administrator dialog), the VM and Homebrew run as the given account; its SSH key goes.
machine_wide; FAKE_UID=0 run_un --unattended --user alice --vm --homebrew
assert "unattended as root with --user: succeeds" [ $code = 0 ]
assert "... deletes the VM as that account" bash -c "grep -A1 -x 'sudo -u alice -H multipass delete --purge openclaw' '$d/calls' | grep -qx 'as alice'"
assert "... uninstalls whisper-cpp, uv and caddy as that account" bash -c "grep -A1 -E '^sudo -u alice -H .*brew uninstall whisper-cpp uv caddy$' '$d/calls' | grep -qx 'as alice'"
assert "... with Homebrew's autoremove off" grep -qx 'brew autoremove off: 1' "$d/calls"
assert "... removes that account's SSH key" [ ! -e "$h/.ssh/xrclaw_ed25519" ]
machine_wide; FAKE_UID=0 run_un --unattended --vm
assert "unattended as root without a user: refuses and changes nothing" bash -c "[ $code != 0 ] && grep -q -- '--user' '$d/err' && [ -e '$sys/install' ] && [ -e '$app' ] && ! grep -q . '$d/calls'"
assert "... and says why on standard output, for the result dialog" grep -q '^failed: .*--user' <<< "$out"
machine_wide; FAKE_UID=0 SUDO_USER=bob run_un --unattended --vm
assert "unattended under sudo: the account that ran sudo" called '^as bob$'

# From Terminal, a running XR Claw Tray of the account quits; the tray that runs it (--from-tray) shows the result and quits itself.
quit_tray='osascript -e if application "XR Claw" is running then quit application "XR Claw"'
machine_wide; FAKE_UID=0 run_un --unattended --user alice
assert "unattended from Terminal: the XR Claw Tray of --user quits" bash -c "grep -A1 -xF 'sudo -u alice -H $quit_tray' '$d/calls' | grep -qx 'as alice'"
machine_wide; FAKE_UID=0 run_un --unattended --from-tray --user alice
assert "unattended from the tray: the tray is left running, which shows the result and quits" bash -c "[ $code = 0 ] && ! grep -qE '^osascript|^pkill' '$d/calls'"
machine_wide; FAKE_OSASCRIPT_EXIT=1 run_un --unattended
assert "the tray does not answer: the process inside the app is killed" called "^pkill -f -- ^$app/Contents/MacOS/$"
machine_wide; FAKE_UID=0 SUDO_USER=bob run_mw 'n\nn\nn\nn\nn\nn\nn\nn\nn\nn\nn\n'
assert "interactive under sudo: the XR Claw Tray of the account that ran sudo quits" bash -c "grep -A1 -xF 'sudo -u bob -H $quit_tray' '$d/calls' | grep -qx 'as bob'"
machine_wide; run_mw 'n\nn\nn\nn\nn\nn\nn\nn\nn\nn\nn\n'
assert "interactive: the XR Claw Tray of this account quits" called "^$quit_tray$"
machine_wide; run_un --from-tray
assert "--from-tray without --unattended: refuses" bash -c "[ $code != 0 ] && [ -e '$sys/install' ]"

# Root without SUDO_UID (the tray's administrator dialog): every per-user launchd step targets the --user account's domain.
machine_wide; FAKE_UID=0 FAKE_USER_UID=502 run_un --unattended --user alice
assert "unattended as root with --user: boots out the server job in that account's domain" called '^launchctl bootout gui/502/de\.haw-kiel\.xrclaw-server$'
assert "... and the tray job" called '^launchctl bootout gui/502/de\.haw-kiel\.xr-claw-tray$'
assert "... switches autostart off for that account" called '^autostart for uid 502$'
assert "... and never targets root's domain" bash -c "! grep -q 'gui/0/' '$d/calls'"

# Story 25: a server started by hand fails the uninstall before anything is changed, with a reason the tray shows.
machine_wide; FAKE_RUNNING=1 FAKE_UID=0 run_un --unattended --user alice --vm
assert "unattended while a server started by hand runs: fails and changes nothing" bash -c "[ $code != 0 ] && ! grep -q . '$d/calls' && [ -e '$sys/install' ] && [ -e '$app' ] && [ -e '$la/de.haw-kiel.xr-claw-tray.plist' ] && [ -e '$sys/server/de.haw-kiel.xrclaw-server.plist' ]"
assert "... and says why on standard output" grep -qi '^failed: .*started by hand' <<< "$out"
machine_wide; FAKE_RUNNING=1 run_mw 'y\ny\ny\ny\ny\ny\ny\ny\ny\ny\ny\n'
assert "interactive machine-wide while a server started by hand runs: fails and changes nothing" bash -c "[ $code != 0 ] && ! grep -q . '$d/calls' && [ -e '$la/de.haw-kiel.xr-claw-tray.plist' ]"

# Story 32: a failure in the always-removed set is named on standard output too.
machine_wide; FAKE_FIREWALL_EXIT=1 run_un --unattended
assert "unattended, the firewall rule stays: fails and names it" bash -c "[ $code != 0 ] && grep -qx 'failed: the firewall rule for caddy' <<< \"\$1\"" _ "$out"
machine_wide; chmod 555 "$h/.ssh"; run_un --unattended; chmod 755 "$h/.ssh"
assert "unattended, the SSH key stays: fails and names it" bash -c "[ $code != 0 ] && grep -qx 'failed: $h/.ssh/xrclaw_ed25519' <<< \"\$1\"" _ "$out"

machine_wide; run_un --vm
assert "a group flag without --unattended: refuses and changes nothing" bash -c "[ $code != 0 ] && [ -e '$sys/install' ] && ! grep -q . '$d/calls'"
fresh; out=$(PATH="$d/bin:/usr/bin:/bin" HOME="$h" CALLS="$d/calls" bash "$d/pkg/uninstall-xr-claw-server.sh" --unattended < /dev/null 2>&1); code=$?
assert "unattended outside a machine-wide installation: refuses and changes nothing" bash -c "[ $code != 0 ] && [ -e '$h/.xrclaw/voiceprints.json' ]"
# Under sudo, Homebrew refuses root and root is not signed in to Multipass: both run as the account that called sudo.
machine_wide; printf '#!/bin/sh\necho "sudo $*" >> "$CALLS"\nshift 3; exec "$@"\n' > "$d/bin/sudo"; chmod +x "$d/bin/sudo"
FAKE_UID=0 SUDO_UID=501 SUDO_USER=alice run_mw 'n\nn\nn\nn\nn\ny\nn\nn\ny\nn\nn\n'
assert "under sudo: Homebrew runs as the account that called sudo" called '^sudo -u alice -H env HOMEBREW_NO_AUTOREMOVE=1 brew uninstall whisper-cpp uv caddy$'
assert "... and so does Multipass, which asks about and deletes the VM" bash -c "grep -qx 'sudo -u alice -H multipass info openclaw' '$d/calls' && grep -qx 'multipass delete --purge openclaw' '$d/calls'"

echo "$pass passed, $fail failed"
[ $fail = 0 ]
