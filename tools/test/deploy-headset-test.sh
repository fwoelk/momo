#!/usr/bin/env bash
# Runs tools/deploy-headset.sh against fake adb, unity, curl and aapt2 commands.
#   tools/test/deploy-headset-test.sh
set -euo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d)
# The fake unity writes into the real Builds/: remember what was there, so only that survives.
had_dev=0 had_release=0 had_last=0
[ -f "$repo/Builds/XRClaw-dev-v0.0.0-1-gfake.apk" ] && had_dev=1
[ -f "$repo/Builds/XRClaw-v0.0.0-rc1.apk" ] && had_release=1
[ -f "$repo/Builds/last-apk.txt" ] && had_last=1
cleanup() {
    rm -rf "$fake"
    if [ $had_dev = 0 ]; then rm -f "$repo/Builds/XRClaw-dev-v0.0.0-1-gfake.apk"; fi
    if [ $had_release = 0 ]; then rm -f "$repo/Builds/XRClaw-v0.0.0-rc1.apk"; fi
    if [ $had_last = 0 ]; then rm -f "$repo/Builds/last-apk.txt"; fi
    return 0
}
trap cleanup EXIT
mkdir -p "$repo/Builds"; : > "$repo/Builds/XRClaw-dev-v0.0.0-1-gfake.apk"

log="$fake/calls.log"

cat > "$fake/adb" <<SH
#!/usr/bin/env bash
echo "adb: \$*" >> "$log"
case "\$*" in
    devices) printf 'List of devices attached\nSER1\tdevice\n' ;;
    *getprop*model*) echo "Meta Quest 3S" ;;
    *getprop*sdk*) echo "32" ;;
    *dumpsys\ power*) if [ -f "$fake/awake" ]; then echo "mWakefulness=Awake"; else echo "mWakefulness=Asleep"; fi ;; # asleep unless a test wakes it
    *logcat\ -d*) if [ -f "$fake/hang" ]; then echo "I Unity   : state XR_SESSION_STATE_IDLE->XR_SESSION_STATE_READY"; else echo "I Unity   : XR Claw v0.0.0: the scene has started"; fi ;;
    *reverse*) echo "reverse: \$*" ;;
    *monkey*) echo "OK" ;;
    *pm\ path*) [ -f "$fake/not-installed" ] || echo "package:/data/app/de.hawkiel.xrclaw.dev/base.apk" ;;
    *uninstall*) if [ -f "$fake/uninstall-fails" ]; then echo "Failure"; exit 1; fi; echo "Success" ;;
    *install*) echo "Success" ;;
    *push*) echo "pushed" ;;
    *mkdir*) echo "mkdir" ;;
    *nc*) echo "HTTP/1.1 200 OK" ;;
    *) echo "adb mock: \$*" ;;
esac
SH

cat > "$fake/unity" <<SH
#!/usr/bin/env bash
echo "unity: \$*" >> "$log"
mkdir -p "$repo/Builds"
case "\$*" in
    *"-executeMethod HeadsetBuild.Build -logFile"*) p="Builds/XRClaw-v0.0.0-rc1.apk" ;;
    *) p="Builds/XRClaw-dev-v0.0.0-1-gfake.apk" ;;
esac
touch "$repo/\$p"
printf '%s' "\$p" > "$repo/Builds/last-apk.txt"
exit 0
SH

cat > "$fake/aapt2" <<SH
#!/usr/bin/env bash
echo "aapt2: \$*" >> "$log"
[ -f "$fake/no-aapt2" ] && exit 1
echo "\${FAKE_PACKAGE:-de.hawkiel.xrclaw.dev}"
SH

cat > "$fake/curl" <<SH
#!/usr/bin/env bash
echo "curl: \$*" >> "$log"
if [ -f "$fake/services-down" ]; then printf "000"; else printf "200"; fi
SH

# pgrep: finds an Editor only when $fake/holder holds a PID (the real pgrep would find the Editor of this checkout).
cat > "$fake/pgrep" <<SH
#!/usr/bin/env bash
[ -f "$fake/holder" ] && cat "$fake/holder"
exit 0
SH

