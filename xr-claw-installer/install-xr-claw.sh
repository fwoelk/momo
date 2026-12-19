#!/usr/bin/env bash
# The XR Claw Installer (#410, #411, #412, #416, #446). It runs unattended: the installer window gives its answers as variables and
# reads its progress from the step lines it prints. It checks this Mac, installs the app's XR Claw files into the fixed machine-wide
# layout (/Library/Application Support/XRClaw/server), records it in /Library/Application Support/XRClaw/install, sets up the
# OpenClaw Server in the VM openclaw and the XR Claw Server with the scripts it copied, checks that both answer and, if chosen, sets up
# the headset. It changes nothing before its checks have passed. A setup that stops is taken up by running it again, and a later
# version replaces the installed one: the VM, Momo's memory, the token and the voiceprints are kept.
#
# Answers (ADR 0035):
#   XRCLAW_MODEL_URL, XRCLAW_MODEL_API_KEY, XRCLAW_MODEL   the LLM endpoint, its key (only ever in the environment) and Momo's model;
#                                                          without XRCLAW_MODEL_URL the model of the OpenClaw Server there is is kept
#   XRCLAW_LOGIN_ITEM=y|n                                  open XR Claw.app at login, for every account
#   XRCLAW_HEADSET=y|n                                     install the XR Claw client on a headset at the end
#   XRCLAW_ACTION=install|update|re-install|use-vm         what the window chose for what the system check found (#449): install
#                                                          (default) creates the VM; update, re-install and use-vm keep it, take a
#                                                          VM snapshot and update OpenClaw in it in place, back to the snapshot if
#                                                          that fails
#   install-xr-claw.sh [install]   steps 3 to 9: the install
#   install-xr-claw.sh check       step 1, the system check: changes nothing, and ends with what is installed (#447)
#   install-xr-claw.sh models      the models of XRCLAW_MODEL_URL (with XRCLAW_MODEL_API_KEY), for the Configuration: changes nothing.
#                                  Without a key, for the endpoint of the installation, it lists them with the installed key (#445)
# Step lines, one per event, for the steps of the installer window:
#   @@ step <n> start <title> | @@ step <n> part <text> | @@ step <n> done | @@ step <n> failed <reason> | @@ step <n> skipped [<reason>]
#   @@ step <n> already done          the step found its work done and changed nothing (#448)
#   @@ step <n> cancelled             the window's Cancel stopped the install before or in this step, at a safe point (#448)
#   @@ step <n> cancelled password    its password dialog was cancelled: nothing of the step was changed (#448)
#   @@ step 1 result ok|warn <text>   a result of the system check
#   @@ step 9 waiting <what is missing>   the headset step waits for the headset; it looks every 2 s. On the input a line "s" skips
#                                     the step, any other line looks again at once (the window's Skip and Retry)
#   @@ installed <fact> <value>       a fact of what the system check found, for the window (#449): folder, vm, release, openclaw,
#                                     autostart, uninstaller
#   @@ answer <variable> <value>      an answer of the installation that is there, for the Configuration (#449): XRCLAW_MODEL_URL,
#                                     XRCLAW_MODEL; never the API key (#445)
#   @@ existing nothing | older <v> | same <v> | newer <v> | legacy <v> | vm   the system check's verdict on what is on this Mac (#449)
#   @@ model <id> | @@ models failed <reason>   what models finds: a model as XRCLAW_MODEL takes it, or why there is none
# Cancel (#448): SIGTERM to this script's process, not to its process group, asks the install to stop. The command that runs ends
# (bash runs the trap after it); the script stops at the next safe point, a step or part boundary or a pass of a waiting loop, and
# exits with status 130. Run again, it takes up there: every step skips what is done.
#
# The install record ($XRCLAW_SYSTEM_DIR/install, readable by every account): the version (or "installing <version>"), the install
# folder, XR Claw.app, then the answers that set up the OpenClaw Server, without the key: XRCLAW_MODEL_URL=<url>, XRCLAW_MODEL=<model>.
#
# It lies in Install XR Claw.app/Contents/Resources/payload, beside VERSION, files/ (what goes into the install folder) and XR Claw.app
# (what goes into Applications, #447). macOS may run Install XR Claw.app from a read-only, random copy: nothing here may need its path later.
set -euo pipefail

current=       # the step that runs
recorded=      # the record names this run
passphrase_new= askpass= server_plist=
die() {
    echo; echo "XR Claw Installer: $*" >&2
    [ -z "$current" ] || echo "@@ step $current failed ${1%%$'\n'*}"
    current=
    exit 1
}
# checkpoint [<step>]: a safe point. After the window's Cancel it stops here, reporting the step that runs or the one about to start.
cancel_asked=
checkpoint() {
    [ -n "$cancel_asked" ] || return 0
    echo "@@ step ${current:-$1} cancelled"
    echo; echo "Cancelled. What is done stays on this Mac: run the installer again to go on."
    current= recorded=
    exit 130
}
step() { checkpoint "$1"; current=$1; echo "@@ step $1 start $2"; echo; echo "== $2"; }
part() { checkpoint; [ -z "$current" ] || echo "@@ step $current part $*"; }
result() { [ -z "$current" ] || echo "@@ step $current result $*"; }
warn() { echo "Warning: $*"; result warn "$*"; }
# password_cancelled <what>: a password dialog was cancelled; the window goes back to the Configuration.
password_cancelled() {
    echo; echo "XR Claw Installer: $1 was cancelled; nothing was changed." >&2
    echo "@@ step $current cancelled password"
    current=
    exit 1
}
step_done() { echo "@@ step $current done"; current=; }
# step_end: the end of a step that skips what is done. changed says whether it did anything.
changed=
step_end() {
    if [ -n "$changed" ]; then step_done; else echo "@@ step $current already done"; current=; fi
    changed=
}
step_skipped() { echo "@@ step $1 skipped${2:+ $2}"; }
on_exit() {
    local status=$?
    rm -f "$passphrase_new" "$askpass" "$server_plist"
    [ "$status" != 0 ] || return 0
    [ -z "$current" ] || echo "@@ step $current failed a command failed (exit status $status), see above"
    [ -z "$recorded" ] || { echo; echo "The setup is not done. Fix what is named above, then run the installer again: it keeps what is done and goes on."; }
}
trap on_exit EXIT

