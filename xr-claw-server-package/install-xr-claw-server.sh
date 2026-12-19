#!/usr/bin/env bash
# Sets up the XR Claw Server on this Mac (#324): installs the missing tools (after asking), downloads the speech-to-text models, fetches
# the Python packages and connects to the OpenClaw Server. The OpenClaw Server must be set up and reachable by SSH. Safe to run again.
#
#   ./install-xr-claw-server.sh        then ./start-xr-claw-services.sh
set -euo pipefail
cd "$(dirname "$0")"
if [ -f tools/xrclaw-paths.sh ]; then
    XRCLAW_APP_ROOT="$(pwd -P)" . tools/xrclaw-paths.sh
fi
models_dir="${XRCLAW_MODELS_DIR:-$HOME/models}"
config_dir="${XRCLAW_CONFIG_DIR:-UserSettings}"
install_record="${XRCLAW_INSTALL_RECORD:-$HOME/.xrclaw/install}"
if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    export HF_HOME="$XRCLAW_HF_HOME"
    export XRCLAW_ECAPA_CACHE
    export UV_CACHE_DIR="$XRCLAW_UV_CACHE_DIR"
    export UV_PYTHON_INSTALL_DIR="$XRCLAW_UV_PYTHON_INSTALL_DIR"
fi

die() { echo "install-xr-claw-server.sh: $*" >&2; exit 1; }
step() { echo "== $*"; }

