#!/usr/bin/env bash
# Builds the headset app (XRScene as an Android APK), installs it on the Quest 3S over the USB cable ("cable mode"),
# maps the service ports with `adb reverse`, pushes the OpenClaw Server token and checks that the headset reaches the XR Claw Server.
#
#   tools/deploy-headset.sh [--release] [--dev] [--no-build] [--no-launch] [--no-install] [--reinstall] [--apk <file>]
#                           [--package <id>] [--patch] [--fastdeploy] [--skip] [--build-only] [--wifi [<xr-claw-server-ip>]]
#
#   --dev          build the development APK (HeadsetBuild.BuildDev, the default): package de.hawkiel.xrclaw.dev,
#                  Builds/XRClaw-dev-<version>.apk. Its id is the default of the tools.
#   --release      build the release APK (HeadsetBuild.Build): package de.hawkiel.xrclaw.v<major>_<minor>_<patch> from the
#                  version, Builds/XRClaw-<version>.apk, one install per release line. Needs a
#                  vX.Y.Z version: tag the release first.
#   --build-only   build the APK and exit without checking or deploying to the headset.
#   --no-build     install the newest Builds/XRClaw-dev-*.apk (or --apk) instead of building. Use it when an Editor has
#                  the project open: Unity batch mode cannot build then; build with the menu XR Claw > Build headset APK.
#   --apk <file>   install that APK instead of the dev one; the package id is read from the APK with aapt2.
#   --package <id> the app to push the token to and to launch, when no APK is installed (with --no-install or --patch).
#                  Without it the id is HeadsetBuild.PackageId, the dev id. Not with --apk.
#   --no-launch    do not start the app.
#   --no-install   do not install the APK with adb install (e.g. when patched from the Editor or only updating token/config).
#   --reinstall    uninstall the app on the headset before installing (alias: --clean), which may refresh Quest's cached
#                  launcher tile (#135). Deletes the app's data folder; the token and UserSettings/xrclaw.json are pushed
#                  again. Not with --no-install or --patch.
#   --patch        build and apply an incremental patch (HeadsetBuild.BuildPatch). Unity streams the patch directly to
#                  the attached headset; full APK reinstall is skipped.
#   --fastdeploy   use adb install --fastdeploy to stream only modified APK chunks (#129).
#   --skip         skip the 4-port nc service checks (alias: --skip-checks, --quick) when repeating deploys (#129).
#   --wifi [<ip>]  Wi-Fi mode (ADR 0032), <ip> being the XR Claw Server address (default: the address of the laptop's Wi-Fi
#                  interface): pushes serviceHost=<ip> (and httpsPort when XRCLAW_HTTPS_PORT is non-default) in xrclaw.json
#                  and the local CA certificate (xrclaw-ca.crt from XRCLAW_TLS_DIR, default ~/.xrclaw/tls) instead of mapping
#                  ports with `adb reverse`, and checks HTTPS on XRCLAW_HTTPS_PORT (default 18443) plus headset TCP
#                  reachability. Needs ./start-xr-claw-services.sh --wifi.
#
# The token comes from OPENCLAW_GATEWAY_TOKEN or UserSettings/OpenClawToken.txt. It goes only into the app's data
# folder on the headset: not into the APK, not into git, not onto a command line. With several devices attached, set
# ANDROID_SERIAL. Environment: ADB, AAPT2, UNITY (paths of adb, aapt2 and the Unity executable). Before it builds, it
# stops when an Editor has the project open or the XR Claw Server does not answer. See docs/agents/headset-deploy.md.
set -euo pipefail

start_time=$(date +%s)
repo=$(cd "$(dirname "$0")/.." && pwd)
_explicit_tls_dir=${XRCLAW_TLS_DIR:-}
if [ -f "$(dirname "$0")/xrclaw-paths.sh" ]; then
    XRCLAW_APP_ROOT="$repo" . "$(dirname "$0")/xrclaw-paths.sh"