# The input is the window's, for the headset step only (Skip and Retry, #450): it moves to fd 3, and every other command reads nothing.
exec 3<&0 < /dev/null
mode=${1:-install}
case $mode in check | install | models) ;; *) die "usage: install-xr-claw.sh [check | install | models]" ;; esac
payload=$(cd "$(dirname "$0")" && pwd -P)
version=$(cat "$payload/VERSION")
echo "XR Claw Installer $version"
app_packages=("$payload"/files/xr-claw-openclaw-server-*.tar.gz)   # one: the app holds one
package_install_sh() { tar -xzOf "${app_packages[0]}" '*/install.sh'; }

# The models of the endpoint, with the discovery of the OpenClaw Server package, run here on the Mac: one discovery for both.
# recorded <variable> <record>: an answer of the installation, from its record.
recorded() { sed -n "4,\$ s/^$1=//p" "$2" 2> /dev/null; }
# vm_runs: whether the VM openclaw runs. The check and models start nothing.
vm_runs() { local info; command -v multipass > /dev/null && info=$(multipass info openclaw 2> /dev/null) && grep -q '^State: *Running' <<< "$info"; }
if [ "$mode" = models ]; then
    [ -n "${XRCLAW_MODEL_URL:-}" ] || { echo "@@ models failed no endpoint: enter the URL of the LLM endpoint"; exit 1; }
    # No key for the endpoint of the installation (Update, Re-install): the installed key, read in the VM while it runs. It stays in
    # this script's environment. Without it the installation's model is the one offered: the update checks the key in the VM.
    keep_model=
    record_file="${XRCLAW_SYSTEM_DIR:-/Library/Application Support/XRClaw}/install"
    # The endpoint compares as the package does: without a trailing / and /v1. An installation from before the answers were recorded
    # (v0.6.0-rc1) has its endpoint in the VM only.
    base() { local u=${1%/}; printf '%s' "${u%/v1}"; }
    if [ -z "${XRCLAW_MODEL_API_KEY:-}" ]; then
        installed_url=$(recorded XRCLAW_MODEL_URL "$record_file")
        if vm_runs; then
            shown=$(package_install_sh | multipass exec openclaw -- bash -s -- --show-model 2> /dev/null || true)
            [ -n "$installed_url" ] || installed_url=$(sed -n 's/^XRCLAW_MODEL_URL=//p' <<< "$shown")
            if [ -n "$installed_url" ] && [ "$(base "$installed_url")" = "$(base "$XRCLAW_MODEL_URL")" ]; then
                export XRCLAW_MODEL_API_KEY
                XRCLAW_MODEL_API_KEY=$(sed -n 's/^XRCLAW_MODEL_API_KEY=//p' <<< "$shown")
            fi
            shown=
        elif [ -n "$installed_url" ] && [ "$(base "$installed_url")" = "$(base "$XRCLAW_MODEL_URL")" ]; then
            keep_model=$(recorded XRCLAW_MODEL "$record_file")
        fi
    fi
    errors=$(mktemp "${TMPDIR:-/tmp}/xrclaw-models.XXXXXX")
    if models=$(package_install_sh | bash -s -- --list-models 2> "$errors"); then
        rm -f "$errors"
        while IFS= read -r model; do [ -z "$model" ] || echo "@@ model $model"; done <<< "$models"
        exit 0
    fi
    [ -z "$keep_model" ] || { rm -f "$errors"; echo "@@ model $keep_model"; exit 0; }
    cat "$errors" >&2
    reason=$(tail -n 1 "$errors"); rm -f "$errors"
    case $reason in
        *"error: 401"* | *"error: 403"*) reason="the endpoint refuses the API key" ;;
        *"curl: (6)"* | *"curl: (7)"* | *"curl: (28)"* | *"curl: (35)"*) reason="the endpoint does not answer at $XRCLAW_MODEL_URL" ;;
        *) reason=${reason#install.sh: } ;;
    esac
    echo "@@ models failed $reason"
    exit 1
fi
if [ "$mode" = install ]; then
    # One at a time. The lock goes with the process, however it ends; the file stays.
    exec 9>> "${TMPDIR:-/tmp}/xrclaw-installer.lock"
    lockf -s -t 0 9 || die "it is already running: go on there."
    action=${XRCLAW_ACTION:-install}
    case $action in install | update | re-install | use-vm) ;;
        *) die "XRCLAW_ACTION=$action is not an action: use install, update, re-install or use-vm. Nothing was changed." ;;
    esac
    # The headset step waits for the headset as long as it takes: Cancel ends that wait (headset), as nothing else is in the middle there.
    headset_wait=
    trap 'cancel_asked=1; [ -z "$headset_wait" ] || kill -TERM "$headset_wait" 2> /dev/null || true' TERM
fi

# XR Claw.app, the XR Claw Tray: step 4 puts the one in the payload into Applications, whose path stays for the Login Item and the record.
app="${XRCLAW_APPLICATIONS_DIR:-/Applications}/XR Claw.app"

# --- requirements, all before any change: the system check (step 1 of the window) ------------------------------------
[ "$mode" != check ] || step 1 "System check"
part "macOS version"
[ "$(uname -s)" = Darwin ] && [ "$(uname -m)" = arm64 ] || die "XR Claw needs a Mac with Apple silicon."
macos=$(sw_vers -productVersion)
[ "${macos%%.*}" -ge 13 ] || die "XR Claw needs macOS 13 or later; this Mac has macOS $macos."
result ok "macOS $macos on Apple silicon"
part "An administrator account"
case " $(id -Gn) " in
    *" admin "*) result ok "$(id -un) is an administrator" ;;
    *) die "your macOS account has no admin rights. An administrator must install or update XR Claw." ;;