[ $# = 0 ] || die "usage: ./install-xr-claw-server.sh"
[ "$(uname -s)" = Darwin ] && [ "$(uname -m)" = arm64 ] || die "the XR Claw Server needs a Mac with Apple silicon."

step "Tools"
command -v brew > /dev/null || die "install Homebrew first (https://brew.sh), then run ./install-xr-claw-server.sh again."
missing=
command -v whisper-server > /dev/null || missing="whisper-cpp"
command -v uv > /dev/null || missing="${missing:+$missing }uv"
command -v caddy > /dev/null || missing="${missing:+$missing }caddy"
if [ -n "$missing" ]; then
    answer=${XRCLAW_BREW:-}   # the XR Claw Installer has asked before its long steps, and gives its answers here (#149)
    [ -n "$answer" ] || read -r -p "Install $missing with Homebrew? [y/N] " answer || answer=
    [[ $answer = [yY]* ]] || die "install it yourself (brew install $missing), then run ./install-xr-claw-server.sh again."
    # shellcheck disable=SC2086  # a list of formulae
    brew install -y $missing   # you answered above: Homebrew need not ask again
fi

step "Speech-to-text models"
# download <file> <url>: only a complete download gets the file's name.
download() {
    [ -s "$1" ] && return
    mkdir -p "$(dirname "$1")"
    curl -fL -o "$1.part" "$2" && mv "$1.part" "$1" || die "download failed: $2"
}
download "$models_dir/ggml-large-v3-turbo-q5_0.bin" https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin
download "$models_dir/ggml-silero-v5.1.2.bin" https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v5.1.2.bin

step "Python packages (a few minutes the first time)"
for server in tools/voice_analysis/voice_analysis_server.py tools/tts/tts_server.py; do
    # As in the start script: MLX needs no PyTorch, so transformers need not say that it was not found.
    TRANSFORMERS_NO_ADVISORY_WARNINGS=1 uv run "$server" --help > /dev/null || die "$server does not start."
done

step "OpenClaw Server"
# The target comes from OPENCLAW_SSH (the variable of the installation guide), else from the file of an earlier run; only then it asks.
target=${OPENCLAW_SSH:-}
[ -n "$target" ] || target=$(head -n 1 "$config_dir/OpenClawSsh.txt" 2> /dev/null || true)
[ -n "$target" ] || read -r -p "SSH target of the OpenClaw Server (user@host or user@host:port): " target || true
[ -n "$target" ] || die "no SSH target."
OPENCLAW_SSH=$target
. tools/openclaw-server-ssh.sh    # checks the form; with a port, makes it an ssh:// destination
token=$(ssh "$OPENCLAW_SSH" cat .openclaw/openclaw.json |
    python3 -I -c 'import json,sys; print(json.load(sys.stdin)["gateway"]["auth"]["token"], end="")') ||
    die "cannot read the token of the OpenClaw Server from $target. Does 'ssh $OPENCLAW_SSH true' work, and has its install.sh run?"
mkdir -p "$config_dir"
if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
    # Written beside them and moved: the files of another administrator who installed XR Claw cannot be written over (#416).
    printf '%s\n' "$target" > "$config_dir/OpenClawSsh.txt.new"
    (umask 027; printf '%s' "$token" > "$config_dir/OpenClawToken.txt.new")
    chgrp staff "$config_dir/OpenClawSsh.txt.new" "$config_dir/OpenClawToken.txt.new" 2> /dev/null || true
    chmod 644 "$config_dir/OpenClawSsh.txt.new"
    chmod 640 "$config_dir/OpenClawToken.txt.new"
    mv -f "$config_dir/OpenClawSsh.txt.new" "$config_dir/OpenClawSsh.txt"
    mv -f "$config_dir/OpenClawToken.txt.new" "$config_dir/OpenClawToken.txt"
else
    printf '%s\n' "$target" > "$config_dir/OpenClawSsh.txt"
    (umask 077; printf '%s' "$token" > "$config_dir/OpenClawToken.txt")
    chmod 600 "$config_dir/OpenClawToken.txt"
fi

# Login autostart of XR Claw.app (#400, ADR 0031, ADR 0034): the one switch for starting at login, offered and never set silently.
# In a machine-wide install ($XRCLAW_INSTALLED=1), it writes a machine-wide LaunchAgent (/Library/LaunchAgents/de.haw-kiel.xr-claw-tray.plist)
# pointing at the app recorded on the third line of $XRCLAW_INSTALL_RECORD (/Library/Application Support/XRClaw/install).
# In a standalone XR Claw Server package, it adds a per-account System Events Login Item pointing at XR Claw.app beside these scripts.
app=
if [ -d "XR Claw.app" ]; then app="$PWD/XR Claw.app"
elif [ "$(sed -n 2p "$install_record" 2> /dev/null)" = "$(pwd -P)" ]; then app=$(sed -n 3p "$install_record")
fi
if [ -n "$app" ]; then
    step "Login Item"
    answer=${XRCLAW_LOGIN_ITEM:-}
    [ -n "$answer" ] || read -r -p "Open XR Claw.app (the tray and the XR Claw Server) at login? [y/N] " answer || answer=
    if [[ $answer = [yY]* ]]; then
        if [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
            launch_agents_dir="${XRCLAW_LAUNCH_AGENTS_DIR:-/Library/LaunchAgents}"
            tray_plist="$launch_agents_dir/de.haw-kiel.xr-claw-tray.plist"
            xml() {
                local s=${1//&/&amp;}
                s=${s//</&lt;}
                printf '%s' "${s//>/&gt;}"
            }
            shopt -u patsub_replacement 2> /dev/null || true
            plist_content=$(cat <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>Label</key><string>de.haw-kiel.xr-claw-tray</string>
<key>ProgramArguments</key><array>
<string>/usr/bin/open</string>
<string>$(xml "$app")</string>
</array>
<key>RunAtLoad</key><true/>
<key>LimitLoadToSessionType</key><string>Aqua</string>
</dict></plist>
EOF
)
            la_parent=$launch_agents_dir
            while [ ! -e "$la_parent" ] && [ "$la_parent" != "/" ]; do
                la_parent=$(dirname "$la_parent")
            done
            if [ ! -w "$la_parent" ] || { [ -e "$launch_agents_dir" ] && [ ! -w "$launch_agents_dir" ]; }; then
                sudo mkdir -p "$launch_agents_dir"
                printf '%s\n' "$plist_content" | sudo tee "$tray_plist" > /dev/null
                sudo chown root:wheel "$tray_plist"
                sudo chmod 644 "$tray_plist"
            else
                mkdir -p "$launch_agents_dir"
                printf '%s\n' "$plist_content" > "$tray_plist"
                chmod 644 "$tray_plist"
            fi
        else
            case $app in *\"*|*\\*) die "the folder name must not contain \" or \\." ;; esac
            osascript -e 'tell application "System Events" to delete (every login item whose name is "XR Claw")' \
                -e "tell application \"System Events\" to make login item at end with properties {path:\"$app\", hidden:true, name:\"XR Claw\"}" > /dev/null ||
                die "could not add the Login Item. Add XR Claw.app yourself under System Settings > General > Login Items."
        fi
    fi
fi

[ -z "${OPENCLAW_GATEWAY_TOKEN:-}" ] || echo "Note: your shell exports OPENCLAW_GATEWAY_TOKEN, which overrides the token written here. Unset it."
echo
echo "Setup done. Start the XR Claw Server with:   ./start-xr-claw-services.sh"
[ -z "$app" ] || echo "Or open XR Claw.app: the tray starts it and shows its state."
echo "For a headset over Wi-Fi:                    ./start-xr-claw-services.sh --wifi"
