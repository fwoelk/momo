#!/bin/bash
# A fake XR Claw Installer script (#447): it prints the recorded output of the real one (tray/installer-fixtures, recorded from
# tools/test/install-xr-claw-test.sh), a line at a time, and changes nothing. It lets the installer window be developed and shown
# without changing this Mac:
#   XRCLAW_INSTALLER_SCRIPT="$PWD/tray/installer/fake/install-xr-claw.sh" \
#       "tray/installer/src-tauri/target/release/bundle/macos/Install XR Claw.app/Contents/MacOS/install-xr-claw"
# FAKE_CHECK=no-homebrew blocks the system check; FAKE_CHECK=older|same|newer|legacy|vm finds an existing installation (#449: its
# fixtures are of an installer v1.2.3); XRCLAW_ACTION update, re-install or use-vm plays an update, which FAKE_FAIL=1 fails at step 6
# (the VM back at its snapshot); FAKE_FAIL=1 fails the VM step otherwise; an API key "wrong" is refused; FAKE_DELAY is the
# pause before each step line (default 0.4 s). With the headset ticked, step 9 waits for a line on the input, as the real one does:
# s (the window's Skip) skips it, another line (Retry) finds the headset. As the real one, SIGTERM (Cancel) stops it before the next
# step line, reporting the step cancelled (#448). FAKE_FAIL=1 and FAKE_PASSWORD=1 (the administrator dialog cancelled) take effect
# every other run: Start again then plays the run that goes on, with the steps already done.
set -euo pipefail
cancel_asked= current=
trap 'cancel_asked=1' TERM
recorded="$(cd "$(dirname "$0")/../../installer-fixtures" && pwd)"
play() {
    while IFS= read -r line; do
        [[ $line != "@@ "* ]] || sleep "${FAKE_DELAY:-0.4}"
        [[ $line != "@@ step "*" start "* ]] || { current=${line#@@ step }; current=${current%% *}; }
        if [ -n "$cancel_asked" ] && [[ $line == "@@ step "* ]]; then echo "@@ step $current cancelled"; exit 130; fi
        printf '%s\n' "$line"
        if [[ $line == "@@ step 9 waiting "* ]] && read -r answer <&3 && [[ $answer == s* ]]; then
            sed '1,/^@@ step 9 waiting /d' "$recorded/install-headset-skipped.txt"; return
        fi
    done < "$recorded/$1.txt"
}
exec 3<&0
case ${1:-install} in
    check)
        case ${FAKE_CHECK:-} in
            no-homebrew | newer | legacy) play "check-$FAKE_CHECK"; exit 1 ;;
            older | same | vm) play "check-$FAKE_CHECK" ;;
            *) play check-nothing ;;
        esac ;;
    models)
        if [ "${XRCLAW_MODEL_API_KEY:-}" = wrong ]; then FAKE_DELAY=0 play models-wrong-key; exit 1; fi
        FAKE_DELAY=0 play models-listed ;;
    install)
        once="${TMPDIR:-/tmp}/xrclaw-fake-once"
        if [ -e "$once" ]; then rm -f "$once"; play install-again; exit; fi
        if [ "${XRCLAW_ACTION:-install}" != install ]; then
            if [ -n "${FAKE_FAIL:-}" ]; then : > "$once"; play install-update-fails; exit 1; fi
            play install-update; exit
        fi
        if [ -n "${FAKE_FAIL:-}" ]; then : > "$once"; play install-vm-fails; exit 1; fi
        if [ -n "${FAKE_PASSWORD:-}" ]; then : > "$once"; play install-password-cancelled; exit 1; fi
        if [ "${XRCLAW_HEADSET:-n}" = y ]; then play install-headset; else play install-fresh; fi ;;
esac