esac
part Homebrew
command -v brew > /dev/null || die "Homebrew is missing. Install it as shown on https://brew.sh, then run the installer again."
result ok Homebrew
part "Free disk space"
ram=$(sysctl -n hw.memsize)
[ "$ram" -ge 17179869184 ] || warn "this Mac has $((ram / 1073741824)) GB RAM; XR Claw needs 16 GB, or its models and the VM will be slow or fail."
free=$(df -Pk "$HOME" | awk 'NR==2 {print $4}')
if [ "$free" -ge 24414062 ]; then result ok "$((free * 1024 / 1000000000)) GB of disk space free"
else warn "only $((free * 1024 / 1000000000)) GB of disk space are free; XR Claw with its models and the VM needs 25 GB."; fi
part "Internet connection"
curl -fsS --max-time 15 -o /dev/null https://formulae.brew.sh/ < /dev/null ||
    die "this Mac has no internet connection: XR Claw downloads its tools, the VM and the models. Connect it, then try again."
result ok "Internet connection"

# --- fixed machine-wide layout (#416, #437) -------------------------------------------------------------------------
# resolve <absolute path>: the path with links and .. resolved, as far as it exists.
resolve() {
    local path=$1 rest=
    while [ ! -d "$path" ] && [ "$path" != "/" ] && [ "$path" != "." ]; do
        rest=/$(basename "$path")$rest
        path=$(dirname "$path")
    done
    [ ! -d "$path" ] || path=$(cd "$path" && pwd -P)
    printf '%s' "${path%/}$rest"
}

system_dir=$(resolve "${XRCLAW_SYSTEM_DIR:-/Library/Application Support/XRClaw}")
folder="$system_dir/server"
config_dir="$system_dir/config"
data_dir="$system_dir/data"
install_record="$system_dir/install"
passphrase_file="$config_dir/multipass-passphrase"

# version_order <installed> <this>: older, same or newer, as the installed version is to this one. The versions are git describe's:
# v<x.y.z>[-<pre-release>][-<n>-g<hash>][-dirty], or v<x.y>.dev[-<n>-g<hash>] for the tags that open the development of a version.
# A pre-release comes before its release (alpha < beta.2 < rc1 < rc10, with numbers compared as numbers), .dev before every other
# pre-release of its version, a build n commits after a tag after the tag (builds of the same n are the same), and -dirty does not
# count. Anything else counts as 0.0.0, before every version.
version_order() {
    awk -v a="$1" -v b="$2" '
    function parse(v, k,   c, m) {
        sub(/^v/, "", v); sub(/-dirty$/, "", v)
        N[k] = 0; P[k] = ""
        if (match(v, /-[0-9]+-g[0-9a-f]+$/)) { m = substr(v, RSTART + 1); sub(/-.*/, "", m); N[k] = m + 0; v = substr(v, 1, RSTART - 1) }
        if (v ~ /\.dev$/) { P[k] = "dev"; v = substr(v, 1, length(v) - 4) }
        else if (index(v, "-")) { P[k] = substr(v, index(v, "-") + 1); v = substr(v, 1, index(v, "-") - 1) }
        if (v !~ /^[0-9]+(\.[0-9]+)*$/) { v = "0"; P[k] = "" }
        split(v ".0.0", c, "."); C[k, 1] = c[1] + 0; C[k, 2] = c[2] + 0; C[k, 3] = c[3] + 0
    }
    # tokens <pre-release> <array>: its parts, split at dots and between letters and digits.
    function tokens(p, t,   n, i, ch, cur, kind, kd) {
        n = 0; cur = ""; kind = ""
        for (i = 1; i <= length(p); i++) {
            ch = substr(p, i, 1)
            if (ch == "." || ch == "-") { if (cur != "") t[++n] = cur; cur = ""; kind = ""; continue }
            kd = ch ~ /[0-9]/ ? "d" : "a"
            if (cur != "" && kd != kind) { t[++n] = cur; cur = "" }
            cur = cur ch; kind = kd
        }
        if (cur != "") t[++n] = cur
        return n
    }
    function cmp_pre(x, y,   tx, ty, nx, ny, i, dx, dy) {
        if (x == y) return 0
        if (x == "") return 1
        if (y == "") return -1
        if (x == "dev") return -1
        if (y == "dev") return 1
        nx = tokens(x, tx); ny = tokens(y, ty)
        for (i = 1; i <= nx && i <= ny; i++) {
            if (tx[i] == ty[i]) continue
            dx = tx[i] ~ /^[0-9]+$/; dy = ty[i] ~ /^[0-9]+$/
            if (dx && dy) return tx[i] + 0 < ty[i] + 0 ? -1 : 1
            if (dx != dy) return dx ? -1 : 1
            return tx[i] < ty[i] ? -1 : 1
        }
        return (nx < ny ? -1 : nx > ny ? 1 : 0)
    }
    function order(   i, r) {
        for (i = 1; i <= 3; i++) if (C[1, i] != C[2, i]) return C[1, i] < C[2, i] ? -1 : 1
        r = cmp_pre(P[1], P[2]); if (r) return r
        return (N[1] < N[2] ? -1 : N[1] > N[2] ? 1 : 0)
    }
    BEGIN {
        if (a == b) { print "same"; exit }
        parse(a, 1); parse(b, 2); r = order()
        print (r < 0 ? "older" : r > 0 ? "newer" : "same")
    }'
}

