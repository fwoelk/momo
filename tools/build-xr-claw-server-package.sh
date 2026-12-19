#!/bin/sh
# Builds the XR Claw Server package from this checkout: dist/xr-claw-server-<version>.tar.gz (#324). <version> is `git describe`.
#
#   tools/build-xr-claw-server-package.sh [--output <dir>]
#
# It builds XR Claw.app (tools/build-tray.sh, #400) and puts it in the package folder next to the scripts. Without Rust (cargo) it warns and
# builds the package without the app; a release must be built on a Mac that has cargo.
#
# The tarball holds one folder, xr-claw-server-<version>/, with install-xr-claw-server.sh and README.md (from xr-claw-server-package/), the start
# script and, in the repository's layout, the files it runs and the tools XR Claw.app calls (the Gateway control, adb and the headset log). It replaces the XR Claw Server package that was in the output folder
# (docs/agents/release.md) and refuses files that carry a secret (tools/package.sh).
set -e

usage() { echo "usage: $0 [--output <dir>]" >&2; exit 2; }

REPO="$(cd "$(dirname "$0")/.." && pwd)"
PREFIX=xr-claw-server
RUNTIME="start-xr-claw-services.sh xr-claw-autostart.sh tools/xrclaw-paths.sh tools/xrclaw-account-bootstrap.sh tools/openclaw-server-ssh.sh tools/openclaw-server.sh tools/adb.sh tools/unity-env.sh tools/headset-logcat.sh tools/switch-mode.sh tray/app-icon.png tools/voice_analysis/voice_analysis_server.py tools/tts/tts_server.py"
assemble() {
    cp -R "$1/xr-claw-server-package/." "$2/"
    for f in $RUNTIME; do mkdir -p "$2/$(dirname "$f")"; cp "$1/$f" "$2/$f"; done
    [ ! -d "$APP" ] || cp -R "$APP" "$2/"
}
APP="$REPO/tray/src-tauri/target/release/bundle/macos/XR Claw.app"
rm -rf "$APP"
if command -v cargo > /dev/null; then
    "$REPO/tools/build-tray.sh" >&2
else
    echo "Warning: no cargo, so the package is built without XR Claw.app (install Rust: https://rustup.rs)." >&2
fi
. "$REPO/tools/package.sh"
build_package "xr-claw-server-package $RUNTIME" "$@"
