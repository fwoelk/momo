#!/usr/bin/env bash
# Runs tools/build-xr-claw-installer.sh against a scratch git repo: the DMG holds Install XR Claw.app only (#447), with XR Claw.app, the
# installer script, VERSION and the files of the XR Claw Server package, the OpenClaw Server package, the APK of the same version and
# the headset scripts in its bundle, both apps signed ad hoc, and the background with the steps to allow it; it refuses a secret (#410).
# Needs uv, and the network the first time (dmgbuild).
#   tools/test/build-xr-claw-installer-test.sh
set -euo pipefail
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(cd "$(mktemp -d)" && pwd -P)
trap '[ ! -d "$scratch/mnt/Install XR Claw.app" ] || hdiutil detach -quiet "$scratch/mnt" || true; rm -rf "${scratch:?}"' EXIT

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

r="$scratch/repo"
mkdir -p "$r/tools/voice_analysis" "$r/tools/tts" "$r/tray" "$r/xr-claw-server-package" "$r/dist" "$r/UserSettings"
cp "$repo/tools/build-xr-claw-server-package.sh" "$repo/tools/package.sh" "$r/tools/" 2>/dev/null || true
for f in xr-claw-server-package/install-xr-claw-server.sh xr-claw-server-package/uninstall-xr-claw-server.sh start-xr-claw-services.sh xr-claw-autostart.sh; do echo '#!/bin/sh' > "$r/$f"; chmod +x "$r/$f"; done
# A stub build of XR Claw.app (#400): the real one needs Rust and minutes.
cat > "$r/tools/build-tray.sh" <<'STUB'
#!/bin/sh
app="$(cd "$(dirname "$0")/.." && pwd)/tray/src-tauri/target/release/bundle/macos/XR Claw.app/Contents"
mkdir -p "$app/MacOS" && echo "app ${XR_CLAW_VERSION:-}" > "$app/MacOS/xr-claw-tray" && chmod +x "$app/MacOS/xr-claw-tray"
printf '<?xml version="1.0" encoding="UTF-8"?>\n<plist version="1.0"><dict><key>CFBundleExecutable</key><string>xr-claw-tray</string><key>CFBundleIdentifier</key><string>test.xr-claw</string></dict></plist>\n' > "$app/Info.plist"
STUB
chmod +x "$r/tools/build-tray.sh"
# A stub build of Install XR Claw.app (#447), as of XR Claw.app.
cat > "$r/tools/build-install-xr-claw-app.sh" <<'STUB'
#!/bin/sh
app="$(cd "$(dirname "$0")/.." && pwd)/tray/installer/src-tauri/target/release/bundle/macos/Install XR Claw.app/Contents"
mkdir -p "$app/MacOS" && echo "installer window" > "$app/MacOS/install-xr-claw" && chmod +x "$app/MacOS/install-xr-claw"
printf '<?xml version="1.0" encoding="UTF-8"?>\n<plist version="1.0"><dict><key>CFBundleExecutable</key><string>install-xr-claw</string><key>CFBundleIdentifier</key><string>test.xr-claw-installer</string></dict></plist>\n' > "$app/Info.plist"
STUB
chmod +x "$r/tools/build-install-xr-claw-app.sh"
mkdir -p "$scratch/cargo"; printf '#!/bin/sh\n' > "$scratch/cargo/cargo"; chmod +x "$scratch/cargo/cargo"
echo "readme" > "$r/xr-claw-server-package/README.md"
for f in tools/xrclaw-paths.sh tools/xrclaw-account-bootstrap.sh tools/openclaw-server-ssh.sh tools/openclaw-server.sh tools/adb.sh tools/unity-env.sh tools/headset-logcat.sh tools/switch-mode.sh tray/app-icon.png tools/voice_analysis/voice_analysis_server.py tools/tts/tts_server.py tools/other.sh; do echo "$f" > "$r/$f"; done
printf 'tok-1234567890abcdef\n' > "$r/UserSettings/OpenClawToken.txt"
printf 'UserSettings/\nBuilds/\n' > "$r/.gitignore"
# For the DMG.
cp "$repo/tools/build-xr-claw-installer.sh" "$repo/tools/build-openclaw-server-package.sh" "$r/tools/" 2>/dev/null || true
mkdir -p "$r/xr-claw-installer" "$r/openclaw-server-package" "$r/agent" "$r/openclaw-plugin" "$r/Builds"
echo '#!/bin/sh' > "$r/xr-claw-installer/install-xr-claw.sh"; chmod +x "$r/xr-claw-installer/install-xr-claw.sh"
echo "background" > "$r/xr-claw-installer/dmg-background.tiff"
for f in tools/install-xr-claw-headset.sh tools/uninstall-xr-claw-headset.sh openclaw-server-package/install.sh agent/SOUL.md openclaw-plugin/package.json; do echo "$f" > "$r/$f"; done
git -C "$r" init -q -b main
git -C "$r" config user.email "test@example.com"; git -C "$r" config user.name "Test"
mkdir -p "$r/dist"; echo other > "$r/dist/xr-claw-openclaw-server-v0.tar.gz"
git -C "$r" add -A; git -C "$r" commit -q -m v1; git -C "$r" tag v1