# The system check's verdict on what is on this Mac (#449), after the facts the window shows, as lines "@@ installed <fact> <value>":
#   @@ existing nothing | older <version> | same <version> | newer <version> | legacy <version> | vm
# An older or the same installation, or only a VM openclaw, go on to the Configuration (Update, Re-install, Use this VM); a newer one
# and one of 0.5.x for this account stop here, with the command that uninstalls them.
if [ "$mode" = check ]; then
    part "Existing installation and VM"
    vm_state= vm_release=
    if command -v multipass > /dev/null && vm_info=$(multipass info openclaw 2> /dev/null); then
        vm_state=$(awk '/^State:/ {print $2}' <<< "$vm_info")
        vm_release=$(sed -n 's/^Release: *//p' <<< "$vm_info")
    fi
    if [ -e "$install_record" ] || [ -e "$folder" ]; then
        installed=$(sed -n 1p "$install_record" 2> /dev/null || true)
        installed=${installed#installing }
        verdict=$(version_order "$installed" "$version")
        echo "@@ installed folder $system_dir"
        echo "@@ installed vm ${vm_state:-none}"
        if [ -e "${XRCLAW_LAUNCH_AGENTS_DIR:-/Library/LaunchAgents}/de.haw-kiel.xr-claw-tray.plist" ]; then
            echo "@@ installed autostart on"
        else
            echo "@@ installed autostart off"
        fi
        if [ "$verdict" = newer ]; then
            echo "@@ installed uninstaller sudo \"$folder/uninstall-xr-claw-server.sh\""
            echo "@@ existing newer $installed"
            die "XR Claw $installed is installed, newer than this installer's $version. Going back is not offered: uninstall it first (XR Claw menu > About XR Claw > Uninstall XR Claw…)."
        fi
        # The answers of the installation, for the Configuration of an Update or a Re-install: from its record; from an older
        # installation's OpenClaw Server in the VM, if it runs (the check starts nothing). Never the API key (#445).
        answers=$(sed -n '4,$p' "$install_record" 2> /dev/null || true)
        if [ -z "$answers" ] && [ "$vm_state" = Running ]; then
            answers=$(package_install_sh | multipass exec openclaw -- bash -s -- --show-model 2> /dev/null || true)
        fi
        while IFS='=' read -r name value; do
            case $name in XRCLAW_MODEL_URL | XRCLAW_MODEL) echo "@@ answer $name $value" ;; esac
        done <<< "$answers"
        result ok "XR Claw ${installed:-of an unknown version} in $system_dir"
        step_done
        echo "@@ existing $verdict${installed:+ $installed}"
        exit 0
    fi
    if [ -s "$HOME/.xrclaw/install" ]; then
        legacy=$(sed -n 2p "$HOME/.xrclaw/install")
        installed=$(sed -n 1p "$HOME/.xrclaw/install")
        echo "@@ installed folder $legacy"
        echo "@@ installed uninstaller \"$legacy/uninstall-xr-claw-server.sh\""
        echo "@@ existing legacy $installed"
        die "XR Claw $installed is installed for this account in $legacy. Uninstall it first with its own uninstaller, and keep the VM openclaw: \"$legacy/uninstall-xr-claw-server.sh\""
    fi
    if [ -n "$vm_state" ]; then
        echo "@@ installed vm $vm_state"
        echo "@@ installed release $vm_release"
        # Only a VM that runs is looked into: the check starts nothing.
        openclaw=unknown
        if [ "$vm_state" = Running ]; then
            openclaw=$(multipass exec openclaw -- bash -c 'PATH="$HOME/.npm-global/bin:$PATH" openclaw --version' < /dev/null 2> /dev/null | head -n 1 || true)
            openclaw=${openclaw:-none}
        fi
        echo "@@ installed openclaw $openclaw"
        result ok "A VM openclaw, and no XR Claw installation"
        step_done
        echo "@@ existing vm"
        exit 0
    fi
    result ok "No XR Claw installation and no VM openclaw"
    step_done
    echo "@@ existing nothing"
    exit 0
fi

echo
if [ -e "$folder/xr-claw-autostart.sh" ]; then
    installed=$(sed -n 1p "$install_record" 2> /dev/null || true)
    if [ "$installed" = "installing $version" ]; then
        echo "The setup of XR Claw $version there is unfinished: this goes on with it."
    else
        echo "XR Claw${installed:+ ${installed#installing }} is installed there: this replaces it with $version."
    fi
    echo "Your virtual machine openclaw, Momo's memory, the token and your voiceprints are kept."
    echo
fi

# --- the answers ----------------------------------------------------------------------------------------------------
# has_model: whether the VM has an OpenClaw Server whose model its install.sh keeps. That script knows: run there, it only looks.
has_model() {
    multipass info openclaw > /dev/null 2>&1 || return 1
    echo "Looking at the OpenClaw Server in the virtual machine openclaw ..."
    multipass start openclaw && package_install_sh | multipass exec openclaw -- bash -s -- --has-model
}
# The model answers, as assignments for the package's install.sh; they hold the API key, so they stay in this variable.
answers=
if [ -n "${XRCLAW_MODEL_URL:-}" ]; then
    answers=$(for name in XRCLAW_MODEL_URL XRCLAW_MODEL_API_KEY XRCLAW_MODEL XRCLAW_MODEL_FALLBACKS; do
        [ -z "${!name:-}" ] || printf '%s=%q\n' "$name" "${!name}"
    done)
elif ! has_model; then
    die "no model endpoint: set XRCLAW_MODEL_URL, XRCLAW_MODEL_API_KEY and XRCLAW_MODEL. Nothing was changed."
fi
login_item=n headset=n
[[ ${XRCLAW_LOGIN_ITEM:-} != [yY]* ]] || login_item=y
[[ ${XRCLAW_HEADSET:-} != [yY]* ]] || headset=y
# The job that is there: one in cable mode stays so, and the headset step needs Wi-Fi mode.
autostart_cmd="$payload/files/xr-claw-autostart.sh"
[ ! -x "$folder/xr-claw-autostart.sh" ] || autostart_cmd="$folder/xr-claw-autostart.sh"
job=$(bash "$autostart_cmd" status)   # read whole: grep -q in a pipe would break it off

# --- step 3: prerequisites, with Homebrew ---------------------------------------------------------------------------
step 3 "Install prerequisites"
if ! command -v multipass > /dev/null; then
    part multipass
    echo "Installing multipass asks for your password: it adds a system service."
    # Homebrew runs sudo -A for the package of multipass: the password is asked in a dialog, not on a terminal.
    askpass=$(mktemp "${TMPDIR:-/tmp}/xrclaw-askpass.XXXXXX")
    cat > "$askpass" << 'EOF'
#!/bin/sh
osascript -e 'text returned of (display dialog "multipass needs your password to add its system service." default answer "" with hidden answer with title "XR Claw Installer" with icon caution)' && exit
: > "$0.cancelled"; exit 1
EOF
    chmod 700 "$askpass"
    changed=1
    if ! SUDO_ASKPASS=$askpass brew install -y --cask multipass; then
        [ ! -e "$askpass.cancelled" ] || { rm -f "$askpass.cancelled"; password_cancelled "the password dialog"; }
        die "Homebrew could not install multipass."
    fi
fi
if ! "$payload/files/tools/adb.sh" version > /dev/null 2>&1; then
    part android-platform-tools
    changed=1
    brew install -y --cask android-platform-tools || die "Homebrew could not install android-platform-tools."
