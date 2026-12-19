#!/usr/bin/env bash
# Real Caddy HTTPS integration test (#403, ADR 0032).
# Skips cleanly with exit 0 when caddy is not installed on this machine.
# When caddy is present, starts four ephemeral loopback HTTP backends and runs ./start-xr-claw-services.sh --wifi
# with the real caddy binary, then verifies:
#   - TLS termination against Caddy's isolated local CA ($XRCLAW_TLS_DIR/caddy/pki/authorities/local/root.crt)
#   - Untrusted TLS fails closed when the local CA is not provided
#   - Prefix stripping on /openclaw/*, /whisper/*, /voice/*, /tts/*
#   - 401 on /whisper/* when Bearer token is missing or wrong, and 200 when valid
#   - 404 on unmatched paths
#
#   tools/test/caddy-https-integration-test.sh
set -uo pipefail

if ! command -v caddy > /dev/null 2>&1; then
    echo "SKIP: caddy is not installed; skipping real Caddy HTTPS integration test."
    exit 0
fi

repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d)
server_pid=
backend_pid=
cleanup() {
    [ -n "$server_pid" ] && { kill -TERM "$server_pid" 2>/dev/null; wait "$server_pid" 2>/dev/null; }
    [ -n "$backend_pid" ] && { kill -TERM "$backend_pid" 2>/dev/null; wait "$backend_pid" 2>/dev/null; }
    rm -rf "${fake:?}"
}
trap cleanup EXIT

# Allocate 5 free ephemeral loopback ports and run 4 tiny echo backends.
cat > "$fake/backends.py" <<'PY'
import http.server, json, socket, sys, threading

def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]

ports = {name: free_port() for name in ("openclaw", "whisper", "voice", "tts", "https")}
with open(sys.argv[1], "w") as f:
    for k, v in ports.items():
        f.write(f"{k}={v}\n")

def make_handler(name):
    class Handler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            auth = self.headers.get("Authorization", "")
            body = json.dumps({"backend": name, "path": self.path, "auth": auth}).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
        def log_message(self, *args):
            pass
    return Handler

servers = []
for name in ("openclaw", "whisper", "voice", "tts"):
    srv = http.server.ThreadingHTTPServer(("127.0.0.1", ports[name]), make_handler(name))
    t = threading.Thread(target=srv.serve_forever, daemon=True)
    t.start()
    servers.append(srv)

threading.Event().wait()
PY

python3 -I "$fake/backends.py" "$fake/ports.env" &
backend_pid=$!
for _ in $(seq 50); do [ -s "$fake/ports.env" ] && break; sleep 0.1; done
[ -s "$fake/ports.env" ] || { echo "FAIL: backends did not start"; exit 1; }
# shellcheck disable=SC1090
. "$fake/ports.env"

mkdir -p "$fake/bin" "$fake/home/models" "$fake/repo/tools"
: > "$fake/home/models/ggml-large-v3-turbo-q5_0.bin"
: > "$fake/home/models/ggml-silero-v5.1.2.bin"
cp "$repo/start-xr-claw-services.sh" "$fake/repo/"
cp "$repo/tools/openclaw-server-ssh.sh" "$repo/tools/xrclaw-paths.sh" "$fake/repo/tools/"

# Stub only the non-Caddy binaries so start-xr-claw-services.sh uses the real caddy and real curl.
printf '#!/bin/sh\nexec sleep 600\n' > "$fake/bin/whisper-server"
printf '#!/bin/sh\nexec sleep 600\n' > "$fake/bin/uv"
printf '#!/bin/sh\ncase "$*" in *"-O check"*) exit 1 ;; esac\nexit 0\n' > "$fake/bin/ssh"
printf '#!/bin/sh\nexit 1\n' > "$fake/bin/launchctl"
printf '#!/bin/sh\nprintf "Hardware Port: Wi-Fi\\nDevice: en0\\n"\n' > "$fake/bin/networksetup"
printf '#!/bin/sh\nif [ "$1" = getifaddr ]; then echo 127.0.0.1; exit 0; fi\nexit 1\n' > "$fake/bin/ipconfig"
chmod +x "$fake/bin/"*

token="integration-secret-token"
tls_dir="$fake/tls"
PATH="$fake/bin:$PATH" HOME="$fake/home" \
    OPENCLAW_SSH="test@127.0.0.1" \
    OPENCLAW_GATEWAY_TOKEN="$token" \
    XRCLAW_GATEWAY_PORT="$openclaw" \
    XRCLAW_WHISPER_PORT="$whisper" \
    XRCLAW_VOICE_PORT="$voice" \
    XRCLAW_TTS_PORT="$tts" \
    XRCLAW_HTTPS_PORT="$https" \
    XRCLAW_TLS_DIR="$tls_dir" \
    "$fake/repo/start-xr-claw-services.sh" --wifi > "$fake/server.log" 2>&1 &
server_pid=$!

ca="$tls_dir/caddy/pki/authorities/local/root.crt"
for _ in $(seq 100); do
    [ -s "$ca" ] && grep -q 'The XR Claw Server is up' "$fake/server.log" && break
    sleep 0.2
done

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

base="https://127.0.0.1:$https"
assert "local CA certificate is created under XRCLAW_TLS_DIR" [ -s "$ca" ]
assert "TLS without the local CA fails closed" bash -c "! curl -sf -m 5 '$base/openclaw/ping' >/dev/null 2>&1"

body=$(curl -sf --cacert "$ca" -m 5 "$base/openclaw/ping")
assert "/openclaw/ping strips prefix and reaches OpenClaw backend" bash -c "grep -q '\"backend\": \"openclaw\"' <<< '$body' && grep -q '\"path\": \"/ping\"' <<< '$body'"

body=$(curl -sf --cacert "$ca" -m 5 "$base/voice/ping")
assert "/voice/ping strips prefix and reaches voice analysis backend" bash -c "grep -q '\"backend\": \"voice\"' <<< '$body' && grep -q '\"path\": \"/ping\"' <<< '$body'"

body=$(curl -sf --cacert "$ca" -m 5 "$base/tts/ping")
assert "/tts/ping strips prefix and reaches TTS backend" bash -c "grep -q '\"backend\": \"tts\"' <<< '$body' && grep -q '\"path\": \"/ping\"' <<< '$body'"

code=$(curl -s --cacert "$ca" -m 5 -o /dev/null -w '%{http_code}' "$base/whisper/inference")
assert "/whisper/inference without token returns 401" [ "$code" = "401" ]

code=$(curl -s --cacert "$ca" -m 5 -o /dev/null -w '%{http_code}' -H "Authorization: Bearer wrong" "$base/whisper/inference")
assert "/whisper/inference with wrong token returns 401" [ "$code" = "401" ]

body=$(curl -sf --cacert "$ca" -m 5 -H "Authorization: Bearer $token" "$base/whisper/inference")
assert "/whisper/inference with valid token strips prefix and returns 200" bash -c "grep -q '\"backend\": \"whisper\"' <<< '$body' && grep -q '\"path\": \"/inference\"' <<< '$body'"

code=$(curl -s --cacert "$ca" -m 5 -o /dev/null -w '%{http_code}' "$base/unknown")
assert "unmatched path returns 404" [ "$code" = "404" ]

echo "$pass passed, $fail failed"
[ $fail = 0 ]
