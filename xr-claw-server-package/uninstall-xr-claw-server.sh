#!/usr/bin/env bash
# Removes what install-xr-claw-server.sh and the XR Claw Server left on this Mac (#324). It asks per group and removes only files it
# names: the models of the XR Claw Server, your voiceprints, the settings in this folder and, if you agree, whisper-cpp and uv.
# It switches this folder's autostart off. Stop a server started by hand first. It does not delete this folder: the last line says how.
#
#   ./uninstall-xr-claw-server.sh
set -uo pipefail
cd "$(dirname "$0")"

die() { echo "uninstall-xr-claw-server.sh: $*" >&2; exit 1; }
[ $# = 0 ] || die "usage: ./uninstall-xr-claw-server.sh"
# The plist holds the path XML-escaped.
here=$(pwd -P | sed 's/&/\&amp;/g; s/</\&lt;/g; s/>/\&gt;/g')
if grep -qsF "<string>$here/xr-claw-autostart.sh</string>" "$HOME/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist"; then
    ./xr-claw-autostart.sh disable || die "could not switch autostart off."
fi
pgrep -f start-xr-claw-services.sh > /dev/null && die "the XR Claw Server is running: stop it with Ctrl+C first."

# ask <question>: succeeds only for a y; the end of input is a no.
ask() { local answer; read -r -p "$1 [y/N] " answer || answer=; [[ $answer = [yY]* ]]; }
# remove <path>...: each path is named in full by the caller.
remove() { local p; for p in "$@"; do [ -e "$p" ] && { rm -rf -- "${p:?}"; echo "removed $p"; }; done; return 0; }

hub=${HF_HUB_CACHE:-${HF_HOME:-$HOME/.cache/huggingface}/hub}

ask "Delete the speech-to-text models in ~/models?" &&
    remove "$HOME/models/ggml-large-v3-turbo-q5_0.bin" "$HOME/models/ggml-silero-v5.1.2.bin"

ask "Delete the voice analysis and text-to-speech models in $hub?" &&
    remove "$hub/models--audeering--wav2vec2-large-robust-12-ft-emotion-msp-dim" \
        "$hub/models--mlx-community--Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit" \
        "$hub/models--mlx-community--Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit" \
        "$hub/models--speechbrain--spkrec-ecapa-voxceleb" "$HOME/.cache/xrclaw-ecapa"

# The address the start script recorded for the Multipass VM (#393); a setting, not asked about.
rm -f "$HOME/.xrclaw/multipass-vm"
rmdir "$HOME/.xrclaw" 2> /dev/null
ask "Delete the voiceprints and the utterance log in ~/.xrclaw (the voices of your users)?" && {
    remove "$HOME/.xrclaw/voiceprints.json" "$HOME/.xrclaw/utterances.jsonl"
    rmdir "$HOME/.xrclaw" 2> /dev/null
}

ask "Delete the OpenClaw Server's token and SSH target in $PWD/UserSettings?" && {
    remove UserSettings/OpenClawToken.txt UserSettings/OpenClawGatewaySsh.txt
    rmdir UserSettings 2> /dev/null
}

ask "Uninstall whisper-cpp and uv with Homebrew? (Other programs may use them.)" && brew uninstall whisper-cpp uv

echo
echo "Done. To delete this folder as well:   cd .. && rm -rf \"$(basename "$PWD")\""
exit 0
