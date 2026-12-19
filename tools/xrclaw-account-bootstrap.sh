#!/usr/bin/env bash
# Idempotent per-account bootstrap for machine-wide XR Claw installations (#416, #438).
# Runs before starting services so a second (including non-admin) macOS account automatically:
#   1. Authenticates with Multipass using the shared passphrase in $XRCLAW_CONFIG_DIR/multipass-passphrase.
#   2. Starts the local openclaw VM if it is stopped.
#   3. Generates an owner-only ~/.ssh/xrclaw_ed25519 key, authorizes it in the VM, and writes ~/.ssh/{config,known_hosts}.
#   4. If a remote OpenClaw Server (no local VM) is configured and SSH fails, prints clear key-authorization instructions.
# No-op when running from a non-installed developer checkout.
set -euo pipefail

die() { echo "xrclaw-account-bootstrap.sh: $*" >&2; exit 1; }

dir=$(cd "$(dirname "$0")/.." && pwd -P)
if [ -f "$dir/tools/xrclaw-paths.sh" ]; then
    XRCLAW_APP_ROOT="$dir" . "$dir/tools/xrclaw-paths.sh"
fi
[ "${XRCLAW_INSTALLED:-0}" = 1 ] || exit 0

if [ -z "${OPENCLAW_SSH:-}" ] && [ ! -s "$XRCLAW_CONFIG_DIR/OpenClawSsh.txt" ]; then
    exit 0
fi
# shellcheck source=tools/openclaw-server-ssh.sh
. "$dir/tools/openclaw-server-ssh.sh"

# --- 1. Non-interactive Multipass authentication ---
if command -v multipass > /dev/null 2>&1; then
    if ! multipass list > /dev/null 2>&1; then
        passphrase_file="$XRCLAW_CONFIG_DIR/multipass-passphrase"
        if [ -r "$passphrase_file" ]; then
            passphrase=$(tr -d '\r\n' < "$passphrase_file")
            if [ -n "$passphrase" ]; then
                multipass authenticate "$passphrase" || die "could not authenticate this macOS account with Multipass."
            fi
        fi
    fi
fi

# --- 2. Detect local openclaw VM and start it if stopped ---
is_local_vm=0
vm_ip=
if command -v multipass > /dev/null 2>&1; then
    vm_info=$(multipass info openclaw 2> /dev/null || true)
    if [ -n "$vm_info" ]; then
        vm_ip=$(printf '%s\n' "$vm_info" | awk '/^IPv4:/ {print $2}')
        recorded_ip=$(cat "$XRCLAW_DATA_DIR/multipass-vm" 2> /dev/null || true)
        if [ -n "$vm_ip" ] && [ "$vm_ip" != "--" ] && [ "$vm_ip" = "$OPENCLAW_SSH_HOST" ]; then
            is_local_vm=1
        elif [ "${vm_ip:---}" = "--" ] && { [ "$recorded_ip" = "$OPENCLAW_SSH_HOST" ] || { [ -z "$recorded_ip" ] && [ "$OPENCLAW_SSH_USER" = "ubuntu" ]; }; }; then
            multipass start openclaw || die "could not start the virtual machine openclaw."
            vm_ip=$(multipass info openclaw 2> /dev/null | awk '/^IPv4:/ {print $2}')
            [ -n "$vm_ip" ] && [ "$vm_ip" != "--" ] || die "the virtual machine openclaw has no IP address."
            if [ "$vm_ip" = "$OPENCLAW_SSH_HOST" ] || [ "$recorded_ip" = "$OPENCLAW_SSH_HOST" ]; then
                is_local_vm=1
                mkdir -p "$XRCLAW_DATA_DIR" && printf '%s\n' "$vm_ip" > "$XRCLAW_DATA_DIR/multipass-vm"
            fi
        fi
    fi
fi

# --- 3. Local VM: per-account 0600 SSH key, authorized_keys, ~/.ssh/config & known_hosts ---
if [ "$is_local_vm" = 1 ]; then
    key="$HOME/.ssh/xrclaw_ed25519"
    needs_ssh=0
    [ -f "$key" ] && [ -f "$key.pub" ] || needs_ssh=1
    grep -qxF "Host $vm_ip" "$HOME/.ssh/config" 2> /dev/null || needs_ssh=1
    grep -q "^$vm_ip " "$HOME/.ssh/known_hosts" 2> /dev/null || needs_ssh=1
    if [ "$needs_ssh" = 1 ]; then
        mkdir -p -m 700 "$HOME/.ssh"
        if [ ! -f "$key" ] || [ ! -f "$key.pub" ]; then
            ssh-keygen -q -t ed25519 -N '' -C xrclaw -f "$key"
        fi
        chmod 600 "$key"
        public=$(cat "$key.pub")
        # macOS refuses this account's first connection to the VM ("No route to host") until XR Claw's Local Network
        # permission is granted, which it does after that first attempt: try again for up to a minute.
        for _ in $(seq 30); do
            multipass exec openclaw -- true < /dev/null 2> /dev/null && break
            sleep 2
        done
        multipass exec openclaw -- bash -c "set -euo pipefail; mkdir -p -m 700 ~/.ssh; grep -qxF '$public' ~/.ssh/authorized_keys 2> /dev/null || echo '$public' >> ~/.ssh/authorized_keys" < /dev/null
        hostkey=$(multipass exec openclaw -- cat /etc/ssh/ssh_host_ed25519_key.pub < /dev/null)
        touch "$HOME/.ssh/known_hosts" "$HOME/.ssh/config"
        ssh-keygen -R "$vm_ip" -f "$HOME/.ssh/known_hosts" > /dev/null 2>&1 || true
        known=$(grep -v ' xrclaw-installer$' "$HOME/.ssh/known_hosts" || true)
        {
            [ -z "$known" ] || printf '%s\n' "$known"
            echo "$vm_ip $hostkey xrclaw-installer"
        } > "$HOME/.ssh/known_hosts"
        others=$(awk '/^# XR Claw Installer: begin$/ {own=1} !own; /^# XR Claw Installer: end$/ {own=0}' "$HOME/.ssh/config")
        {
            [ -z "$others" ] || printf '%s\n' "$others"
            printf '%s\n' "# XR Claw Installer: begin" "Host $vm_ip" "    IdentityFile ~/.ssh/xrclaw_ed25519" "    IdentitiesOnly yes" \
                "# XR Claw Installer: end"
        } > "$HOME/.ssh/config"
        chmod 600 "$HOME/.ssh/config"
    fi
    exit 0
fi

# --- 4. Remote OpenClaw Server (no local VM): verify SSH and print guidance on failure ---
if ! env -u SSH_AUTH_SOCK ssh -S none -o BatchMode=yes -o UseKeychain=yes -o ConnectTimeout=10 "$OPENCLAW_SSH" true < /dev/null > /dev/null 2>&1; then
    cat >&2 << EOF
XR Claw: this macOS account cannot log in to the remote OpenClaw Server ($OPENCLAW_SSH) over SSH.
To authorize this account on the remote OpenClaw Server:
  1. If you do not have an SSH key yet:
     ssh-keygen -t ed25519 -N '' -f ~/.ssh/xrclaw_ed25519
  2. Authorize its public key on the remote OpenClaw Server:
     ssh-copy-id -i ~/.ssh/xrclaw_ed25519.pub $OPENCLAW_SSH
     (or append ~/.ssh/xrclaw_ed25519.pub to ~/.ssh/authorized_keys on $OPENCLAW_SSH)
Then start XR Claw again.
EOF
    exit 1
fi
