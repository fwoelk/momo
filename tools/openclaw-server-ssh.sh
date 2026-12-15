# Sourced by the tools: sets $OPENCLAW_GATEWAY_SSH, the gateway's SSH target. The environment variable OPENCLAW_GATEWAY_SSH wins;
# otherwise the first line of UserSettings/OpenClawGatewaySsh.txt (untracked). Stops the caller when neither is set.
# The setting is user@host or user@host:port (#324); with a port, $OPENCLAW_GATEWAY_SSH becomes ssh://user@host:port, which
# ssh takes as a destination, so the tools pass it on as it is. $OPENCLAW_GATEWAY_USER, _HOST and _PORT hold the parts.
if [ -z "${OPENCLAW_GATEWAY_SSH:-}" ]; then
    OPENCLAW_GATEWAY_SSH=$(head -n 1 "$(dirname "${BASH_SOURCE[0]}")/../UserSettings/OpenClawGatewaySsh.txt" 2> /dev/null || true)
fi
if [ -z "$OPENCLAW_GATEWAY_SSH" ]; then
    echo "The gateway's SSH target is not set: export OPENCLAW_GATEWAY_SSH=<user>@<host>[:<port>], or write it into UserSettings/OpenClawGatewaySsh.txt." >&2
    exit 1
fi
if [[ "${OPENCLAW_GATEWAY_SSH#ssh://}" =~ ^([^@:/]+)@([^@:/]+)(:([0-9]+))?$ ]]; then
    export OPENCLAW_GATEWAY_USER=${BASH_REMATCH[1]} OPENCLAW_GATEWAY_HOST=${BASH_REMATCH[2]} OPENCLAW_GATEWAY_PORT=${BASH_REMATCH[4]}
else
    echo "The gateway's SSH target '$OPENCLAW_GATEWAY_SSH' is not of the form user@host[:port] (OPENCLAW_GATEWAY_SSH or UserSettings/OpenClawGatewaySsh.txt)." >&2
    exit 1
fi
OPENCLAW_GATEWAY_SSH=$OPENCLAW_GATEWAY_USER@$OPENCLAW_GATEWAY_HOST
[ -z "$OPENCLAW_GATEWAY_PORT" ] || OPENCLAW_GATEWAY_SSH="ssh://$OPENCLAW_GATEWAY_SSH:$OPENCLAW_GATEWAY_PORT"
export OPENCLAW_GATEWAY_SSH
# $OPENCLAW_HOME is the SSH user's home directory on the gateway, where the workspaces and the plugin live (#314).
export OPENCLAW_HOME=/home/$OPENCLAW_GATEWAY_USER
