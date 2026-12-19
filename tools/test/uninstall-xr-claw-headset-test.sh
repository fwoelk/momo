#!/usr/bin/env bash
# Runs tools/uninstall-xr-claw-headset.sh against a stub adb (#324): it removes the release apps of the XR Claw client (all, or the
# version named), leaves the development app alone unless it is named (dev), and stops when no headset is attached.
#   tools/test/uninstall-xr-claw-headset-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT
unset ADB ANDROID_SERIAL

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

fresh() {
    d=$(mktemp -d "$scratch/case.XXXXXX"); mkdir -p "$d/bin" "$d/editors"; : > "$d/calls"
    cat > "$d/bin/adb" <<'SH'
#!/bin/sh
echo "adb $*" >> "$CALLS"
case $1 in
    devices) printf 'List of devices attached\n%b' "${FAKE_DEVICES-HEAD123\tdevice\n}" ;;
    shell) printf '%b' "${FAKE_PACKAGES-package:de.hawkiel.xrclaw.v0_4_0\npackage:de.hawkiel.xrclaw.v0_5_0\npackage:de.hawkiel.xrclaw.dev\npackage:com.other.app\n}" ;;
esac
SH
    chmod +x "$d/bin/adb"
}
run() {
    out=$(PATH="$d/bin:/usr/bin:/bin" CALLS="$d/calls" UNITY_EDITORS_DIR="$d/editors" bash "$repo/tools/uninstall-xr-claw-headset.sh" "$@" 2>&1); code=$?
}
called() { grep -q -- "$1" "$d/calls"; }

fresh; run
assert "no argument: it succeeds" [ $code = 0 ]
assert "it uninstalls every release app" bash -c "grep -qx 'adb uninstall de.hawkiel.xrclaw.v0_4_0' '$d/calls' && grep -qx 'adb uninstall de.hawkiel.xrclaw.v0_5_0' '$d/calls'"
assert "it leaves the development app and other apps alone" bash -c "! grep -q 'uninstall de.hawkiel.xrclaw.dev\|uninstall com.other' '$d/calls'"
fresh; run v0.4.0
assert "a version: only that app goes" bash -c "grep -qx 'adb uninstall de.hawkiel.xrclaw.v0_4_0' '$d/calls' && ! grep -q 'v0_5_0' <(grep uninstall '$d/calls')"
fresh; run dev
assert "dev: only the development app goes" bash -c "grep -qx 'adb uninstall de.hawkiel.xrclaw.dev' '$d/calls' && [ \$(grep -c uninstall '$d/calls') = 1 ]"
fresh; run dev
assert "dev: it succeeds" [ $code = 0 ]
fresh; FAKE_PACKAGES='package:de.hawkiel.xrclaw.v0_4_0\n' run dev
assert "dev not installed: it says so and fails" [ $code != 0 -a "${out/xrclaw.dev is not installed/}" != "$out" ]
fresh; run v0.6.0
assert "a version that is not installed: it says so and fails" [ $code != 0 ]
assert "... and the message names the app once" [ "${out/v0_6_0 is not installed/}" != "$out" ]
fresh; run 0.4.0
assert "a version without the v is accepted" called 'uninstall de.hawkiel.xrclaw.v0_4_0'
fresh; run nonsense
assert "a bad version is refused" [ $code != 0 ]
fresh; FAKE_DEVICES='' run
assert "no headset: it stops" [ $code != 0 ]
assert "... and uninstalls nothing" bash -c "! grep -q uninstall '$d/calls'"
fresh; rm "$d/bin/adb"; run
assert "no adb: it stops and names the download" [ $code != 0 -a "${out/platform-tools/}" != "$out" ]

echo "$pass passed, $fail failed"
[ $fail = 0 ]
