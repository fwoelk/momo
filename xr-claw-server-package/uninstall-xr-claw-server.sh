#!/usr/bin/env bash
# Removes what install-xr-claw-server.sh and the XR Claw Server left on this Mac (#324, #416, #439). It asks per group and removes only
# files it names: the models of the XR Claw Server, your voiceprints, the certificate authority of Wi-Fi mode, the settings
# and, if you agree, whisper-cpp, uv and caddy. It switches this folder's autostart off. Stop a server started by hand first.
# In a machine-wide install ($XRCLAW_SYSTEM_DIR/server) or an install folder recorded by the XR Claw Installer (#412), it also
# asks about the XR Claw client on a headset, the running account's SSH access to the virtual machine, the virtual machine itself
# (no, unless you say yes), XR Claw.app, and the install folder with its record. Other macOS accounts' home directories are never
# touched. In any other folder it does not delete the folder: the last line says how.
#
# Unattended (#452, machine-wide only; the XR Claw Tray runs it as root behind one administrator dialog): it asks nothing and
# never touches a headset. It always removes the app, the program files, autostart, caddy's firewall rule, the installation
# record, the certificate authority of Wi-Fi mode, the OpenClaw Server's token, SSH target and passphrase, and the user's XR Claw SSH
# key; of the four optional groups exactly the flagged ones. --user names the macOS account that installed XR Claw (default: the
# one that ran sudo): the VM and Homebrew parts run as that account, its launchd jobs are stopped, its SSH key and held markers
# go, and its running XR Claw Tray quits; with --from-tray (the tray is the caller) the tray stays, shows the result and quits.
# Homebrew removes only the named formulae (no autoremove). Standard output is one line per optional group, "removed: <group>",
# "kept: <group>" or "failed: <group>", and a "failed: <item>" line for each item of the always-removed set that stays and for
# the reason it stopped before changing anything; the files it removes go to standard error, and the exit status is 0 only
# when all went.
#
#   ./uninstall-xr-claw-server.sh
#   sudo ./uninstall-xr-claw-server.sh --unattended [--from-tray] [--user <name>] [--voiceprints] [--speech-models] [--vm] [--homebrew]
set -uo pipefail
cd "$(dirname "$0")"

# Unattended, the reason is also a line of standard output, which the XR Claw Tray's result dialog shows.
die() { [ -z "${unattended:-}" ] || echo "failed: $*"; echo "uninstall-xr-claw-server.sh: $*" >&2; exit 1; }
usage="usage: ./uninstall-xr-claw-server.sh [--unattended [--from-tray] [--user <name>] [--voiceprints] [--speech-models] [--vm] [--homebrew]]"
unattended= from_tray= user= with_voiceprints= with_models= with_vm= with_brew=
while [ $# -gt 0 ]; do
    case $1 in
        --unattended) unattended=1 ;;
        --from-tray) from_tray=1 ;;
        --user) [ $# -ge 2 ] || die "$usage"; user=$2; shift ;;
        --voiceprints) with_voiceprints=1 ;;
        --speech-models) with_models=1 ;;
        --vm) with_vm=1 ;;
        --homebrew) with_brew=1 ;;
        *) die "$usage" ;;
    esac
    shift
done
[ -n "$unattended" ] || [ -z "$from_tray$user$with_voiceprints$with_models$with_vm$with_brew" ] || die "$usage"
# sudo's PATH lacks Homebrew's folders, where brew and adb are.
PATH="$PATH:/opt/homebrew/bin:/usr/local/bin"
# as_caller <cmd...>: under sudo, as the account that called it: Homebrew refuses root, and root is not signed in to Multipass.
as_caller() {
    if [ "$(id -u)" = 0 ] && [ -n "${SUDO_USER:-}" ]; then sudo -u "$SUDO_USER" -H "$@"; else "$@"; fi
}

if [ -f tools/xrclaw-paths.sh ]; then
    XRCLAW_APP_ROOT="$(pwd -P)" . tools/xrclaw-paths.sh
fi

