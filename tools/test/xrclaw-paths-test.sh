#!/usr/bin/env bash
# Tests tools/xrclaw-paths.sh: machine-wide installed layout vs dev checkout isolation, symlink resolution, and env overrides (#437).
#   tools/test/xrclaw-paths-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "${scratch:?}"' EXIT

unset XRCLAW_SYSTEM_DIR XRCLAW_LAUNCH_AGENTS_DIR XRCLAW_CONFIG_DIR XRCLAW_DATA_DIR XRCLAW_MODELS_DIR XRCLAW_CACHE_DIR
unset XRCLAW_TLS_DIR XRCLAW_ECAPA_CACHE HF_HOME UV_CACHE_DIR UV_PYTHON_INSTALL_DIR XRCLAW_APP_ROOT

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

# Create a scratch machine-wide root and a separate dev checkout
sys="$scratch/sys"
dev="$scratch/dev"
home="$scratch/home"
la="$scratch/launchagents"
mkdir -p "$sys/server/tools" "$sys/config" "$sys/data" "$sys/models" "$sys/cache" "$dev/tools" "$home" "$la"
cp "$repo/tools/xrclaw-paths.sh" "$sys/server/tools/" 2>/dev/null || true
cp "$repo/tools/xrclaw-paths.sh" "$dev/tools/" 2>/dev/null || true

probe_script='
. "$1"
printf "INSTALLED=%s\n" "${XRCLAW_INSTALLED:-}"
printf "SYSTEM_DIR=%s\n" "${XRCLAW_SYSTEM_DIR:-}"
printf "LAUNCH_AGENTS_DIR=%s\n" "${XRCLAW_LAUNCH_AGENTS_DIR:-}"
printf "INSTALL_RECORD=%s\n" "${XRCLAW_INSTALL_RECORD:-}"
printf "SERVER_DIR=%s\n" "${XRCLAW_SERVER_DIR:-}"
printf "CONFIG_DIR=%s\n" "${XRCLAW_CONFIG_DIR:-}"
printf "DATA_DIR=%s\n" "${XRCLAW_DATA_DIR:-}"
printf "MODELS_DIR=%s\n" "${XRCLAW_MODELS_DIR:-}"
printf "CACHE_DIR=%s\n" "${XRCLAW_CACHE_DIR:-}"
printf "TLS_DIR=%s\n" "${XRCLAW_TLS_DIR:-}"
printf "LOG_FILE=%s\n" "${XRCLAW_LOG_FILE:-}"
printf "HF_HOME=%s\n" "${XRCLAW_HF_HOME:-}"
printf "ECAPA_CACHE=%s\n" "${XRCLAW_ECAPA_CACHE:-}"
printf "UV_CACHE_DIR=%s\n" "${XRCLAW_UV_CACHE_DIR:-}"
printf "UV_PYTHON_INSTALL_DIR=%s\n" "${XRCLAW_UV_PYTHON_INSTALL_DIR:-}"
'

sys_real=$(cd "$sys" && pwd -P)
dev_real=$(cd "$dev" && pwd -P)

# 1. Installed copy resolves all machine-wide paths
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$la" bash -c "$probe_script" _ "$sys/server/tools/xrclaw-paths.sh" 2>&1)
has() { grep -qxF -- "$1" <<< "$out"; }
assert "installed copy sets XRCLAW_INSTALLED=1" has "INSTALLED=1"
assert "installed copy resolves SYSTEM_DIR" has "SYSTEM_DIR=$sys_real"
assert "installed copy resolves LAUNCH_AGENTS_DIR" has "LAUNCH_AGENTS_DIR=$la"
assert "installed copy resolves INSTALL_RECORD" has "INSTALL_RECORD=$sys_real/install"
assert "installed copy resolves SERVER_DIR" has "SERVER_DIR=$sys_real/server"
assert "installed copy resolves CONFIG_DIR" has "CONFIG_DIR=$sys_real/config"
assert "installed copy resolves DATA_DIR" has "DATA_DIR=$sys_real/data"
assert "installed copy resolves MODELS_DIR" has "MODELS_DIR=$sys_real/models"
assert "installed copy resolves CACHE_DIR" has "CACHE_DIR=$sys_real/cache"
assert "installed copy resolves TLS_DIR" has "TLS_DIR=$sys_real/data/tls"
assert "installed copy resolves LOG_FILE" has "LOG_FILE=$sys_real/data/xrclaw-server.log"
assert "installed copy resolves HF_HOME" has "HF_HOME=$sys_real/cache/huggingface"
assert "installed copy resolves ECAPA_CACHE" has "ECAPA_CACHE=$sys_real/cache/xrclaw-ecapa"
assert "installed copy resolves UV_CACHE_DIR" has "UV_CACHE_DIR=$sys_real/cache/uv/cache"
assert "installed copy resolves UV_PYTHON_INSTALL_DIR" has "UV_PYTHON_INSTALL_DIR=$sys_real/cache/uv/python"

