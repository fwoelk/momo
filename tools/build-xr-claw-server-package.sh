#!/bin/sh
# Builds the XR Claw Server package from this checkout: dist/xr-claw-server-<version>.tar.gz (#324). <version> is `git describe`.
#
#   tools/build-xr-claw-server-package.sh [--output <dir>]
#
# The tarball holds one folder, xr-claw-server-<version>/, with install-xr-claw-server.sh and README.md (from xr-claw-server-package/), the start
# script and, in the repository's layout, the files it runs. It replaces the XR Claw Server package that was in the output folder
# (docs/agents/release.md) and refuses files that carry a secret (tools/package.sh).
set -e

usage() { echo "usage: $0 [--output <dir>]" >&2; exit 2; }

REPO="$(cd "$(dirname "$0")/.." && pwd)"
PREFIX=xr-claw-server
RUNTIME="start-xr-claw-services.sh xr-claw-autostart.sh tools/openclaw-server-ssh.sh tools/voice_analysis/voice_analysis_server.py tools/tts/tts_server.py"
assemble() {
    cp -R "$1/xr-claw-server-package/." "$2/"
    for f in $RUNTIME; do mkdir -p "$2/$(dirname "$f")"; cp "$1/$f" "$2/$f"; done
}
. "$REPO/tools/package.sh"
build_package "xr-claw-server-package $RUNTIME" "$@"