fi
. "$(dirname "$0")/unity-env.sh"
UNITY=${UNITY:-$editor/Unity.app/Contents/MacOS/Unity}
ports=(8080 8090 8100 18789)   # whisper, voice analysis server, TTS, gateway tunnel (cable mode)
https_port=${XRCLAW_HTTPS_PORT:-18443}
tls_dir=$(xrclaw_resolve_tls_dir "$_explicit_tls_dir")
ca_file=${XRCLAW_CA_FILE:-$tls_dir/caddy/pki/authorities/local/root.crt}
apk=$(ls -t "$repo"/Builds/XRClaw-dev-*.apk 2>/dev/null | head -1 || true)   # the newest dev build, for --no-build
build=1 launch=1 install=1 reinstall=0 fastdeploy=0 skip_checks=0 missing=0 wifi_host= wifi_auto=0 build_only=0
apk_given=0 pkg_given=0 package_arg=
method="HeadsetBuild.BuildDev"
# The dev id, the default when no APK is installed. Also the headset app's one place for the id (#229).
default_package=$(sed -n 's/.*PackageId = "\(.*\)";.*/\1/p' "$repo/Assets/Scripts/Editor/HeadsetBuild.cs")
octet='(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])'

while [ $# -gt 0 ]; do
    case $1 in
        --build-only) build_only=1 ;;
        --no-build) build=0 ;;
        --no-launch) launch=0 ;;
        --no-install) install=0 ;;
        --reinstall|--clean) reinstall=1 ;;
        --apk) apk=${2:?--apk needs a file}; build=0; apk_given=1; shift ;;
        --package) package_arg=${2:?--package needs an id}; pkg_given=1; shift ;;
        --wifi)
            if [ $# -gt 1 ] && [[ $2 != -* ]]; then
                wifi_host=$2
                [[ $wifi_host =~ ^($octet\.){3}$octet$ ]] || { echo "--wifi needs an IPv4 address (like 192.168.1.20), got: '$wifi_host'" >&2; exit 2; }
                shift
            else
                wifi_auto=1
            fi ;;
        --dev) method="HeadsetBuild.BuildDev" ;;
        --release) method="HeadsetBuild.Build" ;;
        --patch) method="HeadsetBuild.BuildPatch"; install=0 ;;
        --fastdeploy) fastdeploy=1 ;;
        --skip|--skip-checks|--quick) skip_checks=1 ;;
        -h|--help) sed -n '2,/^set -/{/^set -/!p;}' "$0"; exit 0 ;;
        *) echo "unknown option: $1" >&2; exit 2 ;;
    esac
    shift
done

if [ $wifi_auto = 1 ]; then
    wifi_device=$(networksetup -listallhardwareports 2>/dev/null | awk '/Wi-Fi|AirPort/{f=1} f&&/Device:/{print $2; exit}')
    wifi_host=$([ -z "$wifi_device" ] || ipconfig getifaddr "$wifi_device" 2>/dev/null || true)
    [ -n "$wifi_host" ] || { echo "--wifi: the laptop has no Wi-Fi address (${wifi_device:-no Wi-Fi interface}); pass --wifi <xr-claw-server-ip>" >&2; exit 2; }
    echo "--wifi: XR Claw Server address $wifi_host (Wi-Fi interface $wifi_device)"
fi

fail() { echo "ERROR: $*" >&2; exit 1; }
step() { echo; echo "== $*"; }

if [ $reinstall = 1 ] && [ $install = 0 ]; then
    echo "--reinstall needs the install step: it cannot be combined with --no-install or --patch" >&2
    exit 2
fi

if [ $build_only = 1 ]; then
    if [ $build = 0 ]; then
        echo "--build-only cannot be combined with --no-build or --apk" >&2
        exit 2
    fi
    if [ $reinstall = 1 ]; then
        echo "--build-only cannot be combined with --reinstall" >&2
        exit 2
    fi
    if [ -n "$wifi_host" ]; then
        echo "--build-only cannot be combined with --wifi" >&2
        exit 2
    fi
    if [ "$method" = "HeadsetBuild.BuildPatch" ]; then
        echo "--build-only cannot be combined with --patch (a patch is streamed directly to an attached headset)" >&2
        exit 2
    fi
fi

if [ $pkg_given = 1 ] && [ $apk_given = 1 ]; then
    echo "--package and --apk name the id twice: with an APK the id is read from it. Use one of them." >&2
    exit 2
fi
if [ $pkg_given = 1 ] && [ $install = 1 ]; then
    echo "--package needs --no-install or --patch: an installed APK carries its own id." >&2
    exit 2
fi
if [ -n "$wifi_host" ]; then
    if ! [[ $https_port =~ ^[0-9]+$ ]] || [ "$https_port" -lt 1 ] || [ "$https_port" -gt 65535 ]; then
        echo "XRCLAW_HTTPS_PORT must be a port between 1 and 65535, got: '$https_port'" >&2
        exit 2
    fi
fi