fi
for tool in whisper-server:whisper-cpp uv:uv caddy:caddy; do
    command -v "${tool%:*}" > /dev/null && continue
    part "${tool#*:}"
    changed=1
    brew install -y "${tool#*:}" || die "Homebrew could not install ${tool#*:}."
done
# multipass_ready: waits until multipass answers, which takes a moment right after its install or a restart of its daemon.
multipass_ready() {
    local try
    for try in $(seq 60); do
        checkpoint
        ! multipass list > /dev/null 2>&1 || return 0
        [ "$try" != 60 ] || die "multipass does not answer."
        sleep 2
    done
}
multipass_ready
# Machine-wide multipass passphrase (#438), so other macOS accounts can authenticate: step 4 stores it, then multipass gets it.
if [ ! -s "$passphrase_file" ]; then
    passphrase_new=$(mktemp "${TMPDIR:-/tmp}/xrclaw-passphrase.XXXXXX")
    (openssl rand -hex 24 2> /dev/null || python3 -I -c 'import secrets; print(secrets.token_hex(24))') > "$passphrase_new"
    changed=1
fi
step_end

# --- step 4: XR Claw, with one administrator dialog -----------------------------------------------------------------
# Update and Re-install replace an installation that is there.
case $action in update | re-install) step 4 "Update XR Claw" ;; *) step 4 "Install XR Claw" ;; esac
# Preserve --keep flags (cable mode and voiceprints path) before the atomic server/ swap replaces the old shared plist.
keep_args=()
old_plist="$folder/de.haw-kiel.xrclaw-server.plist"
if [ -f "$old_plist" ]; then
    grep -qx '<string>--wifi</string>' "$old_plist" || keep_args+=(--cable)
    old_vp=$(awk 'found { print; exit } $0 == "<string>--voiceprints</string>" { found = 1 }' "$old_plist" |
        sed 's/^<string>//; s/<\/string>$//; s/&lt;/</g; s/&gt;/>/g; s/&amp;/\&/g')
    [ -z "$old_vp" ] || keep_args+=(--voiceprints "$old_vp")
fi
# The XR Claw Server's plist, as step 8's enable writes it, made here as this account: its PATH is this account's (#445). Step 4 gives
# it to root, which launchd needs for every account (#416), so step 8 finds it as it would write it and needs no sudo.
server_plist=$(mktemp "${TMPDIR:-/tmp}/xrclaw-server-plist.XXXXXX")
XRCLAW_APP_ROOT=$folder bash "$payload/files/xr-claw-autostart.sh" plist --keep ${keep_args[@]+"${keep_args[@]}"} > "$server_plist" ||
    die "could not make the XR Claw Server's plist."