# installed: installed by the XR Claw Installer (machine-wide or legacy install record); app: the XR Claw.app it recorded.
installed= app=
if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    if [ "$(id -u)" != 0 ]; then
        case " $(id -Gn) " in
            *" admin "*) ;;
            *) die "uninstalling a machine-wide XR Claw installation requires administrator privileges." ;;
        esac
    fi
    installed=1
    install_record="$XRCLAW_INSTALL_RECORD"
    app=$(sed -n 3p "$install_record" 2> /dev/null || true)
    if [ -z "$app" ] && [ "$XRCLAW_SYSTEM_DIR" = "/Library/Application Support/XRClaw" ]; then
        app="/Applications/XR Claw.app"
    fi
else
    [ -z "$unattended" ] || die "--unattended uninstalls a machine-wide installation only."
    install_record="$HOME/.xrclaw/install"
    if [ "$(sed -n 2p "$install_record" 2> /dev/null)" = "$(pwd -P)" ]; then
        installed=1 app=$(sed -n 3p "$install_record")
    fi
fi

# as_admin <target> <cmd...>: escalate with sudo only in machine-wide mode when target or its parent is not writable.
as_admin() {
    local target=$1; shift
    local parent=$target
    while [ ! -e "$parent" ] && [ "$parent" != "/" ]; do
        parent=$(dirname "$parent")
    done
    if [ "${XRCLAW_INSTALLED:-0}" = 1 ] && { [ ! -w "$parent" ] || { [ -e "$target" ] && [ ! -w "$target" ]; }; }; then
        sudo "$@"
    else
        "$@"
    fi
}
# The account that installed XR Claw and its home (unattended); checked before anything is changed.
if [ -n "$unattended" ]; then
    user=${user:-${SUDO_USER:-}}
    if [ -z "$user" ]; then
        [ "$(id -u)" != 0 ] || die "run as root, --user <name> names the macOS account that installed XR Claw."
        user=$(id -un)
    fi
    if [ "$user" = "$(id -un)" ] && [ "$(id -u)" != 0 ]; then
        user_home=$HOME
    else
        user_home=$(dscl . -read "/Users/$user" NFSHomeDirectory 2> /dev/null | sed -n 's/^NFSHomeDirectory: //p')
        [ -n "$user_home" ] || die "no macOS account $user."
    fi
    # Run as root from the dialog there is no SUDO_UID: the account's launchd domain comes from --user.
    uid=$(id -u "$user") || die "no macOS account $user."
fi
# as_user <cmd...>: run as root, the VM and Homebrew belong to the account that installed them.
as_user() {
    if [ "$(id -u)" = 0 ] && [ "$user" != root ]; then sudo -u "$user" -H "$@"; else "$@"; fi
}

# remove <path>...: each path is named in full by the caller. Unattended, standard output is for the result lines only.
remove() {
    local p out=1
    [ -z "$unattended" ] || out=2
    for p in "$@"; do
        [ -e "$p" ] && { as_admin "$p" rm -rf -- "${p:?}"; echo "removed $p" >&"$out"; }
    done
    return 0
}
rmdir_if_empty() { local p; for p in "$@"; do [ -d "$p" ] && as_admin "$p" rmdir "$p" 2> /dev/null || true; done; }

# Checked before anything is changed (#451): a server started by hand (not by autostart's job) runs from the files that go.
if pgrep -f start-xr-claw-services.sh > /dev/null && ! pgrep -f "xr-claw-autostart.sh run" > /dev/null; then
    die "the XR Claw Server was started by hand: stop it with Ctrl+C first."
fi

if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    # The launchd domains of the per-account jobs: unattended the --user account's, else this one's and the one that ran sudo.
    if [ -n "$unattended" ]; then domains=$uid; else domains="$(id -u) ${SUDO_UID:-}"; fi
    if [ -f "$XRCLAW_SERVER_DIR/de.haw-kiel.xrclaw-server.plist" ] && [ -x ./xr-claw-autostart.sh ]; then
        SUDO_UID=${uid:-${SUDO_UID:-}} ./xr-claw-autostart.sh disable || die "could not switch autostart off."
    fi
    for domain in $domains; do launchctl bootout "gui/$domain/de.haw-kiel.xrclaw-server" 2> /dev/null || true; done
    remove "$XRCLAW_SERVER_DIR/de.haw-kiel.xrclaw-server.plist" "$XRCLAW_SERVER_DIR/XR Claw"
    # Run from Terminal, the account's running XR Claw Tray quits (#452); else the process inside the app is killed. The tray that
    # runs this (--from-tray) shows the result and quits by itself.
    if [ -z "$from_tray" ]; then
        [ -n "$unattended" ] || user=${SUDO_USER:-$(id -un)}
        as_user osascript -e 'if application "XR Claw" is running then quit application "XR Claw"' > /dev/null 2>&1 ||
            { [ -z "$app" ] || pkill -f -- "^$app/Contents/MacOS/"; } || true
    fi
    tray_plist="$XRCLAW_LAUNCH_AGENTS_DIR/de.haw-kiel.xr-claw-tray.plist"
    if [ -e "$tray_plist" ]; then
        for domain in $domains; do launchctl bootout "gui/$domain/de.haw-kiel.xr-claw-tray" 2> /dev/null || true; done
        remove "$tray_plist"
    fi
