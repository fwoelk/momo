#!/bin/sh
# Builds "Install XR Claw.app", the XR Claw Installer's window (#447), unsigned:
# tray/installer/src-tauri/target/release/bundle/macos/Install XR Claw.app. The DMG build puts the installer script, the payload
# and XR Claw.app into it (tools/build-xr-claw-installer.sh).
#
#   tools/build-install-xr-claw-app.sh [--test]     --test runs the model tests first
#
# Needs Rust (cargo) and Node. To develop the window without changing this Mac, run the app with the fake script:
#   XRCLAW_INSTALLER_SCRIPT="$PWD/tray/installer/fake/install-xr-claw.sh" "<the app>/Contents/MacOS/install-xr-claw"
set -e
REPO="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO/tray"
[ "$1" != --test ] || node --test
[ -d node_modules ] || npm install --no-audit --no-fund
cp installer-model.mjs installer/ui/
cd installer
npx tauri icon "$REPO/tray/app-icon.png" --output src-tauri/icons > /dev/null
# Spotlight skips a folder named *.noindex (#429); the usual path stays, as a link.
[ -L src-tauri/target ] || ln -s target.noindex src-tauri/target
mkdir -p src-tauri/target.noindex
npx tauri build --bundles app
echo "Built: $REPO/tray/installer/src-tauri/target/release/bundle/macos/Install XR Claw.app"
