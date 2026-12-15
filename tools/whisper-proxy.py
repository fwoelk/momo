#!/usr/bin/env python3
"""A recording proxy between the headset and the whisper server (#167).

Listens on 127.0.0.1:8081, saves every POST (request body, extracted WAV, headers, answer) as req<N>.bin, .wav,
.headers and .resp in the output folder, forwards it to the whisper server on 127.0.0.1:8080, and prints one line per
request with signal stats. Put it in with `adb reverse tcp:8080 tcp:8081`; run
`tools/deploy-headset.sh --no-build --no-install` to take it out again.

    python3 tools/whisper-proxy.py [out folder]     (default: tmp/whisper-captures)

The files hold the user's voice: delete them when done.
"""
import http.server
import io
import math
import os
import struct
import sys
import time
import urllib.request
import wave

LISTEN = ("127.0.0.1", 8081)
TARGET = "http://127.0.0.1:8080"
OUT = sys.argv[1] if len(sys.argv) > 1 else "tmp/whisper-captures"


def save_and_describe_wav(body: bytes, wav_path: str) -> str:
    riff = body.find(b"RIFF")
    if riff < 0 or body[riff + 8:riff + 12] != b"WAVE":
        return "no WAV"
    size = 8 + struct.unpack_from("<I", body, riff + 4)[0]
    wav_bytes = body[riff:riff + size]
    with open(wav_path, "wb") as f:
        f.write(wav_bytes)
    try:
        with wave.open(io.BytesIO(wav_bytes), "rb") as w:
            rate = w.getframerate()
            frames = w.getnframes()
            raw = w.readframes(frames)
        samples = [s / 32768.0 for (s,) in struct.iter_unpack("<h", raw)]
        if not samples or rate <= 0:
            return f"0 samples at {rate} Hz"
        peak = max(abs(x) for x in samples)
        rms = math.sqrt(sum(x * x for x in samples) / len(samples))
        zeros = sum(1 for x in samples if x == 0.0)
        return f"{len(samples) / rate:.2f} s at {rate} Hz, peak {peak:.4f}, rms {rms:.4f}, zeros {100.0 * zeros / len(samples):.0f}%"
    except Exception as error:
        return f"bad WAV ({error})"


class Handler(http.server.BaseHTTPRequestHandler):
    count = 0

    def do_POST(self):
        body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        Handler.count += 1
        name = os.path.join(OUT, f"req{Handler.count}")
        started = time.time()
        with open(name + ".bin", "wb") as f:
            f.write(body)
        with open(name + ".headers", "w") as f:
            f.write(str(self.headers))
        wav_info = save_and_describe_wav(body, name + ".wav")
        forwarded = urllib.request.Request(
            TARGET + self.path, data=body, headers={k: v for k, v in self.headers.items() if k.lower() != "host"})
        try:
            with urllib.request.urlopen(forwarded, timeout=60) as response:
                code, answer = response.status, response.read()
        except Exception as error:
            code, answer = 502, str(error).encode()
        with open(name + ".resp", "wb") as f:
            f.write(answer)
        print(
            f"req{Handler.count}: {len(body)} bytes ({wav_info}) -> {code} in {time.time() - started:.3f} s: {answer[:120]!r}",
            flush=True,
        )
        self.send_response(code)
        self.send_header("Content-Length", str(len(answer)))
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(answer)

    def do_GET(self):
        self.send_response(200)
        self.send_header("Content-Length", "2")
        self.end_headers()
        self.wfile.write(b"ok")

    def log_message(self, *args):
        pass


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    print(f"proxy on {LISTEN[0]}:{LISTEN[1]} -> {TARGET}, saving to {OUT}", flush=True)
    http.server.ThreadingHTTPServer(LISTEN, Handler).serve_forever()