else
    # The plist holds the path XML-escaped.
    here=$(pwd -P | sed 's/&/\&amp;/g; s/</\&lt;/g; s/>/\&gt;/g')
    if grep -qsF "<string>$here/xr-claw-autostart.sh</string>" "$HOME/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist"; then
        ./xr-claw-autostart.sh disable || die "could not switch autostart off."
    fi
    # The Login Item of XR Claw.app (#400), when the app is this folder's: beside the scripts, or in Applications with this folder
    # recorded as the install folder (#410).
    if [ -d "XR Claw.app" ] || [ -n "$installed" ]; then
        pkill -x xr-claw-tray
        osascript -e 'tell application "System Events" to delete (every login item whose name is "XR Claw")' > /dev/null 2>&1 || true
    fi
fi
if [ -n "$unattended" ]; then
    data_dir=$XRCLAW_DATA_DIR models_dir=$XRCLAW_MODELS_DIR tls=$XRCLAW_TLS_DIR
    failed= voiceprints_failed= models_failed= vm_failed= brew_failed=
    # group <flag> <name> <failed>: the line of one optional group.
    group() {
        if [ -z "$1" ]; then echo "kept: $2"
        elif [ -n "$3" ]; then echo "failed: $2"; failed=1
        else echo "removed: $2"
        fi
    }

    # The firewall rule that autostart's enable added for caddy (Wi-Fi mode); caddy itself stays.
    firewall=${XRCLAW_FIREWALL:-/usr/libexec/ApplicationFirewall/socketfilterfw}
    caddy=$(command -v caddy 2> /dev/null) && caddy=$(realpath "$caddy" 2> /dev/null) &&
        "$firewall" --listapps 2> /dev/null | grep -qF -- "$caddy" &&
        { as_admin / "$firewall" --remove "$caddy" > /dev/null || { echo "failed: the firewall rule for caddy"; failed=1; }; }

    settings=("$data_dir/multipass-vm" "$tls/caddy" "$tls/config" "$tls/Caddyfile" "$XRCLAW_CONFIG_DIR/OpenClawToken.txt"
        "$XRCLAW_CONFIG_DIR/OpenClawSsh.txt" "$XRCLAW_CONFIG_DIR/multipass-passphrase")
    remove "${settings[@]}"
    rmdir_if_empty "$tls" "$XRCLAW_CONFIG_DIR"

    voiceprints=("$data_dir/voiceprints.json" "$data_dir/utterances.jsonl" "$data_dir/xrclaw-server.log")
    models=("$models_dir/ggml-large-v3-turbo-q5_0.bin" "$models_dir/ggml-silero-v5.1.2.bin" "$XRCLAW_CACHE_DIR/huggingface"
        "$XRCLAW_CACHE_DIR/xrclaw-ecapa" "$XRCLAW_CACHE_DIR/uv")
    [ -z "$with_voiceprints" ] || remove "${voiceprints[@]}"
    [ -z "$with_models" ] || { remove "${models[@]}"; rmdir_if_empty "$models_dir" "$XRCLAW_CACHE_DIR"; }

    # XR Claw's own key of the account that installed XR Claw, and the entries the installer marked as its own.
    key=$user_home/.ssh/xrclaw_ed25519
    remove "$key" "$key.pub"
    # The account's held markers (#397), which the XR Claw Tray wrote; its other data in ~/.xrclaw stays.
    held=$user_home/.xrclaw/held
    remove "$held"
    [ -f "$user_home/.ssh/config" ] &&
        rest=$(awk '/^# XR Claw Installer: begin$/ {own=1} !own; /^# XR Claw Installer: end$/ {own=0}' "$user_home/.ssh/config") &&
        printf '%s' "${rest:+$rest$'\n'}" > "$user_home/.ssh/config"
    [ -f "$user_home/.ssh/known_hosts" ] && {
        rest=$(grep -v ' xrclaw-installer$' "$user_home/.ssh/known_hosts")
        printf '%s' "${rest:+$rest$'\n'}" > "$user_home/.ssh/known_hosts"
    }

    case $app in */"XR Claw.app") remove "$app" ;; esac
    folder=$(pwd -P)
    cd /
    remove "$folder" "$install_record"
    rmdir_if_empty "$data_dir/held" "$data_dir" "$XRCLAW_CONFIG_DIR" "$models_dir" "$XRCLAW_CACHE_DIR" "$XRCLAW_SYSTEM_DIR"

    if [ -n "$with_vm" ] && command -v multipass > /dev/null && as_user multipass info openclaw > /dev/null 2>&1; then
        as_user multipass delete --purge openclaw >&2 || vm_failed=1
    fi
    if [ -n "$with_brew" ]; then
        # Without autoremove only the named formulae go, not the dependencies nothing else installed by name needs.
        { brew=$(command -v brew) && as_user env HOMEBREW_NO_AUTOREMOVE=1 "$brew" uninstall whisper-cpp uv caddy >&2; } || brew_failed=1
    fi
    for p in "${voiceprints[@]}"; do [ ! -e "$p" ] || voiceprints_failed=1; done
    for p in "${models[@]}"; do [ ! -e "$p" ] || models_failed=1; done
    for p in "${settings[@]}" "$key" "$key.pub" "$held" "$tray_plist" "$app" "$folder" "$install_record"; do
        [ ! -e "$p" ] || { echo "failed: $p"; failed=1; }
    done
    group "$with_voiceprints" "Voiceprints and logs" "$voiceprints_failed"
    group "$with_models" "Speech models" "$models_failed"
    group "$with_vm" "The VM, with Momo's memory" "$vm_failed"
    group "$with_brew" "whisper-cpp, uv and caddy" "$brew_failed"
    [ -z "$failed" ]
    exit