if [ $build_only = 0 ]; then
    [ -x "$ADB" ] || fail "adb not found at $ADB (set ADB, or install the Android Build Support module in Unity Hub)"

    step "Headset"
    serial=${ANDROID_SERIAL:-}   # when set, only that device counts
    listing=$("$ADB" devices)
    devices=$(awk -v s="$serial" 'NR>1 && $2=="device" && (s=="" || $1==s) {print $1}' <<<"$listing")
    unauthorized=$(awk -v s="$serial" 'NR>1 && $2=="unauthorized" && (s=="" || $1==s) {print $1}' <<<"$listing")
    [ -z "$serial" ] || grep -q "^$serial[[:space:]]" <<<"$listing" || fail "ANDROID_SERIAL=$serial is not attached. Attached: $(awk 'NR>1 && NF {print $1}' <<<"$listing" | tr '\n' ' ')"
    [ -z "$unauthorized" ] || fail "the headset has not allowed USB debugging: put it on and accept the dialog 'Allow USB debugging', then run again."
    [ -n "$devices" ] || fail "no headset on adb: connect the USB-C cable, switch the headset on, and close Quest Link / the Meta Horizon app if it holds the cable."
    if [ -z "${ANDROID_SERIAL:-}" ] && [ "$(echo "$devices" | wc -l)" -gt 1 ]; then
        fail "several devices attached, set ANDROID_SERIAL to one of: $(echo $devices)"
    fi
    adb() { "$ADB" "$@"; }
    echo "$(adb shell getprop ro.product.model | tr -d '\r') (API $(adb shell getprop ro.build.version.sdk | tr -d '\r'))"
    if [ -n "$wifi_host" ] && [ ! -s "$ca_file" ]; then
        fail "local CA certificate not found at $ca_file. Start the XR Claw Server in Wi-Fi mode (./start-xr-claw-services.sh --wifi) first so Caddy creates it."
    fi
fi

# Before a build that takes minutes, stop at what would fail it or the deploy after it: an Editor that holds the project, and
# XR Claw Server ports that are down (not with --skip or --wifi, which checks the headset side).
if [ $build = 1 ]; then
    holder=$(pgrep -f "[-]project[Pp]ath $repo( |\$)" | head -1 || true)
    if [ -n "$holder" ]; then
        parent=$(ps -o comm= -p "$(ps -o ppid= -p "$holder" | tr -d ' ')" 2>/dev/null | sed 's|.*/||' || true)
        fail "an Editor has this project open (PID $holder${parent:+, started by $parent}): the batch build cannot run. Close it, or build there (XR Claw > Build headset APK) and run with --no-build."
    fi
    if [ $build_only = 0 ] && [ $skip_checks = 0 ] && [ -z "$wifi_host" ]; then
        down=
        for port in "${ports[@]}"; do
            code=$(curl -s -o /dev/null -m 3 -w '%{http_code}' "http://127.0.0.1:$port/" || true)
            { [ -n "$code" ] && [ "$code" != 000 ]; } || down="$down $port"
        done
        [ -z "$down" ] || fail "nothing answers on the XR Claw Server at port(s)$down. Start the XR Claw Server with ./start-xr-claw-services.sh first (the build takes minutes), or run with --skip."
    fi
fi

if [ $build = 1 ]; then
    [ -x "$UNITY" ] || fail "Unity not found at $UNITY: install Unity ${editor##*/} (Unity Hub) or set UNITY_EDITOR_DIR / UNITY (now UNITY_EDITOR_DIR=$editor)."
    step "Build (XRScene, Android - $method)"
    mkdir -p "$repo/Logs"
    build_start=$(date +%s)
    if ! "$UNITY" -batchmode -quit -projectPath "$repo" -buildTarget Android -executeMethod "$method" \
            -logFile "$repo/Logs/headset-build.log"; then
        grep -i -m3 "another Unity instance\|error CS\|Build failed" "$repo/Logs/headset-build.log" >&2 || true
        fail "build failed, see Logs/headset-build.log. If an Editor has this project open, build there (XR Claw > Build headset APK) and run with --no-build."
    fi
    # Unity batchmode touches ProjectSettings.asset and Mobile_RPAsset.asset without semantic changes; restore them.
    git -C "$repo" checkout -- ProjectSettings/ProjectSettings.asset Assets/Settings/Mobile_RPAsset.asset 2>/dev/null || true
    echo "Build completed in $(( $(date +%s) - build_start ))s."
    # The build names its APK after its version.
    last=$( [ -f "$repo/Builds/last-apk.txt" ] && cat "$repo/Builds/last-apk.txt" || true )
    [ -n "$last" ] || fail "the build left no Builds/last-apk.txt: run the build again, or pass --apk."
    apk="$repo/$last"
