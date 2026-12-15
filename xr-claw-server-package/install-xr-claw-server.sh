#!/usr/bin/env bash
# Sets up the XR Claw Server on this Mac (#324): installs the missing tools (after asking), downloads the speech-to-text models, fetches
# the Python packages and connects to the OpenClaw Server. The OpenClaw Server must be set up and reachable by SSH. Safe to run again.
#
#   ./install-xr-claw-server.sh        then ./start-xr-claw-services.sh
set -euo pipefail
cd "$(dirname "$0")"

die() { echo "install-xr-claw-server.sh: $*" >&2; exit 1; }
step() { echo "== $*"; }

[ $# = 0 ] || die "usage: ./install-xr-claw-server.sh"
[ "$(uname -s)" = Darwin ] && [ "$(uname -m)" = arm64 ] || die "the XR Claw Server needs a Mac with Apple silicon."

step "Tools"
command -v brew > /dev/null || die "install Homebrew first (https://brew.sh), then run ./install-xr-claw-server.sh again."
missing=
command -v whisper-server > /dev/null || missing="whisper-cpp"
command -v uv > /dev/null || missing="${missing:+$missing }uv"
if [ -n "$missing" ]; then
    read -r -p "Install $missing with Homebrew? [y/N] " answer || answer=
    [[ $answer = [yY]* ]] || die "install it yourself (brew install $missing), then run ./install-xr-claw-server.sh again."
    # shellcheck disable=SC2086  # a list of formulae
    brew install $missing
fi

step "Speech-to-text models"
# download <file> <url>: only a complete download gets the file's name.
download() {
    [ -s "$1" ] && return
    mkdir -p "$(dirname "$1")"
    curl -fL -o "$1.part" "$2" && mv "$1.part" "$1" || die "download failed: $2"
}
download "$HOME/models/ggml-large-v3-turbo-q5_0.bin" https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin
download "$HOME/models/ggml-silero-v5.1.2.bin" https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v5.1.2.bin

step "Python packages (a few minutes the first time)"
for server in tools/voice_analysis/voice_analysis_server.py tools/tts/tts_server.py; do
    # As in the start script: MLX needs no PyTorch, so transformers need not say that it was not found.
    TRANSFORMERS_NO_ADVISORY_WARNINGS=1 uv run "$server" --help > /dev/null || die "$server does not start."
done

step "OpenClaw Server"
# The target comes from OPENCLAW_GATEWAY_SSH, else from GW_USER, GW_HOST and GW_PORT (the variables of the installation guide), else
# from the file of an earlier run; only then it asks.
target=${OPENCLAW_GATEWAY_SSH:-}
if [ -z "$target" ] && [ -n "${GW_USER:-}" ] && [ -n "${GW_HOST:-}" ]; then target=$GW_USER@$GW_HOST${GW_PORT:+:$GW_PORT}; fi
[ -n "$target" ] || target=$(head -n 1 UserSettings/OpenClawGatewaySsh.txt 2> /dev/null || true)
[ -n "$target" ] || read -r -p "SSH target of the OpenClaw Server (user@host or user@host:port): " target || true
[ -n "$target" ] || die "no SSH target."
OPENCLAW_GATEWAY_SSH=$target
. tools/openclaw-server-ssh.sh    # checks the form; with a port, makes it an ssh:// destination
token=$(ssh "$OPENCLAW_GATEWAY_SSH" cat .openclaw/openclaw.json |
    python3 -I -c 'import json,sys; print(json.load(sys.stdin)["gateway"]["auth"]["token"], end="")') ||
    die "cannot read the token of the OpenClaw Server from $target. Does 'ssh $OPENCLAW_GATEWAY_SSH true' work, and has its install.sh run?"
mkdir -p UserSettings
printf '%s\n' "$target" > UserSettings/OpenClawGatewaySsh.txt
(umask 077; printf '%s' "$token" > UserSettings/OpenClawToken.txt)
chmod 600 UserSettings/OpenClawToken.txt

[ -z "${OPENCLAW_GATEWAY_TOKEN:-}" ] || echo "Note: your shell exports OPENCLAW_GATEWAY_TOKEN, which overrides the token written here. Unset it."
echo
echo "Setup done. Start the XR Claw Server with:   ./start-xr-claw-services.sh"
echo "For a headset over Wi-Fi:                    ./start-xr-claw-services.sh --wifi"