fi

# ask <question>: succeeds only for a y; the end of input is a no.
ask() { local answer; read -r -p "$1 [y/N] " answer || answer=; [[ $answer = [yY]* ]]; }

models_dir="${XRCLAW_MODELS_DIR:-$HOME/models}"
data_dir="${XRCLAW_DATA_DIR:-$HOME/.xrclaw}"
tls="${XRCLAW_TLS_DIR:-$data_dir/tls}"

ask "Delete the speech-to-text models in $models_dir?" && {
    remove "$models_dir/ggml-large-v3-turbo-q5_0.bin" "$models_dir/ggml-silero-v5.1.2.bin"
    [ "${XRCLAW_INSTALLED:-0}" != 1 ] || rmdir_if_empty "$models_dir"
}

if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    ask "Delete the voice analysis, text-to-speech models and Python caches in $XRCLAW_CACHE_DIR?" && {
        remove "$XRCLAW_CACHE_DIR/huggingface" "$XRCLAW_CACHE_DIR/xrclaw-ecapa" "$XRCLAW_CACHE_DIR/uv"
        rmdir_if_empty "$XRCLAW_CACHE_DIR"
    }
else
    hub=${HF_HUB_CACHE:-${HF_HOME:-$HOME/.cache/huggingface}/hub}
    ask "Delete the voice analysis and text-to-speech models in $hub?" &&
        remove "$hub/models--audeering--wav2vec2-large-robust-12-ft-emotion-msp-dim" \
            "$hub/models--mlx-community--Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit" \
            "$hub/models--mlx-community--Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit" \
            "$hub/models--speechbrain--spkrec-ecapa-voxceleb" "$HOME/.cache/xrclaw-ecapa"
fi

# The address the start script recorded for the Multipass VM (#393); a setting, not asked about.
[ ! -e "$data_dir/multipass-vm" ] || as_admin "$data_dir/multipass-vm" rm -f "$data_dir/multipass-vm"
rmdir_if_empty "$data_dir"
if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    ask "Delete the voiceprints, utterance log and server log in $data_dir (the voices of your users)?" && {
        remove "$data_dir/voiceprints.json" "$data_dir/utterances.jsonl" "$data_dir/xrclaw-server.log"
        rmdir_if_empty "$data_dir/held" "$data_dir"
    }