fi

if [ $build_only = 1 ]; then
    echo
    echo "APK: $apk"
    echo "Finished in $(( $(date +%s) - start_time ))s."
    exit 0
fi

# The id comes from the APK this run installs (#229), not from the source. With no installed APK, --package names it,
# otherwise it is the dev id from HeadsetBuild.cs.
if [ $install = 1 ] || [ $apk_given = 1 ]; then
    [ -f "$apk" ] || fail "no APK at ${apk:-Builds/XRClaw-dev-*.apk} (a release build leaves Builds/XRClaw-<version>.apk: pass --apk)"
    { [ -n "${AAPT2:-}" ] && [ -x "$AAPT2" ]; } || fail "aapt2 not found (set AAPT2, or install the Android Build Support module in Unity Hub; looked in $editor/PlaybackEngines/AndroidPlayer/SDK/build-tools/*/aapt2)"
    package=$("$AAPT2" dump packagename "$apk" 2>/dev/null) || package=
    [ -n "$package" ] || fail "aapt2 at $AAPT2 cannot read the package id from $apk"
elif [ $pkg_given = 1 ]; then
    package=$package_arg
else
    package=$default_package
    [ -n "$package" ] || fail "cannot read PackageId from Assets/Scripts/Editor/HeadsetBuild.cs"
fi

if [ $install = 1 ]; then
    if [ $reinstall = 1 ]; then
        step "Uninstall (clean reinstall)"
        if adb shell pm path "$package" | grep -q '^package:'; then
            echo "uninstalling $package: this deletes the app's data folder; the token and UserSettings/xrclaw.json are pushed again below"
            adb uninstall "$package" || fail "adb uninstall $package failed"
        else
            echo "$package is not installed"
        fi
    fi

    step "Install"
    # -g grants the runtime permissions in the manifest, RECORD_AUDIO among them: the first run would otherwise not have it (#80).
    install_flags=(-r -g)
    [ $fastdeploy = 1 ] && install_flags+=(--fastdeploy)
    adb install "${install_flags[@]}" "$apk"
fi
adb logcat -G 4M || true   # the ring buffer is 256 KiB and VrApi fills it every second (#80)

if [ -z "$wifi_host" ]; then
    step "adb reverse"
    for port in "${ports[@]}"; do
        adb reverse "tcp:$port" "tcp:$port" >/dev/null
    done
    adb reverse --list
fi

step "OpenClaw Server token"
token_file=$(xrclaw_resolve_token_file "$repo/UserSettings/OpenClawToken.txt")
tmp=$(mktemp); trap 'rm -f "$tmp" "$tmp.json" "$tmp.ca" "${hdr:-}"' EXIT
if [ -n "${OPENCLAW_GATEWAY_TOKEN:-}" ]; then
    printf %s "$OPENCLAW_GATEWAY_TOKEN" > "$tmp"
    if [ -s "$token_file" ] && [ "$(tr -d '[:space:]' < "$token_file")" != "$(printf %s "$OPENCLAW_GATEWAY_TOKEN" | tr -d '[:space:]')" ]; then
        echo "WARNING: OPENCLAW_GATEWAY_TOKEN in your environment overrides a different UserSettings/OpenClawToken.txt (unset it to use the file)." >&2
    fi
elif [ -f "$token_file" ]; then tr -d '[:space:]' < "$token_file" > "$tmp"
else fail "no OpenClaw Server token: set OPENCLAW_GATEWAY_TOKEN or create UserSettings/OpenClawToken.txt"; fi
tr -d '[:space:]' < "$tmp" > "$tmp.t" && mv "$tmp.t" "$tmp"
[ -s "$tmp" ] || fail "the gateway token is empty (OPENCLAW_GATEWAY_TOKEN or UserSettings/OpenClawToken.txt): put the token in it."
data=/sdcard/Android/data/$package/files
adb shell mkdir -p "$data"
adb push "$tmp" "$data/OpenClawToken.txt" >/dev/null
echo "pushed to $data/OpenClawToken.txt ($(wc -c < "$tmp" | tr -d ' ') characters)"
# The app's settings (log level, audio recording); without the file the headset keeps what it has, or the defaults apply.
if [ -n "$wifi_host" ]; then
    # serviceHost (and non-default httpsPort) go into a copy: the Editor reads UserSettings/xrclaw.json too, and must keep 127.0.0.1.
    python3 -I - "$repo/UserSettings/xrclaw.json" "$wifi_host" "$https_port" > "$tmp.json" <<'PY' || fail "UserSettings/xrclaw.json is not a JSON object: fix or remove it."