chmod +x "$fake"/*

pass=0 fail=0
PKG=de.hawkiel.xrclaw.dev

# run <script arguments>: the script against the fakes; the fake aapt2 reports $PKG as the APK's package id.
run() {
    env FAKE_PACKAGE="$PKG" OPENCLAW_GATEWAY_TOKEN="test-token" ADB="$fake/adb" UNITY="$fake/unity" AAPT2="$fake/aapt2" PATH="$fake:$PATH" "$repo/tools/deploy-headset.sh" "$@" 2>&1
}

check() {
    local name=$1 unity_method=$2 expect_install=$3
    > "$log"
    local out; out=$(run ${ARGS:-}) || true
    local calls=$(cat "$log" 2>/dev/null || true)

    local ok=1
    if [ -n "$unity_method" ]; then
        if ! grep -q "unity:.*-executeMethod $unity_method" <<<"$calls"; then
            echo "FAIL: $name - expected unity method $unity_method"
            ok=0
        fi
    else
        if grep -q "unity:" <<<"$calls"; then
            echo "FAIL: $name - expected no unity call"
            ok=0
        fi
    fi

    if [ "$expect_install" = 1 ]; then
        if ! grep -q "adb: install -r -g" <<<"$calls"; then
            echo "FAIL: $name - expected adb install"
            ok=0
        fi
    else
        if grep -q "adb: install" <<<"$calls"; then
            echo "FAIL: $name - expected no adb install"
            ok=0
        fi
    fi

    if [ $ok = 1 ]; then
        pass=$((pass+1))
        echo "ok   $name"
    else
        fail=$((fail+1))
        echo "FAIL: $name"
    fi
}

# 1. Help message contains new flags
check_help() {
    local out; out=$("$repo/tools/deploy-headset.sh" -h)
    if grep -q -- "--dev" <<<"$out" && grep -q -- "--release" <<<"$out" && grep -q -- "--package" <<<"$out" && grep -q -- "--patch" <<<"$out" && grep -q -- "--no-install" <<<"$out" && grep -q -- "--reinstall" <<<"$out" && grep -q -- "--fastdeploy" <<<"$out" && grep -q -- "--skip" <<<"$out" && grep -q -- "--build-only" <<<"$out"; then
        pass=$((pass+1))
        echo "ok   help message documents flags"
    else
        fail=$((fail+1))
        echo "FAIL: help message missing new flags"
    fi
}
check_help

# 2. A run with no flags builds the dev APK and runs adb install
ARGS="--no-launch" check "default build is the dev build" "HeadsetBuild.BuildDev" 1

# 3. --dev builds the dev APK
ARGS="--dev --no-launch" check "--dev flag" "HeadsetBuild.BuildDev" 1

# 4. --release builds the release APK
ARGS="--release --no-launch" check "--release flag" "HeadsetBuild.Build" 1

# 5. --patch uses HeadsetBuild.BuildPatch and skips adb install
ARGS="--patch --no-launch" check "--patch flag builds patch and skips install" "HeadsetBuild.BuildPatch" 0

# 6. --no-install skips adb install
ARGS="--no-install --no-launch" check "--no-install flag" "HeadsetBuild.BuildDev" 0

# 7. --no-build skips unity execution
ARGS="--no-build --no-launch" check "--no-build flag" "" 1

# 8. --no-build --no-install skips unity and adb install
ARGS="--no-build --no-install --no-launch" check "--no-build --no-install flag" "" 0

# 9. --fastdeploy adds --fastdeploy flag to adb install
> "$log"
run --no-build --no-launch --fastdeploy >/dev/null 2>&1 || true
if grep -q "adb: install -r -g --fastdeploy" "$log"; then
    pass=$((pass+1))
    echo "ok   --fastdeploy flag passes to adb install"
else
    fail=$((fail+1))
    echo "FAIL: --fastdeploy did not pass to adb install"
fi

# 10. --skip skips nc and curl checks
> "$log"
run --no-build --no-launch --skip >/dev/null 2>&1 || true
if grep -q "curl:" "$log" || grep -Eq "(^|[ ;|])nc( |$)" "$log"; then
    fail=$((fail+1))
    echo "FAIL: --skip unexpectedly ran curl or nc checks"
else
    pass=$((pass+1))
    echo "ok   --skip skips service checks"
fi

# 11. --reinstall calls adb uninstall before install, for the dev id from the APK
> "$log"
run --no-build --no-launch --reinstall >/dev/null 2>&1 || true
uninstall_line=$(grep -n "adb: uninstall de.hawkiel.xrclaw.dev" "$log" | head -1 | cut -d: -f1 || true)
install_line=$(grep -n "adb: install -r -g" "$log" | head -1 | cut -d: -f1 || true)
if [ -n "$uninstall_line" ] && [ -n "$install_line" ] && [ "$uninstall_line" -lt "$install_line" ]; then
    pass=$((pass+1))
    echo "ok   --reinstall calls adb uninstall before install"
else
    fail=$((fail+1))
    echo "FAIL: --reinstall did not call adb uninstall before adb install"
fi

# 12. The package id comes from the APK, not from the source: a release APK's id is used for uninstall, token and launch
> "$log"; : > "$fake/release.apk"; PKG=de.hawkiel.xrclaw.v0_3_0
run --no-build --apk "$fake/release.apk" --reinstall >/dev/null 2>&1 || true
PKG=de.hawkiel.xrclaw.dev
if grep -q "adb: uninstall de.hawkiel.xrclaw.v0_3_0" "$log" \
        && grep -q "Android/data/de.hawkiel.xrclaw.v0_3_0/files/OpenClawToken.txt" "$log"; then
    pass=$((pass+1))
    echo "ok   the id of --apk is used for uninstall and the token"
else
    fail=$((fail+1))
    echo "FAIL: --apk's id was not used (got: $(grep -o 'Android/data/[^/]*' "$log" | head -1))"
fi

# 12b. --no-build installs the newest dev APK, not an older one or a release
> "$log"; touch -t 200001010000 "$repo/Builds/XRClaw-dev-v0.0.0-0-gold.apk"
run --no-build --no-launch >/dev/null 2>&1 || true
rm -f "$repo/Builds/XRClaw-dev-v0.0.0-0-gold.apk"
if grep -q "adb: install .*Builds/XRClaw-dev-v0.0.0-1-gfake.apk" "$log"; then
    pass=$((pass+1))
    echo "ok   --no-build installs the newest dev APK"
else
    fail=$((fail+1))
    echo "FAIL: --no-build did not install the newest dev APK (got: $(grep 'adb: install' "$log"))"
fi

# 13. --no-install --package names the app when no APK is installed
> "$log"
run --no-build --no-install --package com.example.branch >/dev/null 2>&1 || true
if grep -q "Android/data/com.example.branch/files/OpenClawToken.txt" "$log" && ! grep -q "adb: install" "$log"; then
    pass=$((pass+1))
    echo "ok   --package names the token folder without an APK"
else
    fail=$((fail+1))
    echo "FAIL: --package did not name the token folder"
fi

# 14. Without an APK and without --package, the dev id from HeadsetBuild.cs is the default
> "$log"
run --no-build --no-install >/dev/null 2>&1 || true
if grep -q "Android/data/de.hawkiel.xrclaw.dev/files/OpenClawToken.txt" "$log"; then
    pass=$((pass+1))
    echo "ok   the dev id is the default without an APK"
else
    fail=$((fail+1))
    echo "FAIL: the dev id was not the default without an APK"
fi

# 15. --apk and --package together, and --package with an install step, are rejected before adb is called
for bad in "--apk $fake/release.apk --package com.example.branch" "--package com.example.branch"; do
    > "$log"
    code=0
    run --no-build --no-launch $bad >/dev/null 2>&1 || code=$?
    if [ "$code" = 2 ] && [ ! -s "$log" ]; then
        pass=$((pass+1))
        echo "ok   '$bad' is rejected"
    else
        fail=$((fail+1))
        echo "FAIL: '$bad' was not rejected (exit $code)"
    fi
done

# 16. An unreadable APK stops before adb
> "$log"; touch "$fake/no-aapt2"
code=0
out=$(run --no-build --no-launch 2>&1) || code=$?
rm -f "$fake/no-aapt2"
if [ "$code" = 1 ] && grep -q "cannot read the package id" <<<"$out" && ! grep -q "adb: install" "$log"; then
    pass=$((pass+1))
    echo "ok   an unreadable APK stops before adb"
else
    fail=$((fail+1))
    echo "FAIL: an unreadable APK did not stop (exit $code)"
fi

# 17. --reinstall with --no-install or --patch is rejected and does nothing
for combo in "--no-install" "--patch"; do
    > "$log"
    code=0
    run --no-build --no-launch $combo --reinstall >/dev/null 2>&1 || code=$?
    if [ "$code" = 2 ] && [ ! -s "$log" ]; then
        pass=$((pass+1))
        echo "ok   --reinstall $combo is rejected"
    else
        fail=$((fail+1))
        echo "FAIL: --reinstall $combo was not rejected (exit $code)"
    fi
done

# 18. --reinstall skips the uninstall when the app is not installed
> "$log"; touch "$fake/not-installed"
run --no-build --no-launch --reinstall >/dev/null 2>&1 || true
rm -f "$fake/not-installed"
if ! grep -q "adb: uninstall" "$log" && grep -q "adb: install -r -g" "$log"; then
    pass=$((pass+1))
    echo "ok   --reinstall installs without uninstall when the app is not installed"
else
    fail=$((fail+1))
    echo "FAIL: --reinstall tried to uninstall an app that is not installed"
fi

# 19. --reinstall stops when the uninstall fails
> "$log"; touch "$fake/uninstall-fails"
code=0
run --no-build --no-launch --reinstall >/dev/null 2>&1 || code=$?
rm -f "$fake/uninstall-fails"
if [ "$code" = 1 ] && ! grep -q "adb: install -r -g" "$log"; then
    pass=$((pass+1))
    echo "ok   --reinstall stops when the uninstall fails"
else
    fail=$((fail+1))
    echo "FAIL: --reinstall went on after a failed uninstall (exit $code)"
fi

# 20. --build-only runs the dev build, names the APK and skips all adb calls
> "$log"
out=$(run --build-only 2>&1) || true
if grep -q "unity:.*-executeMethod HeadsetBuild.BuildDev" "$log" && ! grep -q "adb:" "$log" && grep -q "APK: .*Builds/XRClaw-dev-v0.0.0-1-gfake.apk" <<<"$out"; then
    pass=$((pass+1))
    echo "ok   --build-only runs unity, names the APK and makes no adb calls"
else
    fail=$((fail+1))
    echo "FAIL: --build-only failed to run unity, name the APK or made adb calls"
fi

# 21. --build-only --release runs HeadsetBuild.Build and names its APK
> "$log"
out=$(run --build-only --release 2>&1) || true
if grep -q "unity:.*-executeMethod HeadsetBuild.Build -logFile" "$log" && ! grep -q "adb:" "$log" && grep -q "APK: .*Builds/XRClaw-v0.0.0-rc1.apk" <<<"$out"; then
    pass=$((pass+1))
    echo "ok   --build-only --release runs HeadsetBuild.Build and names its APK"
else
    fail=$((fail+1))
    echo "FAIL: --build-only --release did not run HeadsetBuild.Build or name its APK"
fi

# 22. --build-only invalid combinations
for combo in "--no-build" "--reinstall" "--patch"; do
    > "$log"
    code=0
    run --build-only $combo >/dev/null 2>&1 || code=$?
    if [ "$code" = 2 ] && [ ! -s "$log" ]; then
        pass=$((pass+1))
        echo "ok   --build-only $combo is rejected"
    else
        fail=$((fail+1))
        echo "FAIL: --build-only $combo was not rejected (exit $code)"
    fi
done

# 23. A build stops before it starts when an Editor has the project open
> "$log"; echo 4242 > "$fake/holder"
code=0
out=$(run --no-launch 2>&1) || code=$?
rm -f "$fake/holder"
if [ "$code" = 1 ] && grep -q "PID 4242" <<<"$out" && ! grep -q "unity:" "$log"; then
    pass=$((pass+1))
    echo "ok   a build stops when an Editor has the project open"
else
    fail=$((fail+1))
    echo "FAIL: a build did not stop for an open Editor (exit $code)"
fi

# 24. A build stops before it starts when the XR Claw Server is down, unless --skip
> "$log"; touch "$fake/services-down"
code=0
out=$(run --no-launch 2>&1) || code=$?
if [ "$code" = 1 ] && grep -q "start-xr-claw-services.sh" <<<"$out" && ! grep -q "unity:" "$log"; then
    pass=$((pass+1))
    echo "ok   a build stops when the XR Claw Server is down"
else
    fail=$((fail+1))
    echo "FAIL: a build did not stop for down services (exit $code)"
fi
> "$log"
run --no-launch --skip >/dev/null 2>&1 || true
rm -f "$fake/services-down"
if grep -q "unity:.*-executeMethod HeadsetBuild.BuildDev" "$log"; then
    pass=$((pass+1))
    echo "ok   --skip builds although the XR Claw Server is down"
else
    fail=$((fail+1))
    echo "FAIL: --skip did not build with the services down"
fi

# 20. After the launch, a scene that starts is reported; an app stuck at XR_SESSION_STATE_READY fails with the fix (#275)
touch "$fake/awake"
out=$(SCENE_WAIT_SECONDS=1 run --no-build --no-install --skip) && code=0 || code=$?
if [ $code = 0 ] && grep -q "the scene runs" <<<"$out"; then
    pass=$((pass+1))
    echo "ok   a scene that starts is reported"
else
    fail=$((fail+1))
    echo "FAIL: a scene that starts was not reported (exit $code)"
fi
touch "$fake/hang"
out=$(SCENE_WAIT_SECONDS=1 run --no-build --no-install --skip) && code=0 || code=$?
if [ $code != 0 ] && grep -q "XR_SESSION_STATE_READY" <<<"$out" && grep -q "Library/Bee/Android" <<<"$out"; then
    pass=$((pass+1))
    echo "ok   an app stuck at XR_SESSION_STATE_READY fails with the fix"
else
    fail=$((fail+1))
    echo "FAIL: an app stuck at XR_SESSION_STATE_READY did not fail with the fix (exit $code)"
fi
rm -f "$fake/awake" "$fake/hang"

echo "$pass passed, $fail failed"
[ $fail = 0 ]
