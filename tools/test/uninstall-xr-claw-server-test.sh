#!/usr/bin/env bash
# Runs xr-claw-server-package/uninstall-xr-claw-server.sh in a scratch home with a stub brew and pgrep: it asks per group, removes only
# the files of the groups answered with y, refuses while the XR Claw Server runs, and touches nothing else in the home (#324).
#   tools/test/uninstall-xr-claw-server-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT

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
    for f in OpenClawToken.txt OpenClawGatewaySsh.txt xrclaw.json; do echo x > "$d/pkg/UserSettings/$f"; done
    : > "$d/calls"
    printf '#!/bin/sh\necho "brew $*" >> "$CALLS"\n' > "$d/bin/brew"
    printf '#!/bin/sh\n[ -n "${FAKE_RUNNING:-}" ]\n' > "$d/bin/pgrep"
    chmod +x "$d/bin/brew" "$d/bin/pgrep"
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
assert "the token and the SSH target are gone" bash -c "[ ! -e '$d/pkg/UserSettings/OpenClawToken.txt' ] && [ ! -e '$d/pkg/UserSettings/OpenClawGatewaySsh.txt' ]"
assert "brew uninstalls whisper-cpp and uv" bash -c "grep -qx 'brew uninstall whisper-cpp uv' '$d/calls'"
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
fresh; autostart /elsewhere; run ''
assert "another folder's autostart stays" bash -c "! grep -q autostart '$d/calls'"

fresh; FAKE_RUNNING=1 run 'y\ny\ny\ny\ny\n'
assert "while the server runs, it stops" [ $code != 0 ]
assert "... and removes nothing" kept models/ggml-silero-v5.1.2.bin

echo "$pass passed, $fail failed"
[ $fail = 0 ]