import json, os, sys
path, host, port = sys.argv[1:]
settings = json.load(open(path)) if os.path.exists(path) else {}
if not isinstance(settings, dict): sys.exit(1)
settings["serviceHost"] = host
if port and port != "18443":
    settings["httpsPort"] = int(port)
print(json.dumps(settings, indent=2))
PY
    adb push "$tmp.json" "$data/xrclaw.json" >/dev/null
    port_note=
    [ "$https_port" = 18443 ] || port_note=", httpsPort $https_port"
    echo "pushed to $data/xrclaw.json (serviceHost $wifi_host$port_note)"
    intermediate_ca="$(dirname "$ca_file")/intermediate.crt"
    ca_push_file="$ca_file"
    if [ -s "$intermediate_ca" ]; then
        cat "$ca_file" "$intermediate_ca" > "$tmp.ca"
        ca_push_file="$tmp.ca"
    fi
    adb push "$ca_push_file" "$data/xrclaw-ca.crt" >/dev/null
    echo "pushed to $data/xrclaw-ca.crt"
elif [ -f "$repo/UserSettings/xrclaw.json" ]; then
    adb push "$repo/UserSettings/xrclaw.json" "$data/xrclaw.json" >/dev/null
    echo "pushed to $data/xrclaw.json"
else
    echo "no UserSettings/xrclaw.json: the headset keeps its xrclaw.json, if any"
fi

# headset_get <host> <port> <path> <send_token>: the first line of the reply to a raw HTTP/1.1 request, sent from the headset.
# toybox nc closes at once when stdin ends, hence the sleep; the gateway answers only HTTP/1.1 with a Host header. With
# send_token=1 the token comes from the headset's own file, never over a command line (ADR 0017).
headset_get() {
    local host=$1 port=$2 path=$3 send_token=$4 read_token= bearer=
    if [ "$send_token" = 1 ]; then
        read_token="t=\$(cat '$data/OpenClawToken.txt' 2>/dev/null); "
        bearer="[ -n \"\$t\" ] && printf 'Authorization: Bearer %s\r\n' \"\$t\"; "
    fi
    adb shell "${read_token}(printf 'GET $path HTTP/1.1\r\nHost: $host\r\nConnection: close\r\n'; ${bearer}printf '\r\n'; sleep 2) | nc -w 4 $host $port | head -n 1" | tr -d '\r'
}

if [ $skip_checks = 1 ]; then
    step "XR Claw Server (skipped checks)"
elif [ -n "$wifi_host" ]; then
    step "XR Claw Server (Wi-Fi HTTPS on $wifi_host:$https_port)"
    hdr=$(mktemp); printf 'Authorization: Bearer %s\n' "$(cat "$tmp")" > "$hdr"
    for prefix in /openclaw/v1/models /whisper/ /voice/ /tts/; do
        curl_rc=0
        code=$(curl -s -o /dev/null -m 5 -w '%{http_code}' --cacert "$ca_file" -H @"$hdr" "https://$wifi_host:$https_port$prefix") || curl_rc=$?
        if [ "$curl_rc" = 60 ]; then
            printf '%-20s TLS verification failed (certificate does not chain to %s)\n' "$prefix" "$ca_file"; missing=1
        elif [ -z "$code" ] || [ "$code" = 000 ]; then
            printf '%-20s no answer (curl exit %s)\n' "$prefix" "$curl_rc"; missing=1
        elif [ "$code" = 401 ]; then
            printf '%-20s 401: the token is rejected\n' "$prefix"; missing=1
        elif [ "$prefix" = /openclaw/v1/models ] && [ "$code" != 200 ]; then
            printf '%-20s OpenClaw Server answers %s, expected 200\n' "$prefix" "$code"; missing=1
        else
            printf '%-20s answers %s\n' "$prefix" "$code"
        fi
    done
    unauth_rc=0
    unauth=$(curl -s -o /dev/null -m 5 -w '%{http_code}' --cacert "$ca_file" "https://$wifi_host:$https_port/whisper/") || unauth_rc=$?
    if [ "$unauth_rc" = 60 ]; then
        printf '%-20s TLS verification failed\n' "/whisper/ (no auth)"; missing=1
    elif [ "$unauth" != 401 ]; then
        printf '%-20s whisper without token answers %s, expected 401\n' "/whisper/ (no auth)" "${unauth:-000}"; missing=1
    else
        printf '%-20s rejected without token (401)\n' "/whisper/ (no auth)"
    fi
    nc_out=$(adb shell "nc -w 4 -q 1 $wifi_host $https_port </dev/null 2>&1" | tr -d '\r') && nc_rc=0 || nc_rc=$?
    if [ "$nc_rc" = 0 ]; then
        echo "headset -> $wifi_host:$https_port TCP reachable"
    else
        echo "headset -> $wifi_host:$https_port unreachable (${nc_out:-no answer})"
        missing=1
    fi
    [ $missing = 0 ] || echo "WARNING: not everything answers on $wifi_host:$https_port. Run tools/check-wifi.sh --host $wifi_host to see why (same Wi-Fi, XR Claw Server not started with --wifi, firewall, client isolation, VPN)." >&2