git -C "$r" status --short | grep -q . && { echo "scratch repo not clean"; exit 1; }
export PATH="$scratch/cargo:$PATH"

# --- the XR Claw Installer DMG (#410) -------------------------------------------------------------------------------
dmg() { "$r/tools/build-xr-claw-installer.sh" "$@" > "$scratch/log3" 2>&1; }
contents() { (cd "$scratch/mnt" && find . \( -type f -o -type l \) ! -path './.fseventsd/*' | sed 's|^\./||' | grep -v '_CodeSignature' | LC_ALL=C sort | tr '\n' '|'); }
detach() { hdiutil detach -quiet "$scratch/mnt"; }
attach() { mkdir -p "$scratch/mnt"; hdiutil attach -quiet -nobrowse -readonly -mountpoint "$scratch/mnt" "$1"; }

mkdir -p "$scratch/dmg"
assert "without the APK of this version: refused" bash -c "! '$r/tools/build-xr-claw-installer.sh' --output '$scratch/dmg' > '$scratch/log3' 2>&1"
assert "... it names the APK it needs, and leaves no DMG" bash -c "grep -q 'Builds/XRClaw-v1.apk' '$scratch/log3' && [ -z \"\$(ls '$scratch/dmg')\" ]"
echo apk-v0 > "$r/Builds/XRClaw-v0.apk"
assert "the APK of another version does not count" bash -c "! '$r/tools/build-xr-claw-installer.sh' --output '$scratch/dmg' > /dev/null 2>&1"

echo apk-v1 > "$r/Builds/XRClaw-v1.apk"
echo old > "$r/dist/XRClaw-v0.dmg"
dmg || { cat "$scratch/log3"; true; }
assert "one command builds dist/XRClaw-<version>.dmg" [ -f "$r/dist/XRClaw-v1.dmg" ]
assert "the earlier DMG is gone" [ ! -e "$r/dist/XRClaw-v0.dmg" ]
assert "the OpenClaw Server package in dist/ stays" [ -f "$r/dist/xr-claw-openclaw-server-v0.tar.gz" ]
attach "$r/dist/XRClaw-v1.dmg"
i="Install XR Claw.app/Contents"
p="$i/Resources/payload"
a="$p/XR Claw.app"
f="$p/files"
want=".DS_Store|.background.tiff|$i/Info.plist|$i/MacOS/install-xr-claw|$p/VERSION|$a/Contents/Info.plist|$a/Contents/MacOS/xr-claw-tray|$a/Contents/Resources/VERSION|"
for x in README.md XRClaw-v1.apk install-xr-claw-headset.sh install-xr-claw-server.sh start-xr-claw-services.sh tools/adb.sh tools/headset-logcat.sh tools/openclaw-server-ssh.sh tools/openclaw-server.sh tools/switch-mode.sh tools/tts/tts_server.py tools/unity-env.sh tools/voice_analysis/voice_analysis_server.py tools/xrclaw-account-bootstrap.sh tools/xrclaw-paths.sh tray/app-icon.png uninstall-xr-claw-headset.sh uninstall-xr-claw-server.sh xr-claw-autostart.sh xr-claw-openclaw-server-v1.tar.gz; do want="$want$f/$x|"; done
want="$want$p/install-xr-claw.sh|"
assert "it holds Install XR Claw.app only, with XR Claw.app, the script, the XR Claw Server files, the OpenClaw Server package, the APK and the headset scripts inside" [ "$(contents)" = "$want" ]
assert "... and the background with the steps to allow it" cmp -s "$scratch/mnt/.background.tiff" "$r/xr-claw-installer/dmg-background.tiff"
# window <.DS_Store>: the background type (2 is an image), whether it names the image, and the icon size that Finder reads from it (#475).
window() {
    python3 -I - "$1" <<'PY'
import plistlib, re, sys
data = open(sys.argv[1], "rb").read()
for m in re.finditer(b"bplist00", data):
    view = plistlib.loads(data[m.start():m.start() + int.from_bytes(data[m.start() - 4:m.start()], "big")])
    if "backgroundType" in view:
        print(view["backgroundType"], b".background.tiff" in view.get("backgroundImageAlias", b""), int(view["iconSize"]))
PY
}
assert "the DMG's window shows the background, with a large icon (#475)" [ "$(window "$scratch/mnt/.DS_Store" 2>&1)" = "2 True 128" ]
place() { uvx -q --from dmgbuild==2.0.0 python -c 'import sys, ds_store; print(*ds_store.DSStore.open(sys.argv[1], "r")["Install XR Claw.app"]["Iloc"])' "$1"; }
assert "... and the installer where the background leaves room for it" [ "$(place "$scratch/mnt/.DS_Store" 2>&1)" = "150 200" ]
assert "XR Claw.app and the payload have the same version" bash -c "[ \"\$(cat '$scratch/mnt/$p/VERSION')\" = v1 ] && [ \"\$(cat '$scratch/mnt/$a/Contents/Resources/VERSION')\" = v1 ] && grep -qx 'app v1' '$scratch/mnt/$a/Contents/MacOS/xr-claw-tray'"
assert "XR Claw.app is signed ad hoc, with its contents" bash -c "codesign --verify --strict '$scratch/mnt/$a' && codesign -dv '$scratch/mnt/$a' 2>&1 | grep -q 'Signature=adhoc'"
assert "Install XR Claw.app is signed ad hoc, with its contents" bash -c "codesign --verify --strict '$scratch/mnt/Install XR Claw.app' && codesign -dv '$scratch/mnt/Install XR Claw.app' 2>&1 | grep -q 'Signature=adhoc'"
assert "the installer script is executable" [ -x "$scratch/mnt/$p/install-xr-claw.sh" ]
assert "the scripts are executable" [ -x "$scratch/mnt/$f/install-xr-claw-server.sh" -a -x "$scratch/mnt/$f/xr-claw-autostart.sh" ]
assert "the OpenClaw Server package is complete" bash -c "tar -tzf '$scratch/mnt/$f/xr-claw-openclaw-server-v1.tar.gz' | grep -q install.sh"
detach

