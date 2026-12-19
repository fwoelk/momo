#!/usr/bin/env bash
# Runs tools/check-avoid-terms.sh against a small glossary and files named with, and without, an avoided term.
#   tools/test/check-avoid-terms-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
cat > "$tmp/GLOSSARY.md" <<'G'
**Status window**:
_Avoid_: Status display, pill, stage row (say stage icons), Canvas
**Affect log window**:
_Avoid_: log window (alone)
**XR Claw Tray**:
_Avoid_: Launcher, XR Claw (alone, where the XR Claw client could be meant)
G
pass=0 fail=0
expect() { # expect <name> <exit code wanted> <actual>
    if [ "$3" = "$2" ]; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1 (wanted exit $2, got $3)"; fi
}
mkdir -p "$tmp/Assets"
printf 'class Fine {}' > "$tmp/Assets/Fine.cs"
printf 'class StageRowView {}' > "$tmp/Assets/View.cs"
printf 'class Canvas {}' > "$tmp/Assets/Canvas.cs"
printf 'x' > "$tmp/Assets/StatusStageRow.uxml"
printf 'class AffectLogWindowTests {}' > "$tmp/Assets/AffectLogWindowTests.cs"
printf 'class LogWindow {}' > "$tmp/Assets/LogWindow.cs"
printf 'class XrClawConfig {}' > "$tmp/Assets/XrClawConfig.cs"
printf '#!/bin/sh\n' > "$tmp/Assets/start-xr-claw-services.sh"
printf 'class XrClaw {}' > "$tmp/Assets/XrClaw.cs"
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/Fine.cs" >/dev/null; expect "a file without an avoided term passes" 0 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/View.cs" >/dev/null; expect "a type named with an avoided term fails" 1 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/StatusStageRow.uxml" >/dev/null; expect "a file name with an avoided term fails" 1 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/Canvas.cs" >/dev/null; expect "a single avoided word is not checked" 0 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/AffectLogWindowTests.cs" >/dev/null; expect "an avoided term inside a glossary term passes" 0 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/LogWindow.cs" >/dev/null; expect "the avoided term alone fails" 1 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/XrClawConfig.cs" >/dev/null; expect "an (alone) term as a compound prefix passes" 0 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/start-xr-claw-services.sh" >/dev/null; expect "an (alone) term inside a script name passes" 0 $?
GLOSSARY="$tmp/GLOSSARY.md" "$repo/tools/check-avoid-terms.sh" "$tmp/Assets/XrClaw.cs" >/dev/null; expect "an (alone, ...) term by itself fails" 1 $?
# No arguments and nothing staged (an index with no entries): nothing to check.
GLOSSARY="$tmp/GLOSSARY.md" GIT_INDEX_FILE="$tmp/empty-index" "$repo/tools/check-avoid-terms.sh" >/dev/null 2>&1; expect "nothing staged passes" 0 $?
echo "$pass passed, $fail failed"; [ "$fail" -eq 0 ]