else
    ask "Delete the voiceprints and the utterance log in ~/.xrclaw (the voices of your users)?" && {
        remove "$data_dir/voiceprints.json" "$data_dir/utterances.jsonl"
        rmdir_if_empty "$data_dir"
    }
fi

[ -e "$tls" ] && ask "Delete the certificate authority of Wi-Fi mode in $tls (a headset needs a new one then)?" && {
    remove "$tls/caddy" "$tls/config" "$tls/Caddyfile"
    rmdir_if_empty "$tls" "$data_dir"
}

if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    ask "Delete the OpenClaw Server's token, SSH target and Multipass passphrase in $XRCLAW_CONFIG_DIR?" && {
        remove "$XRCLAW_CONFIG_DIR/OpenClawToken.txt" "$XRCLAW_CONFIG_DIR/OpenClawSsh.txt" "$XRCLAW_CONFIG_DIR/multipass-passphrase"
        rmdir_if_empty "$XRCLAW_CONFIG_DIR"
    }
else
    ask "Delete the OpenClaw Server's token and SSH target in $PWD/UserSettings?" && {
        remove UserSettings/OpenClawToken.txt UserSettings/OpenClawSsh.txt
        rmdir UserSettings 2> /dev/null
    }
fi

ask "Uninstall whisper-cpp, uv and caddy with Homebrew? (Other programs may use them.)" && as_caller env HOMEBREW_NO_AUTOREMOVE=1 brew uninstall whisper-cpp uv caddy

# The empty folders that the XR Claw Server and the XR Claw Tray leave.
rmdir_if_empty "$data_dir/held" "$data_dir"

if [ -z "$installed" ]; then
    echo
    echo "Done. To delete this folder as well:   cd .. && rm -rf \"$(basename "$PWD")\""
    exit 0
fi

[ -f uninstall-xr-claw-headset.sh ] && ask "Remove the XR Claw client from a headset (connected by USB)?" && {
    bash uninstall-xr-claw-headset.sh || echo "The headset still has the XR Claw client: delete it in the headset's settings."
}

# XR Claw's own key, and the entries the installer marked as its own (current account only).
key=$HOME/.ssh/xrclaw_ed25519
[ -e "$key" ] && ask "Delete XR Claw's SSH key $key and its entries in ~/.ssh/config and known_hosts?" && {
    remove "$key" "$key.pub"
    # Written back into the files, which keeps their permissions.
    [ -f "$HOME/.ssh/config" ] &&
        rest=$(awk '/^# XR Claw Installer: begin$/ {own=1} !own; /^# XR Claw Installer: end$/ {own=0}' "$HOME/.ssh/config") &&
        printf '%s' "${rest:+$rest$'\n'}" > "$HOME/.ssh/config"
    [ -f "$HOME/.ssh/known_hosts" ] && {
        rest=$(grep -v ' xrclaw-installer$' "$HOME/.ssh/known_hosts")
        printf '%s' "${rest:+$rest$'\n'}" > "$HOME/.ssh/known_hosts"
    }
}

command -v multipass > /dev/null && as_caller multipass info openclaw > /dev/null 2>&1 &&
    ask "Delete the virtual machine openclaw, with Momo's memory?" && as_caller multipass delete --purge openclaw

case $app in */"XR Claw.app") [ -d "$app" ] && ask "Delete $app?" && remove "$app" ;; esac

folder=$(pwd -P)
ask "Delete the install folder $folder with all it holds, and its record $install_record?" && {
    cd /
    remove "$folder" "$install_record"
    if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
        rmdir_if_empty "$data_dir/held" "$data_dir" "$XRCLAW_CONFIG_DIR" "$models_dir" "$XRCLAW_CACHE_DIR" "$XRCLAW_SYSTEM_DIR"
    else
        rmdir_if_empty "$HOME/.xrclaw"
    fi
}
if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    echo
    echo "Note: other macOS accounts' home directories were not touched. Per-account SSH keys (~/.ssh/xrclaw_ed25519) and marked entries in ~/.ssh/config or ~/.ssh/known_hosts left in other macOS accounts can be removed from those accounts if no longer needed."
fi
echo
echo "Done."
exit 0
