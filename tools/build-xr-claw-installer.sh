#!/bin/sh
# Builds the XR Claw Installer from this checkout: dist/XRClaw-<version>.dmg (#410). <version> is that of the headset APK
# (git describe, -dirty with uncommitted changes).
#
#   tools/build-xr-claw-installer.sh [--output <dir>] [--apk <file>]
#
# The DMG holds Install XR Claw.app only (#447), the installer window, on a background that shows how to allow it. Its bundle carries
# in Contents/Resources/payload the installer script (install-xr-claw.sh), VERSION, XR Claw.app (the XR Claw Tray, which the script
# puts into Applications) and files/, which the script copies into the install folder: the XR Claw Server files, the OpenClaw Server
# package, the APK and the headset scripts. Inside its own bundle the payload stays with the window, wherever macOS runs it from. The
# APK is Builds/XRClaw-<version>.apk, for a version that is not a release also Builds/XRClaw-dev-<version>.apk; --apk names another
# one, for a rehearsal only. Both apps are signed ad hoc: there is no Apple Developer ID, so the user allows the installer once. It
# needs Rust, Node (tools/build-tray.sh, tools/build-install-xr-claw-app.sh) and uv, replaces the DMG that was in the output folder and
# refuses files that carry a secret (tools/package.sh), leaving that folder as it was. dmgbuild writes the DMG's window (background, icon
# place) without Finder, which does not save it reliably for a script (#475).
set -e

usage() { echo "usage: $0 [--output <dir>] [--apk <file>]" >&2; exit 2; }
die() { echo "build-xr-claw-installer.sh: $*" >&2; exit 1; }

REPO="$(cd "$(dirname "$0")/.." && pwd)"
. "$REPO/tools/package.sh"
out="$REPO/dist" apk=
while [ $# -gt 0 ]; do
    case "$1" in
        --output) [ $# -ge 2 ] || usage; out=$2; shift ;;
        --apk) [ $# -ge 2 ] || usage; apk=$2; shift ;;
        *) usage ;;
    esac
    shift
done

version="$(git -C "$REPO" describe --tags --match 'v[0-9]*' --dirty --always)"
if [ -z "$apk" ]; then
    apk="$REPO/Builds/XRClaw-$version.apk"
    case $version in
        *-g* | *-dirty) [ -f "$apk" ] || apk="$REPO/Builds/XRClaw-dev-$version.apk" ;;
    esac
    [ -f "$apk" ] || die "no APK of $version: build Builds/XRClaw-$version.apk first (docs/agents/release.md, step 4)."
else
    [ -f "$apk" ] || die "no such file: $apk"
    case $(basename "$apk") in
        "XRClaw-$version.apk" | "XRClaw-dev-$version.apk") ;;
        *) echo "Warning: $(basename "$apk") is not the APK of $version. This DMG is for a rehearsal, not for a release." >&2 ;;
    esac
fi
command -v cargo > /dev/null || die "no cargo (install Rust: https://rustup.rs)."
command -v uvx > /dev/null || die "no uv (brew install uv)."

WORK="$(mktemp -d)"
trap '[ ! -f "$WORK/mnt/.DS_Store" ] || hdiutil detach -quiet -force "$WORK/mnt"; rm -rf "${WORK:?}"' EXIT

# The XR Claw Server package (its build also builds XR Claw.app) is what the installer copies, with the app taken out.
mkdir "$WORK/server" "$WORK/unpacked"
XR_CLAW_VERSION="$version" "$REPO/tools/build-xr-claw-server-package.sh" --output "$WORK/server" > /dev/null
tar -xzf "$WORK/server/"*.tar.gz -C "$WORK/unpacked"
server=$(echo "$WORK/unpacked/"*)
export_tracked "$WORK/src" xr-claw-installer tools/install-xr-claw-headset.sh tools/uninstall-xr-claw-headset.sh
"$REPO/tools/build-install-xr-claw-app.sh" > /dev/null
stage="$WORK/dmg"
installer="$stage/Install XR Claw.app"
mkdir -p "$stage"
cp -R "$REPO/tray/installer/src-tauri/target/release/bundle/macos/Install XR Claw.app" "$installer"
payload="$installer/Contents/Resources/payload"
app="$payload/XR Claw.app"
mkdir -p "$payload/files"
mv "$server/XR Claw.app" "$app"
mkdir -p "$app/Contents/Resources"
echo "$version" > "$app/Contents/Resources/VERSION"   # the version of the tray's bundle on disk (#412)
cp -R "$server/." "$payload/files/"
cp "$WORK/src/xr-claw-installer/install-xr-claw.sh" "$payload/"
echo "$version" > "$payload/VERSION"
cp "$WORK/src/tools/install-xr-claw-headset.sh" "$WORK/src/tools/uninstall-xr-claw-headset.sh" "$payload/files/"
cp "$apk" "$payload/files/"
"$REPO/tools/build-openclaw-server-package.sh" --output "$payload/files" > /dev/null
refuse_secrets "$stage"

# Ad hoc, over each whole bundle, the inner one first: without a seal over its resources, macOS calls a downloaded app damaged.
xattr -cr "$installer"
codesign --force --sign - "$app"
codesign --force --sign - "$installer"
codesign --verify --strict "$app"
codesign --verify --strict "$installer"

# The DMG's window: the background, and the installer's icon where the background leaves room for it (dmg-background.html).
cat > "$WORK/dmg.py" << 'PY'
import os.path
files = [defines["installer"]]
background = defines["background"]
window_rect = ((200, 434), (640, 428))
icon_size = 128
icon_locations = {os.path.basename(defines["installer"]): (150, 200)}
text_size = 13   # Finder's own; dmgbuild takes 16
format = "UDZO"
PY
name="XRClaw-$version.dmg"
uvx -q --from dmgbuild==2.0.0 dmgbuild -s "$WORK/dmg.py" -D installer="$installer" -D background="$WORK/src/xr-claw-installer/dmg-background.tiff" \
    "XR Claw $version" "$WORK/$name" > "$WORK/dmgbuild.log" 2>&1 || { cat "$WORK/dmgbuild.log" >&2; die "dmgbuild could not build the DMG."; }
mkdir "$WORK/mnt"
hdiutil attach -quiet -nobrowse -readonly -mountpoint "$WORK/mnt" "$WORK/$name" || die "could not open the finished DMG."
background=y
[ -f "$WORK/mnt/.background.tiff" ] && grep -q backgroundImageAlias "$WORK/mnt/.DS_Store" || background=n
[ $background = y ] || die "the window of the finished DMG has no background."
mkdir -p "$out"
find "$out" -maxdepth 1 -type f -name 'XRClaw-*.dmg' ! -name "$name" -exec rm -f {} +
mv "$WORK/$name" "$out/$name"
echo "$out/$name"