# 2. Dev checkout stays isolated even when XRCLAW_SYSTEM_DIR has an installed copy
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_LAUNCH_AGENTS_DIR="$la" bash -c "$probe_script" _ "$dev/tools/xrclaw-paths.sh" 2>&1)
assert "dev checkout sets XRCLAW_INSTALLED=0" has "INSTALLED=0"
assert "dev checkout resolves CONFIG_DIR to UserSettings" has "CONFIG_DIR=$dev_real/UserSettings"
assert "dev checkout resolves DATA_DIR to ~/.xrclaw" has "DATA_DIR=$home/.xrclaw"
assert "dev checkout resolves MODELS_DIR to ~/models" has "MODELS_DIR=$home/models"
assert "dev checkout resolves TLS_DIR to ~/.xrclaw/tls" has "TLS_DIR=$home/.xrclaw/tls"
assert "dev checkout resolves LOG_FILE to ~/Library/Logs/xrclaw-server.log" has "LOG_FILE=$home/Library/Logs/xrclaw-server.log"
assert "dev checkout resolves ECAPA_CACHE to ~/.cache/xrclaw-ecapa" has "ECAPA_CACHE=$home/.cache/xrclaw-ecapa"
assert "dev checkout leaves HF_HOME empty by default" has "HF_HOME="
assert "dev checkout leaves UV_CACHE_DIR empty by default" has "UV_CACHE_DIR="
assert "dev checkout leaves UV_PYTHON_INSTALL_DIR empty by default" has "UV_PYTHON_INSTALL_DIR="

# 3. Symlinked XRCLAW_SYSTEM_DIR still matches installed copy
ln -s "$sys" "$scratch/sys-link"
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$scratch/sys-link" bash -c "$probe_script" _ "$sys/server/tools/xrclaw-paths.sh" 2>&1)
assert "symlinked XRCLAW_SYSTEM_DIR detects installed copy" has "INSTALLED=1"
assert "symlinked XRCLAW_SYSTEM_DIR resolves canonical CONFIG_DIR" has "CONFIG_DIR=$sys_real/config"

# 4. Explicit env overrides win
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$sys" XRCLAW_TLS_DIR="/custom/tls" HF_HOME="/custom/hf" XRCLAW_ECAPA_CACHE="/custom/ecapa" UV_CACHE_DIR="/custom/uvc" UV_PYTHON_INSTALL_DIR="/custom/uvp" \
    bash -c "$probe_script" _ "$sys/server/tools/xrclaw-paths.sh" 2>&1)
assert "explicit XRCLAW_TLS_DIR wins" has "TLS_DIR=/custom/tls"
assert "explicit HF_HOME wins" has "HF_HOME=/custom/hf"
assert "explicit XRCLAW_ECAPA_CACHE wins" has "ECAPA_CACHE=/custom/ecapa"
assert "explicit UV_CACHE_DIR wins" has "UV_CACHE_DIR=/custom/uvc"
assert "explicit UV_PYTHON_INSTALL_DIR wins" has "UV_PYTHON_INSTALL_DIR=/custom/uvp"

# 5. Works under /bin/sh (used by start-xr-claw-services.sh)
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$sys" /bin/sh -c "$probe_script" _ "$sys/server/tools/xrclaw-paths.sh" 2>&1)
assert "works under /bin/sh" has "INSTALLED=1"

# 6. Shared TLS CA and Gateway token fallback resolution helpers
mkdir -p "$sys/data/tls/caddy/pki/authorities/local" "$sys/config"
echo "sys-ca" > "$sys/data/tls/caddy/pki/authorities/local/root.crt"
echo "sys-token" > "$sys/config/OpenClawToken.txt"
printf '%s\n' "v1.0.0" "$sys/server" "/Applications/XR Claw.app" > "$sys/install"
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$sys" bash -c '. "$1"; echo "TLS=$(xrclaw_resolve_tls_dir)"; echo "TOK=$(xrclaw_resolve_token_file "$2")"' _ "$dev/tools/xrclaw-paths.sh" "$dev/UserSettings/OpenClawToken.txt" 2>&1)
assert "checkout falls back to machine-wide TLS dir when install record and CA exist" has "TLS=$sys_real/data/tls"
assert "checkout falls back to machine-wide token when local token is absent" has "TOK=$sys_real/config/OpenClawToken.txt"
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$sys" bash -c '. "$1"; echo "TLS=$(xrclaw_resolve_tls_dir /explicit/tls)"' _ "$dev/tools/xrclaw-paths.sh" 2>&1)
assert "explicit TLS dir wins over fallback" has "TLS=/explicit/tls"
mkdir -p "$home/.xrclaw/tls/caddy/pki/authorities/local" "$dev/UserSettings"
echo "home-ca" > "$home/.xrclaw/tls/caddy/pki/authorities/local/root.crt"
echo "local-token" > "$dev/UserSettings/OpenClawToken.txt"
out=$(HOME="$home" XRCLAW_SYSTEM_DIR="$sys" bash -c '. "$1"; echo "TLS=$(xrclaw_resolve_tls_dir)"; echo "TOK=$(xrclaw_resolve_token_file "$2")"' _ "$dev/tools/xrclaw-paths.sh" "$dev/UserSettings/OpenClawToken.txt" 2>&1)
assert "checkout prefers local HOME TLS dir when present" has "TLS=$home/.xrclaw/tls"
assert "checkout prefers local UserSettings token when present" has "TOK=$dev/UserSettings/OpenClawToken.txt"

echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
