#!/bin/sh
# Builds "XR Claw.app", the XR Claw Tray (#396), unsigned: tray/src-tauri/target/release/bundle/macos/XR Claw.app.
#
#   tools/build-tray.sh [--test]     --test runs the model tests first
#
# Needs Rust (cargo) and Node. The app icon is tray/app-icon.png (the macOS icon grid), the menu bar icon from tray/menubar-icon.png (background removed); signing and notarization belong to #149.
set -e
REPO="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO/tray"
[ "$1" != --test ] || node --test
[ -d node_modules ] || npm install --no-audit --no-fund
cp tray-model.mjs tray-probes.mjs ui/
cp "$REPO/tray/menubar-icon.png" ui/icon.png   # transparent, cropped copy of the app icon
npx tauri icon "$REPO/tray/app-icon.png" --output src-tauri/icons > /dev/null
export XR_CLAW_ROOT="$REPO"
# The version of the title bar (AppVersion.GitVersion): git describe, else "v" and the bundleVersion. The DMG build sets it (#410).
export XR_CLAW_VERSION="${XR_CLAW_VERSION:-$(git -C "$REPO" describe --tags --match 'v[0-9]*' --always 2> /dev/null || echo "v$(sed -n 's/^ *bundleVersion: *//p' "$REPO/ProjectSettings/ProjectSettings.asset" | head -n 1)")}"
export XR_CLAW_COPYRIGHT="$(grep -m 1 '^Copyright' "$REPO/NOTICE")"
# Spotlight skips a folder named *.noindex, so the XR Claw.app built here does not show there beside the installed one (#429). The
# usual path stays, as a link. A target folder from before is moved: its app is indexed.
if [ ! -L src-tauri/target ]; then
    if [ -d src-tauri/target ]; then rm -rf src-tauri/target.noindex; mv src-tauri/target src-tauri/target.noindex; fi
    ln -s target.noindex src-tauri/target
fi
mkdir -p src-tauri/target.noindex
npx tauri build --bundles app
echo "Built: $REPO/tray/src-tauri/target/release/bundle/macos/XR Claw.app"