else
    step "XR Claw Server (laptop side, then headset side through adb reverse)"
    for port in "${ports[@]}"; do
        mac=$(curl -s -o /dev/null -m 3 -w '%{http_code}' "http://127.0.0.1:$port/" || true)
        # The status line comes back only if the cable carries the whole way.
        head=$(headset_get 127.0.0.1 "$port" / 0) || true
        printf ':%-5s laptop %s, headset %s\n' "$port" "${mac:-000}" "${head:-no answer}"
        { [ "$mac" = 000 ] || [ -z "$head" ]; } && missing=1
    done
    hdr=$(mktemp); printf 'Authorization: Bearer %s\n' "$(cat "$tmp")" > "$hdr"
    gateway=$(curl -s -o /dev/null -m 5 -w '%{http_code}' -H @"$hdr" "http://127.0.0.1:18789/v1/models" || true)
    echo "OpenClaw Server token: GET /v1/models -> ${gateway:-000}"
    [ "$gateway" = 200 ] || missing=1
    [ $missing = 0 ] || echo "WARNING: not everything answers. Start the XR Claw Server with ./start-xr-claw-services.sh." >&2
fi

if [ $launch = 1 ]; then
    step "Launch"
    power=$(adb shell dumpsys power || true)
    if grep -q "mWakefulness=Awake" <<<"$power"; then
        "$ADB" logcat -c || true
        # monkey can hang, so it gets 20 s (macOS has no timeout command).
        "$ADB" shell monkey -p "$package" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1 & monkey=$!
        for _ in $(seq 20); do kill -0 $monkey 2>/dev/null || break; sleep 1; done
        if kill -0 $monkey 2>/dev/null; then kill $monkey; echo "start timed out: open Library > Unknown Sources > XR Claw on the headset.";
        elif wait $monkey; then
            echo "started"
            # The app logs "the scene has started" (ConversationCoordinator); a stale Library/Bee/Android cache makes an APK
            # stop at XR_SESSION_STATE_READY before that (#275, docs/agents/headset-deploy.md).
            scene=""
            for _ in $(seq "${SCENE_WAIT_SECONDS:-20}"); do
                scene=$("$ADB" logcat -d -s Unity:I 2>/dev/null || true)
                grep -q "the scene has started" <<<"$scene" && break
                sleep 1
            done
            if grep -q "the scene has started" <<<"$scene"; then
                echo "the scene runs"
            elif grep -q "XR_SESSION_STATE_READY" <<<"$scene"; then
                echo "ERROR: the app stopped at XR_SESSION_STATE_READY before its scene started: a stale build cache." >&2
                echo "Delete Library/Bee/Android and Builds/*.apk of this checkout, then run tools/deploy-headset.sh --reinstall." >&2
                missing=1
            else
                echo "WARNING: the app has not logged that its scene started; check $ADB logcat -s Unity:I" >&2
            fi
        else echo "could not start it: open Library > Unknown Sources > XR Claw on the headset."; fi
    else
        echo "The headset is asleep (launching now would hang). Put it on, then open Library > Unknown Sources > XR Claw."
    fi
fi

cat <<MSG

Unity log of the app:  $ADB logcat -s Unity:I
MSG
[ -n "$wifi_host" ] || echo "Stop the cable mapping: $ADB reverse --remove-all"
echo; echo "Finished in $(( $(date +%s) - start_time ))s."
exit $missing