# A dmgbuild that leaves the background out and reports success.
mkdir -p "$scratch/no-background"
printf '#!/bin/sh\nfor a; do case $a in */dmg.py) sed -i "" "/^background/d" "$a" ;; esac; done\nexec "%s" "$@"\n' "$(command -v uvx)" > "$scratch/no-background/uvx"
chmod +x "$scratch/no-background/uvx"
echo earlier > "$scratch/dmg/XRClaw-v0.dmg"
assert "a finished DMG without the background: refused (#475)" bash -c "! PATH='$scratch/no-background:$PATH' '$r/tools/build-xr-claw-installer.sh' --output '$scratch/dmg' > '$scratch/log3' 2>&1 && grep -q 'no background' '$scratch/log3'"
assert "... and the output folder stays as it was" [ "$(ls "$scratch/dmg")" = XRClaw-v0.dmg ]
rm -f "$scratch/dmg/"*

rm "$r/dist/XRClaw-v1.dmg"
assert "--apk takes another file, with a warning" bash -c "'$r/tools/build-xr-claw-installer.sh' --output '$scratch/dmg' --apk '$r/Builds/XRClaw-v0.apk' > '$scratch/log3' 2>&1 && grep -q 'Warning' '$scratch/log3' && [ -f '$scratch/dmg/XRClaw-v1.dmg' ]"
rm "$scratch/dmg/"*
git -C "$r" mv xr-claw-server-package/README.md xr-claw-server-package/README.md.tmp; git -C "$r" mv xr-claw-server-package/README.md.tmp xr-claw-server-package/README.md
echo "use tok-1234567890abcdef" >> "$r/xr-claw-server-package/README.md"
git -C "$r" commit -q -am secret; git -C "$r" tag -f v1 > /dev/null
assert "the token of UserSettings in a file of the app: refused" bash -c "! '$r/tools/build-xr-claw-installer.sh' --output '$scratch/dmg' > '$scratch/log3' 2>&1 && grep -q secret '$scratch/log3'"
assert "... and no DMG is left" [ -z "$(ls "$scratch/dmg")" ]
git -C "$r" reset -q --hard HEAD~1; git -C "$r" tag -f v1 > /dev/null
printf 'x\0tok-1234567890abcdef\0' > "$r/Builds/XRClaw-v1.apk"
assert "the token in a binary file: refused too" bash -c "! '$r/tools/build-xr-claw-installer.sh' --output '$scratch/dmg' > /dev/null 2>&1 && [ -z \"\$(ls '$scratch/dmg')\" ]"


echo "$pass passed, $fail failed"
[ $fail = 0 ]
