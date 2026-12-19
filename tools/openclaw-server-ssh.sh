# Sourced by the tools: sets $OPENCLAW_SSH, the OpenClaw Server's SSH target. The environment variable OPENCLAW_SSH wins;
# otherwise the first line of $XRCLAW_CONFIG_DIR/OpenClawSsh.txt (UserSettings/OpenClawSsh.txt in a checkout, or
# config/OpenClawSsh.txt in a machine-wide install). Stops the caller when neither is set.
# The setting is user@host or user@host:port (#324); with a port, $OPENCLAW_SSH becomes ssh://user@host:port, which
# ssh takes as a destination, so the tools pass it on as it is. $OPENCLAW_SSH_USER, _HOST and _PORT hold the parts.
if [ -f "$(dirname "${BASH_SOURCE[0]}")/xrclaw-paths.sh" ]; then
    . "$(dirname "${BASH_SOURCE[0]}")/xrclaw-paths.sh"
fi
_xrclaw_ssh_file="${XRCLAW_CONFIG_DIR:-$(dirname "${BASH_SOURCE[0]}")/../UserSettings}/OpenClawSsh.txt"
if [ -z "${OPENCLAW_SSH:-}" ]; then
    OPENCLAW_SSH=$(head -n 1 "$_xrclaw_ssh_file" 2> /dev/null || true)
fi
if [ -z "$OPENCLAW_SSH" ]; then
    echo "The OpenClaw Server's SSH target is not set: export OPENCLAW_SSH=<user>@<host>[:<port>], or write it into $_xrclaw_ssh_file." >&2
    exit 1
fi
if [[ "${OPENCLAW_SSH#ssh://}" =~ ^([^@:/]+)@([^@:/]+)(:([0-9]+))?$ ]]; then
    export OPENCLAW_SSH_USER=${BASH_REMATCH[1]} OPENCLAW_SSH_HOST=${BASH_REMATCH[2]} OPENCLAW_SSH_PORT=${BASH_REMATCH[4]}
else
    echo "The OpenClaw Server's SSH target '$OPENCLAW_SSH' is not of the form user@host[:port] (OPENCLAW_SSH or $_xrclaw_ssh_file)." >&2
    exit 1
fi
unset _xrclaw_ssh_file
OPENCLAW_SSH=$OPENCLAW_SSH_USER@$OPENCLAW_SSH_HOST
[ -z "$OPENCLAW_SSH_PORT" ] || OPENCLAW_SSH="ssh://$OPENCLAW_SSH:$OPENCLAW_SSH_PORT"
export OPENCLAW_SSH
# $OPENCLAW_HOME is the SSH user's home directory on the gateway, where the workspaces and the plugin live (#314).
export OPENCLAW_HOME=/home/$OPENCLAW_SSH_USER
