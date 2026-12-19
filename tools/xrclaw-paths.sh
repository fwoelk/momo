# Shared path-resolution layer for XR Claw (#416, #437).
# Sourced by server, installer, autostart, and headset scripts (Bash 3.2 and /bin/sh compatible).
#
# Resolves paths into the fixed machine-wide root ($XRCLAW_SYSTEM_DIR, default /Library/Application Support/XRClaw)
# when running from an installed copy ($XRCLAW_SYSTEM_DIR/server), while keeping direct developer git-checkout runs
# isolated in per-account home paths (~/.xrclaw, ~/models, UserSettings).
#
# Primary test seam: XRCLAW_SYSTEM_DIR and XRCLAW_LAUNCH_AGENTS_DIR.

_xrclaw_resolve_path() {
    _xr_p=$1
    _xr_rest=
    while [ ! -d "$_xr_p" ] && [ "$_xr_p" != "/" ] && [ "$_xr_p" != "." ]; do
        _xr_rest="/$(basename "$_xr_p")$_xr_rest"
        _xr_p=$(dirname "$_xr_p")
    done
    if [ -d "$_xr_p" ]; then
        _xr_p=$(cd "$_xr_p" && pwd -P)
    fi
    printf '%s' "${_xr_p%/}$_xr_rest"
}

if [ -z "${XRCLAW_APP_ROOT:-}" ]; then
    if [ -n "${BASH_SOURCE[0]:-}" ]; then
        _xr_self_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
        XRCLAW_APP_ROOT=$(cd "$_xr_self_dir/.." && pwd -P)
    else
        XRCLAW_APP_ROOT=$(pwd -P)
    fi
else
    XRCLAW_APP_ROOT=$(_xrclaw_resolve_path "$XRCLAW_APP_ROOT")
fi

XRCLAW_SYSTEM_DIR=$(_xrclaw_resolve_path "${XRCLAW_SYSTEM_DIR:-/Library/Application Support/XRClaw}")
XRCLAW_LAUNCH_AGENTS_DIR="${XRCLAW_LAUNCH_AGENTS_DIR:-/Library/LaunchAgents}"
XRCLAW_INSTALL_RECORD="$XRCLAW_SYSTEM_DIR/install"

if [ "$XRCLAW_APP_ROOT" = "$XRCLAW_SYSTEM_DIR/server" ]; then
    XRCLAW_INSTALLED=1
    XRCLAW_SERVER_DIR="$XRCLAW_SYSTEM_DIR/server"
    XRCLAW_CONFIG_DIR="${XRCLAW_CONFIG_DIR:-$XRCLAW_SYSTEM_DIR/config}"
    XRCLAW_DATA_DIR="${XRCLAW_DATA_DIR:-$XRCLAW_SYSTEM_DIR/data}"
    XRCLAW_MODELS_DIR="${XRCLAW_MODELS_DIR:-$XRCLAW_SYSTEM_DIR/models}"
    XRCLAW_CACHE_DIR="${XRCLAW_CACHE_DIR:-$XRCLAW_SYSTEM_DIR/cache}"
    XRCLAW_TLS_DIR="${XRCLAW_TLS_DIR:-$XRCLAW_DATA_DIR/tls}"
    XRCLAW_LOG_FILE="$XRCLAW_DATA_DIR/xrclaw-server.log"
    XRCLAW_HF_HOME="${HF_HOME:-$XRCLAW_CACHE_DIR/huggingface}"
    XRCLAW_ECAPA_CACHE="${XRCLAW_ECAPA_CACHE:-$XRCLAW_CACHE_DIR/xrclaw-ecapa}"
    XRCLAW_UV_CACHE_DIR="${UV_CACHE_DIR:-$XRCLAW_CACHE_DIR/uv/cache}"
    XRCLAW_UV_PYTHON_INSTALL_DIR="${UV_PYTHON_INSTALL_DIR:-$XRCLAW_CACHE_DIR/uv/python}"
else
    XRCLAW_INSTALLED=0
    XRCLAW_SERVER_DIR="$XRCLAW_APP_ROOT"
    XRCLAW_CONFIG_DIR="${XRCLAW_CONFIG_DIR:-$XRCLAW_APP_ROOT/UserSettings}"
    XRCLAW_DATA_DIR="${XRCLAW_DATA_DIR:-$HOME/.xrclaw}"
    XRCLAW_MODELS_DIR="${XRCLAW_MODELS_DIR:-$HOME/models}"
    XRCLAW_CACHE_DIR="${XRCLAW_CACHE_DIR:-$HOME/.cache}"
    XRCLAW_TLS_DIR="${XRCLAW_TLS_DIR:-$XRCLAW_DATA_DIR/tls}"
    XRCLAW_LOG_FILE="$HOME/Library/Logs/xrclaw-server.log"
    XRCLAW_HF_HOME="${HF_HOME:-}"
    XRCLAW_ECAPA_CACHE="${XRCLAW_ECAPA_CACHE:-$HOME/.cache/xrclaw-ecapa}"
    XRCLAW_UV_CACHE_DIR="${UV_CACHE_DIR:-}"
    XRCLAW_UV_PYTHON_INSTALL_DIR="${UV_PYTHON_INSTALL_DIR:-}"
fi

unset _xr_p _xr_rest _xr_self_dir

# Resolves the TLS directory containing Caddy's local CA, honoring an explicit override first, then installed mode,
# then local ~/.xrclaw/tls, then a machine-wide install's data/tls when an install record and CA exist.
xrclaw_resolve_tls_dir() {
    _xr_explicit=${1:-}
    _xr_ca_rel="caddy/pki/authorities/local/root.crt"
    if [ -n "$_xr_explicit" ]; then
        printf '%s' "$_xr_explicit"
    elif [ "${XRCLAW_INSTALLED:-0}" = 1 ]; then
        printf '%s' "$XRCLAW_TLS_DIR"
    elif [ -s "$HOME/.xrclaw/tls/$_xr_ca_rel" ]; then
        printf '%s' "$HOME/.xrclaw/tls"
    elif [ -f "$XRCLAW_INSTALL_RECORD" ] && [ -s "$XRCLAW_SYSTEM_DIR/data/tls/$_xr_ca_rel" ]; then
        printf '%s' "$XRCLAW_SYSTEM_DIR/data/tls"
    else
        printf '%s' "$HOME/.xrclaw/tls"
    fi
    unset _xr_explicit _xr_ca_rel
}

# Resolves the OpenClawToken.txt path, preferring the caller's local path and falling back to the machine-wide
# config/OpenClawToken.txt when the local file is absent and an install record exists.
xrclaw_resolve_token_file() {
    _xr_local=$1
    if [ ! -f "$_xr_local" ] && [ -f "$XRCLAW_INSTALL_RECORD" ] && [ -s "$XRCLAW_SYSTEM_DIR/config/OpenClawToken.txt" ]; then
        printf '%s' "$XRCLAW_SYSTEM_DIR/config/OpenClawToken.txt"
    else
        printf '%s' "$_xr_local"
    fi
    unset _xr_local
}