# record <version>: the installer runs again until the record names its version, so a setup that stops is taken up there. The
# answers of the OpenClaw Server follow: those of the last setup of it that worked.
model_record=$(sed -n '4,$p' "$install_record" 2> /dev/null || true)
record() {
    printf '%s\n' "$1" "$folder" "$app" ${model_record:+"$model_record"} > "$install_record.new"
    chgrp staff "$install_record.new" 2> /dev/null || true
    chmod 644 "$install_record.new"
    mv "$install_record.new" "$install_record"
}
# root_changes <user> <system dir> <files> <new passphrase file or ""> <app for the Login Item or ""> <LaunchAgents dir> <firewall>
#     <program for a firewall rule or ""> <XR Claw.app to copy> <its place in Applications> <the XR Claw Server's plist>: every change
#     that needs root, run as root in one go.
root_changes() {
    set -euo pipefail
    PATH=/usr/bin:/bin:/usr/sbin:/sbin
    local user=$1 sys=$2 files=$3 passphrase=$4 app=$5 agents=$6 firewall=$7 program=$8 bundle=$9 target=${10} server_plist=${11}
    local config=$2/config data=$2/data models=$2/models cache=$2/cache folder=$2/server stage=$2/server.new old=$2/server.old
    # XR Claw.app into Applications, replaced as a whole, without the quarantine flag of the download: you allowed the installer.
    rm -rf "$target.new"
    ditto "$bundle" "$target.new"
    xattr -dr com.apple.quarantine "$target.new" 2> /dev/null || true
    rm -rf "$target"
    mv "$target.new" "$target"
    mkdir -p "$sys" "$config" "$data/tls" "$data/held" "$models" \
        "$cache/huggingface" "$cache/xrclaw-ecapa" "$cache/uv/cache" "$cache/uv/python"
    # The shared folders belong to the installing account; group staff lets the other accounts in.
    chown "$user:staff" "$sys"
    chown -R "$user:staff" "$config" "$models" "$data" "$cache"
    chmod 755 "$sys" "$models"
    chmod 750 "$config"
    chmod -R g+rwX "$data" "$cache"
    chmod 770 "$data/tls"
    chmod -R -N "$data" "$cache" 2> /dev/null || true
    local rights=list,add_file,search,add_subdirectory,delete_child,readattr,writeattr,readextattr,writeextattr,readsecurity,file_inherit,directory_inherit
    chmod -R +a "group:staff allow $rights" "$data" "$cache"
    # Every administrator, not only the one who installed it, may change server/, config/ and models/: switching between cable and
    # Wi-Fi mode writes the server's plist into server/. The install folder passes the ACL on to server/ and what is created later (#416).
    chmod -N "$sys" 2> /dev/null || true
    chmod -R -N "$config" "$models" 2> /dev/null || true
    chmod +a "group:admin allow $rights" "$sys"
    chmod -R +a "group:admin allow $rights" "$config" "$models"
    # server/ is replaced as a whole, so nothing of an earlier version stays; config/, data/, models/ and cache/ stay.
    rm -rf "$stage" "$old"
    mkdir -p "$stage"
    cp -R "$files/." "$stage/"
    # A downloaded app's files are quarantined, and macOS would block the scripts. You allowed the app: the copies are yours.
    xattr -dr com.apple.quarantine "$stage" 2> /dev/null || true
    chown -R "$user:staff" "$stage"
    chmod -R g+rX,o+rX,go-w "$stage"
    if [ -e "$folder" ]; then
        mv "$folder" "$old"
        mv "$stage" "$folder" || { mv "$old" "$folder"; exit 1; }
        rm -rf "$old"
    else
        mv "$stage" "$folder"
    fi
    # launchd loads a LaunchAgent only from a plist of root's or of the account's own, so for every account the XR Claw Server's job
    # needs a plist of root's, without the administrators' ACL that server/ passes on (#416, #445).
    cp "$server_plist" "$folder/de.haw-kiel.xrclaw-server.plist"
    chmod -N "$folder/de.haw-kiel.xrclaw-server.plist"
    chmod 644 "$folder/de.haw-kiel.xrclaw-server.plist"
    chown root:wheel "$folder/de.haw-kiel.xrclaw-server.plist"
    if [ -n "$passphrase" ]; then
        chown "$user:staff" "$passphrase"
        chmod 640 "$passphrase"
        mv "$passphrase" "$config/multipass-passphrase"
    fi
    # The Login Item: a LaunchAgent for every account that opens XR Claw.app (the tray and the XR Claw Server) at login.
    if [ -n "$app" ]; then
        local s=${app//&/"&amp;"}; s=${s//</"&lt;"}; s=${s//>/"&gt;"}
        mkdir -p "$agents"
        cat > "$agents/de.haw-kiel.xr-claw-tray.plist" << EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>Label</key><string>de.haw-kiel.xr-claw-tray</string>
<key>ProgramArguments</key><array>
<string>/usr/bin/open</string>
<string>$s</string>
</array>
<key>RunAtLoad</key><true/>
<key>LimitLoadToSessionType</key><string>Aqua</string>
</dict></plist>
EOF
        chmod 644 "$agents/de.haw-kiel.xr-claw-tray.plist"
    fi
    # In Wi-Fi mode only the reverse proxy listens on the network (ADR 0032); a firewall that is on needs a rule for its program file.
    if [ -n "$program" ]; then
        "$firewall" --add "$program"
        "$firewall" --unblockapp "$program"
    fi
}
# as_root <command> [<argument> ...]: runs it as root after the administrator dialog of macOS; every argument is quoted there.
as_root() {
    osascript -e 'on run argv' -e 'set cmd to ""' -e 'repeat with a in argv' -e 'set cmd to cmd & quoted form of (a as text) & " "' \
        -e 'end repeat' -e 'do shell script cmd with administrator privileges' -e 'end run' "$@"
}
firewall=${XRCLAW_FIREWALL:-/usr/libexec/ApplicationFirewall/socketfilterfw}
agents=${XRCLAW_LAUNCH_AGENTS_DIR:-/Library/LaunchAgents}
caddy=
! "$firewall" --getglobalstate 2> /dev/null | grep -q enabled || caddy=$(realpath "$(command -v caddy)" 2> /dev/null || true)
login_app=
[ "$login_item" != y ] || login_app=$app
# in_place: whether every change of root_changes is there already (#448). Then a run that goes on stops nothing and asks for no password.
in_place() {
    local dir login=${login_app//&/"&amp;"}
    login=${login//</"&lt;"}; login=${login//>/"&gt;"}
    [ -z "$passphrase_new" ] || return 1
    for dir in "$config_dir" "$data_dir/tls" "$data_dir/held" "$system_dir/models" "$system_dir/cache/huggingface" \
        "$system_dir/cache/xrclaw-ecapa" "$system_dir/cache/uv/cache" "$system_dir/cache/uv/python"; do
        [ -d "$dir" ] || return 1
    done
    # server/ holds what the install made there, too (the job's plist): only what the payload has must be the same.
    [ -z "$(diff -rq "$payload/files" "$folder" 2>&1 | grep -vF "Only in $folder")" ] || return 1
    # The job's plist: root's, and as step 8 writes it (#445).
    cmp -s "$server_plist" "$old_plist" && [ "$(stat -f %u "$old_plist")" = 0 ] || return 1
    [ -z "$(diff -rq "$payload/XR Claw.app" "$app" 2>&1)" ] || return 1
    [ -z "$login_app" ] || grep -qxF "<string>$login</string>" "$agents/de.haw-kiel.xr-claw-tray.plist" 2> /dev/null || return 1
    [ -z "$caddy" ] || allowed "$caddy" || return 1
    # An installation from before the administrators' ACL (#416) gets it.
    ls -led "$system_dir" | grep -q 'group:admin allow' || return 1
}
# allowed <program>: whether the firewall has a rule that lets it in ("N : <path>", then "(Allow incoming connections)").
allowed() {
    "$firewall" --listapps 2> /dev/null | awk -v p="$1" 'found { exit !/Allow incoming/ } { sub(/ +$/, "") }
        /^[0-9]+ : / && substr($0, index($0, " : ") + 3) == p { found = 1 } END { if (!found) exit 1 }'
}
if in_place; then
    [ "$(sed -n 1p "$install_record" 2> /dev/null)" = "$version" ] || { record "installing $version"; recorded=1; }
    step_end
else
changed=1
# Nothing may run from the files that are about to be replaced. The autostart job runs them; an earlier XR Claw Tray would take the
# next launch of XR Claw.app for itself.
bash "$autostart_cmd" stop
pkill -x xr-claw-tray || true
for try in $(seq 30); do
    checkpoint
    pgrep -f start-xr-claw-services.sh > /dev/null || break
    [ "$try" != 30 ] || die "the XR Claw Server runs in a Terminal: stop it there with Ctrl+C, then run the installer again."
    sleep 1
done
part "Copy XR Claw to Applications"
part "Shared folders in $system_dir"
[ "$login_item" != y ] || part "Autostart for every account"
[ -z "$caddy" ] || part "Firewall rule for the reverse proxy"
if ! error=$(as_root /bin/bash -c "$(declare -f root_changes); root_changes \"\$@\"" root_changes "$(id -un)" "$system_dir" \
    "$payload/files" "$passphrase_new" "$login_app" "$agents" "$firewall" "$caddy" "$payload/XR Claw.app" "$app" "$server_plist" 2>&1); then
    case $error in
        *"(-128)"*) password_cancelled "the administrator dialog" ;;
        *) die "the changes as administrator failed: $error" ;;
    esac
fi
if [ -n "$passphrase_new" ]; then
    passphrase_new=   # moved into config/
    # Only a passphrase that multipass has stays stored: else the next run makes a new one.
    daemon=$(pgrep -x multipassd || true)
    multipass set "local.passphrase=$(cat "$passphrase_file")" || { rm -f "$passphrase_file"; die "multipass did not take the passphrase."; }
    # A new passphrase restarts the multipass daemon a few seconds later, which suspends a running VM: the VM step waits for that.
    for try in $(seq 30); do
        [ -n "$daemon" ] && [ "$(pgrep -x multipassd || true)" = "$daemon" ] || break
        sleep 1
    done
    multipass_ready
fi

record "installing $version"
recorded=1
echo "XR Claw $version is in $folder."
step_end
fi

# --- step 5: the VM of the OpenClaw Server --------------------------------------------------------------------------
# vm <script>: runs it in the VM as its user ubuntu, who has sudo without a password.
vm() { multipass exec openclaw -- bash -c "set -euo pipefail; $1" < /dev/null; }
# Update, Re-install and Use this VM keep the VM that is there (#449): a VM snapshot first, the one OpenClaw goes back to if its update
# fails. Only the latest is kept. The installer never deletes or renews the VM.
snapshot=before-update
keep=
[ "$action" = install ] || ! multipass info openclaw > /dev/null 2>&1 || keep=1
if [ -n "$keep" ]; then
    step 5 "Snapshot the OpenClaw VM"
    changed=1
    part "Stop the VM"
    # The autostart job starts a VM it finds stopped: it stops first. Step 4 stops it too, but not when its changes are in place.
    bash "$autostart_cmd" stop
    multipass stop openclaw
    part "Take a snapshot (replaces the previous one)"
    ! multipass info "openclaw.$snapshot" > /dev/null 2>&1 || multipass delete --purge "openclaw.$snapshot"
    multipass snapshot --name "$snapshot" openclaw
    part "Start the VM"
    multipass start openclaw
else
    step 5 "Create OpenClaw VM"
    if multipass info openclaw > /dev/null 2>&1; then
        multipass start openclaw
    else
        part "Create the VM"
        changed=1
        multipass launch 24.04 --name openclaw --cpus 4 --memory 4G --disk 10G
    fi
fi
# Podman there: Ubuntu was updated, too. dpkg --configure first: an install that was interrupted leaves apt unusable until then.
if ! vm 'dpkg -s podman 2> /dev/null | grep -q "^Status: install ok installed"'; then
    part "Update Ubuntu in the VM"
    changed=1
    vm 'sudo cloud-init status --wait > /dev/null 2>&1 || true
apt="sudo DEBIAN_FRONTEND=noninteractive apt-get -o DPkg::Lock::Timeout=600"
sudo dpkg --configure -a
$apt update
$apt upgrade -y
$apt install -y podman'
fi
# The updates of a new VM may need a restart.
vm 'test ! -f /var/run/reboot-required' || multipass restart openclaw

# SSH access: a key of XR Claw's own.
part "SSH access from this account"
ip=$(multipass info openclaw | awk '/^IPv4:/ {print $2}')
[ -n "$ip" ] && [ "$ip" != -- ] || die "the virtual machine openclaw has no IP address."
printf '%s\n' "$ip" > "$data_dir/multipass-vm"
target=ubuntu@$ip
key=$HOME/.ssh/xrclaw_ed25519
mkdir -p -m 700 "$HOME/.ssh"
# No passphrase: at login nobody is there to type one.
[ -f "$key" ] || { changed=1; ssh-keygen -q -t ed25519 -N '' -C xrclaw -f "$key"; }
public=$(cat "$key.pub")
vm "mkdir -p -m 700 ~/.ssh
grep -qxF '$public' ~/.ssh/authorized_keys 2> /dev/null || echo '$public' >> ~/.ssh/authorized_keys"
# The machine's host key, read through multipass, so ssh need not ask. A new machine may have the address of an old one.
hostkey=$(multipass exec openclaw -- cat /etc/ssh/ssh_host_ed25519_key.pub < /dev/null)
touch "$HOME/.ssh/known_hosts" "$HOME/.ssh/config"
ssh-keygen -R "$ip" -f "$HOME/.ssh/known_hosts" > /dev/null 2>&1 || true
# The mark is for the uninstaller; the line of an earlier address goes.
known=$(grep -v ' xrclaw-installer$' "$HOME/.ssh/known_hosts" || true)
{
    [ -z "$known" ] || printf '%s\n' "$known"
    echo "$ip $hostkey xrclaw-installer"
} > "$HOME/.ssh/known_hosts"
# The address may change: the entry of an earlier run is replaced.
others=$(awk '/^# XR Claw Installer: begin$/ {own=1} !own; /^# XR Claw Installer: end$/ {own=0}' "$HOME/.ssh/config")
{
    [ -z "$others" ] || printf '%s\n' "$others"
    printf '%s\n' "# XR Claw Installer: begin" "Host $ip" "    IdentityFile ~/.ssh/xrclaw_ed25519" "    IdentitiesOnly yes" \
        "# XR Claw Installer: end"
} > "$HOME/.ssh/config"
# Without the agent, as at login. After a restart of the machine, sshd takes a moment.
for try in $(seq 30); do
    checkpoint
    ! env -u SSH_AUTH_SOCK ssh -o BatchMode=yes -o ConnectTimeout=10 "$target" true < /dev/null || break
    [ "$try" != 30 ] || die "SSH login to $target with $key fails."
    sleep 2
done
step_end

# --- step 6: OpenClaw and the OpenClaw Server package in the VM -----------------------------------------------------
if [ -n "$keep" ]; then step 6 "Update OpenClaw in the VM"; else step 6 "Install OpenClaw in the VM"; fi
packages=("$folder"/xr-claw-openclaw-server-*.tar.gz)   # one: server/ was replaced as a whole
package=${packages[0]}
openclaw_version=$(tar -xzOf "$package" '*/install.sh' | sed -n 's/^OPENCLAW_VERSION=//p')
[ -n "$openclaw_version" ] || die "$package names no OpenClaw version."
# openclaw_in_vm: OpenClaw of the pinned version, then the package's installer, which updates the plugin and the persona core in place
# and keeps the config, the token and Momo's memory of an earlier run. Without input it asks nothing. Its status is the first failure.
openclaw_in_vm() {
    vm "export PATH=\"\$HOME/.npm-global/bin:\$PATH\"
openclaw --version 2> /dev/null | grep -qF 'OpenClaw $openclaw_version' ||
    curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version $openclaw_version --no-prompt --no-onboard" || return
    echo "A warning about an untested system is expected here."
    scp -q "$package" "$target:xr-claw-openclaw-server.tar.gz" || return
    local run_install="rm -rf xr-claw-openclaw-server-*/ && tar -xzf xr-claw-openclaw-server.tar.gz && cd xr-claw-openclaw-server-*/ && OPENCLAW_SSH=$target ./install.sh"
    if [ -z "$answers" ]; then
        ssh "$target" "$run_install < /dev/null" < /dev/null
        return
    fi
    # The answers go to the VM in a file only its user reads, never on a command line, and the file goes before the installer runs.
    printf '%s\n' "$answers" | ssh "$target" 'rm -f xr-claw-model.env && umask 077 && cat > xr-claw-model.env' || return
    ssh "$target" "trap 'rm -f ~/xr-claw-model.env' EXIT; set -a && . ~/xr-claw-model.env && rm ~/xr-claw-model.env && set +a && $run_install < /dev/null" < /dev/null || {
        local status=$?
        ssh "$target" rm -f xr-claw-model.env < /dev/null || true   # when the connection failed
        return $status
    }
}
status=0
openclaw_in_vm || status=$?
if [ "$status" != 0 ]; then
    [ -n "$keep" ] || exit "$status"
    # The VM goes back to the snapshot of step 5: OpenClaw, its config and Momo's memory as before the update.
    echo; echo "The update of OpenClaw failed (exit status $status): the VM goes back to its snapshot from step 5."
    if multipass stop openclaw && multipass restore --destructive "openclaw.$snapshot" && multipass start openclaw; then
        die "OpenClaw’s update did not finish. The VM went back to its snapshot from step 5, so OpenClaw and Momo’s memory are as before."
    fi
    die "OpenClaw’s update did not finish, and the VM did not go back to its snapshot from step 5 (see above). In Terminal: multipass stop openclaw; multipass restore --destructive openclaw.$snapshot; multipass start openclaw"
fi
if [ -n "${XRCLAW_MODEL_URL:-}" ]; then
    model_record="XRCLAW_MODEL_URL=${XRCLAW_MODEL_URL%/}"$'\n'"XRCLAW_MODEL=${XRCLAW_MODEL:-}"
    record "$(sed -n 1p "$install_record")"
fi
step_done

# --- step 7: the XR Claw Server's models and packages ---------------------------------------------------------------
step 7 "Download speech models"
cd "$folder"
export OPENCLAW_SSH=$target
# Its tools came in step 3 and the Login Item in step 4: it neither installs nor asks for root.
XRCLAW_BREW=y XRCLAW_LOGIN_ITEM=n ./install-xr-claw-server.sh < /dev/null
step_done

# --- step 8: start and check ----------------------------------------------------------------------------------------
# Wi-Fi mode, its default: this start creates the certificates the headset needs. --keep: a job that an earlier install left
# keeps its cable mode and voiceprints file (read before the atomic server/ swap above).
step 8 "Start the XR Claw Server"
if [ "${#keep_args[@]}" -gt 0 ]; then
    ./xr-claw-autostart.sh enable --keep "${keep_args[@]}" < /dev/null
else
    ./xr-claw-autostart.sh enable --keep < /dev/null
fi
echo "The first start downloads more models: the check can take many minutes."
for try in $(seq 360); do
    checkpoint
    status=$(./xr-claw-autostart.sh status)
    # The tunnel reaches the OpenClaw Server, whose installer has asked Momo; in Wi-Fi mode Caddy serves the headset.
    ! { grep -qE 'Caddy HTTPS.*: answers|^Mode: cable' <<< "$status" && ! grep -q 'no answer' <<< "$status"; } || break
    [ "$try" != 360 ] || die "not everything answers:
$status
The log is $data_dir/xrclaw-server.log."
    [ $((try % 12)) != 0 ] || echo "still waiting for: $(grep 'no answer' <<< "$status" || true)"
    sleep 5
done
record "$version"
recorded=
step_done
exec 9>&-     # the headset step may leave the adb server running, which would keep the lock
echo
echo "XR Claw $version is set up. Both servers answer, and the XR Claw Server runs in the background."
open "$app" > /dev/null 2>&1 || true   # the tray, which the install ended

# --- step 9: the headset (optional) ---------------------------------------------------------------------------------
later="cd \"$folder\" && bash install-xr-claw-headset.sh --wait"
if grep -q '^Mode: cable' <<< "$status"; then
    step_skipped 9 "the XR Claw Server runs in cable mode; the headset step needs Wi-Fi mode"
    # The headset script sets the headset up for Wi-Fi mode only: the way there and back.
    release=${version%%-*}
    cat << EOF
The XR Claw Server runs in cable mode, as you set it before. The headset step needs Wi-Fi mode. To install the client of
this version and stay in cable mode, connect the headset and run, one after the other:
  cd "$folder" && ./xr-claw-autostart.sh enable && bash install-xr-claw-headset.sh --wait
  ./xr-claw-autostart.sh enable --cable
  tools/adb.sh shell rm /sdcard/Android/data/de.hawkiel.xrclaw.${release//./_}/files/xrclaw.json
  for port in 8080 8090 8100 18789; do tools/adb.sh reverse tcp:\$port tcp:\$port; done
The last line connects the headset over the cable: run it again after you unplug it. With a voiceprints file of your own,
add --voiceprints <path> to both enable commands.
EOF
    exit 0
fi
if [ "$headset" != y ]; then
    step_skipped 9
    echo "To install the XR Claw client on a headset later, in Terminal: $later"
    exit 0
fi
step 9 "Install on the headset"
result=0
# In the background and waited for: a signal ends wait at once, where it would wait for a command in the foreground.
XRCLAW_STEP=9 bash install-xr-claw-headset.sh --wait <&3 &
headset_wait=$!
wait "$headset_wait" || result=$?
headset_wait=
checkpoint
case $result in
    0) step_done ;;
    3) step_skipped 9; current= ;;   # skipped, and the script has said how to do it later
    *) echo "@@ step 9 failed the headset is not set up"; current=
       echo "The headset is not set up (see above); the servers are. Later, in Terminal: $later" ;;
esac
