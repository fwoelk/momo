# /// script
# requires-python = ">=3.10,<3.13"
# dependencies = ["mlx-audio==0.5.8", "audiotsm==0.1.2", "numpy"]
# ///
"""Text-to-speech server: speaks text in the voice a style instruction describes, streamed while it is generated.

Runs Qwen3-TTS 1.7B CustomVoice (Alibaba Qwen, Apache 2.0) locally with MLX on Apple Silicon. POST JSON to /tts:

  {"text": "Hello there!", "instruct": "Joyful, happy and cheerful."}

instruct is the style instruction for the model (see GLOSSARY.md); the client words the emotion, the server only
speaks it. A request without it, with an empty one or with one of over 500 characters gets a 400. The response is
raw 16-bit little-endian mono PCM, sent in chunks while the speech is generated, with Content-Type
"audio/L16;rate=24000;channels=1".

The model has no speed setting, so the speech is made faster afterwards (--speed), keeping its pitch: WSOLA time
stretching (audiotsm, MIT), applied chunk by chunk while the speech streams.

The generation is limited by the length of the text (max_tokens_for), so a text for which the model never ends its
speech (#198) gives some seconds of audio and not the model's 328 s.

With --require-token (Wi-Fi mode, ADR 0017) every request needs the OpenClaw Server token as "Authorization: Bearer <token>"
(OPENCLAW_GATEWAY_TOKEN or UserSettings/OpenClawToken.txt) and gets 401 without it.

Usage:
  uv run tools/tts/tts_server.py [--model mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit] [--port 8100] [--host 127.0.0.1] [--voice aiden] [--speed 1] [--temperature 0.3] [--seed 42] [--require-token]
"""
import argparse
import hmac
import json
import os
import signal
import socketserver
import sys
import time
from http.server import BaseHTTPRequestHandler, HTTPServer
import numpy as np
from audiotsm import wsola
from audiotsm.io.array import ArrayReader, ArrayWriter
from transformers import AutoConfig, PretrainedConfig
from transformers.models.auto.configuration_auto import CONFIG_MAPPING

DEFAULT_MODEL = "mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit"
STREAMING_INTERVAL = 0.32   # seconds of audio per chunk; the first chunk arrives after about 0.15 s
DEFAULT_TEMPERATURE = 0.3
DEFAULT_SEED = 42
DEFAULT_VOICE = "aiden"
DEFAULT_SPEED = 1.0   # the time stretch cuts off the end of every sentence (see ADR 0005), so the model's own pace

MAX_INSTRUCT_LENGTH = 500

# The model ends its speech with a token of its own; for some texts it never does (#198) and runs on to its limit of 4096
# tokens, 328 s. So the generation is limited by the text: normal speech is 15 to 19 characters per second, and the limit
# allows 6 (a slow style) plus 2 s, which is 3 to 4 times what the speech needs. The model counts the tokens per segment
# (a line of the text), so a text of several lines may run on for the limit of each line.
MAX_TOKENS = 4096
TOKENS_PER_SECOND = 12.5
MIN_CHARACTERS_PER_SECOND = 6
EXTRA_SECONDS = 2


def max_tokens_for(text):
    """The most tokens the model may generate for text: a few times what speaking it needs."""
    seconds = len(text) / MIN_CHARACTERS_PER_SECOND + EXTRA_SECONDS
    return min(MAX_TOKENS, int(seconds * TOKENS_PER_SECOND))

MODEL_ALIASES = {
    "Qwen3-TTS 1.7B CustomVoice": "mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit",
    "Qwen3-TTS 0.6B CustomVoice": "mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit",
}


def register_qwen3_tts_config():
    """Tells transformers that "qwen3_tts" is a model type. It does not know it, so AutoTokenizer in mlx-audio's
    post_load_hook falls back to a config without a type and warns "a model of type `qwen3_tts` to instantiate a model
    of type ``". The tokenizer is the same (Qwen2Tokenizer); a type that transformers or mlx-audio registers is kept."""
    class Qwen3TtsConfig(PretrainedConfig):
        model_type = "qwen3_tts"

    if "qwen3_tts" not in CONFIG_MAPPING:
        AutoConfig.register("qwen3_tts", Qwen3TtsConfig)


class Synthesizer:
    def __init__(self, voice=DEFAULT_VOICE, speed=DEFAULT_SPEED, model_path=DEFAULT_MODEL,
                 temperature=DEFAULT_TEMPERATURE, seed=DEFAULT_SEED):
        from mlx_audio.tts.utils import load_model
        import mlx.core as mx
        register_qwen3_tts_config()
        self.mx = mx
        self.model_path = model_path
        self.model = load_model(model_path)
        self.models = {model_path: self.model}
        self.sample_rate = self.model.sample_rate
        if hasattr(self.model, "get_supported_speakers") and self.model.get_supported_speakers():
            if voice not in self.model.get_supported_speakers():
                sys.exit(f"Unknown voice {voice!r}, available: {', '.join(self.model.get_supported_speakers())}")
        self.voice = voice
        self.speed = speed
        self.temperature = temperature
        self.seed = seed

    def __call__(self, text, instruct, model=None, speaker=None, speed=None, temperature=None, language=None):
        """Yields the speech as chunks of 16-bit PCM bytes, made faster by the speed factor."""
        def pcm(audio):
            return (np.clip(audio, -1, 1) * 32767).astype("<i2").tobytes()

        if self.seed is not None and self.seed >= 0:
            self.mx.random.seed(self.seed)

        target_model = MODEL_ALIASES.get(model, model) if model else self.model_path
        if target_model not in self.models:
            from mlx_audio.tts.utils import load_model
            self.models[target_model] = load_model(target_model)
        active_model = self.models[target_model]

        eff_speed = speed if (speed is not None and speed > 0) else self.speed
        eff_temp = temperature if (temperature is not None and temperature >= 0) else self.temperature
        eff_lang = (language or "english").lower()

        gen_kwargs = {
            "text": text,
            "instruct": instruct,
            "temperature": eff_temp,
            "lang_code": eff_lang,
            "stream": True,
            "streaming_interval": STREAMING_INTERVAL,
            "max_tokens": max_tokens_for(text),
        }
        if hasattr(active_model, "get_supported_speakers"):
            supported = active_model.get_supported_speakers()
            if supported:
                req_speaker = speaker or self.voice
                gen_kwargs["voice"] = req_speaker if req_speaker in supported else supported[0]

        # One stretcher per text: it keeps the end of each chunk to join it smoothly to the next.
        tsm = wsola(1, speed=eff_speed) if eff_speed != 1 else None
        for result in active_model.generate(**gen_kwargs):
            audio = np.array(result.audio, dtype=np.float32)
            if tsm:
                writer = ArrayWriter(1)
                tsm.run(ArrayReader(audio[np.newaxis]), writer, flush=False)
                audio = writer.data[0]
            yield pcm(audio)
        if tsm:
            writer = ArrayWriter(1)
            tsm.flush_to(writer)
            yield pcm(writer.data[0])

MAX_UNAUTHORIZED_BODY = 16 * 1024 * 1024


def _config_dir():
    if os.environ.get("XRCLAW_CONFIG_DIR"):
        return os.environ["XRCLAW_CONFIG_DIR"]
    system_dir = os.path.realpath(os.environ.get("XRCLAW_SYSTEM_DIR", "/Library/Application Support/XRClaw"))
    app_root = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
    if app_root == os.path.join(system_dir, "server"):
        return os.path.join(system_dir, "config")
    return os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "UserSettings")


def load_token():
    """The gateway token, from OPENCLAW_GATEWAY_TOKEN or <config_dir>/OpenClawToken.txt; exits without one."""
    token = os.environ.get("OPENCLAW_GATEWAY_TOKEN", "").strip()
    path = os.path.join(_config_dir(), "OpenClawToken.txt")
    if not token and os.path.isfile(path):
        with open(path) as f:
            token = f.read().strip()
    if not token:
        sys.exit(f"No OpenClaw Server token: set OPENCLAW_GATEWAY_TOKEN or create {path}.")
    return token


def is_health_check(method, path):
    """GET / is the health endpoint: open without the token, not logged. start-xr-claw-services.sh and ServiceCheck probe it."""
    return method == "GET" and path == "/"


def make_handler(synthesize, token=None):
    """The request handler; with a token, a request without "Authorization: Bearer <token>" is answered with 401."""
    class Handler(BaseHTTPRequestHandler):
        def authorized(self):
            if token is None or hmac.compare_digest(self.headers.get("Authorization", "").encode(), f"Bearer {token}".encode()):
                return True
            # Read what the client sends, or a large upload meets a reset connection instead of the 401.
            self.rfile.read(min(int(self.headers.get("Content-Length", 0)), MAX_UNAUTHORIZED_BODY))
            self.send_json(401, {"error": "missing or wrong token"})
            return False

        def log_request(self, code="-", size="-"):
            if not is_health_check(self.command, self.path):
                super().log_request(code, size)

        def do_GET(self):
            if is_health_check(self.command, self.path):
                return self.send_json(200, {"status": "ok"})
            if not self.authorized():
                return
            self.send_json(404, {"error": "not found"})

        def do_POST(self):
            if not self.authorized():
                return
            if self.path != "/tts":
                return self.send_json(404, {"error": "not found"})
            try:
                request = json.loads(self.rfile.read(int(self.headers.get("Content-Length", 0))))
                text = request["text"].strip()
                instruct = request["instruct"].strip()
            except (ValueError, KeyError, TypeError, AttributeError) as e:
                return self.send_json(400, {"error": f"invalid request: {e or type(e).__name__}"})
            if not text:
                return self.send_json(400, {"error": "empty text"})
            if not instruct:
                return self.send_json(400, {"error": "empty instruct"})
            if len(instruct) > MAX_INSTRUCT_LENGTH:
                return self.send_json(400, {"error": f"instruct is longer than {MAX_INSTRUCT_LENGTH} characters"})

            req_model = request.get("model")
            req_speaker = request.get("speaker") or request.get("voice")
            req_speed = float(request["speed"]) if "speed" in request and request["speed"] is not None else None
            req_temp = float(request["temperature"]) if "temperature" in request and request["temperature"] is not None else None
            req_lang = request.get("language") or request.get("lang_code")

            # HTTP/1.0 without Content-Length: the body ends when the connection closes.
            self.send_response(200)
            self.send_header("Content-Type", f"audio/L16;rate={synthesize.sample_rate};channels=1")
            self.end_headers()
            start, first, samples = time.perf_counter(), None, 0
            try:
                try:
                    chunks = synthesize(text, instruct, model=req_model, speaker=req_speaker,
                                        speed=req_speed, temperature=req_temp, language=req_lang)
                except TypeError:
                    chunks = synthesize(text, instruct)
                for chunk in chunks:
                    self.wfile.write(chunk)
                    self.wfile.flush()
                    first = first or time.perf_counter() - start
                    samples += len(chunk) // 2
            except (BrokenPipeError, ConnectionResetError):
                self.log_message("client closed the connection, generation stopped")
                return
            self.log_message("%d chars, %r: %.1f s audio, first chunk after %.2f s, done after %.1f s",
                             len(text), instruct,
                             samples / synthesize.sample_rate, first or 0, time.perf_counter() - start)

        def send_json(self, status, body):
            data = json.dumps(body).encode()
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

    return Handler


def build_parser():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--model", default=DEFAULT_MODEL, help="Hugging Face model id or local path (default: Qwen3-TTS 1.7B CustomVoice)")
    ap.add_argument("--voice", default=DEFAULT_VOICE, help="preset speaker of the model (aiden and ryan are native English)")
    ap.add_argument("--speed", type=float, default=DEFAULT_SPEED, help="speech speed factor, pitch kept (1 = the model's own pace)")
    ap.add_argument("--temperature", type=float, default=DEFAULT_TEMPERATURE, help="sampling temperature (default: 0.3)")
    ap.add_argument("--seed", type=int, default=DEFAULT_SEED, help="random seed for generation reproducibility (default: 42)")
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=8100)
    ap.add_argument("--require-token", action="store_true", help="require the OpenClaw Server token as a Bearer header (Wi-Fi mode)")
    return ap


def parse_args(args=None):
    return build_parser().parse_args(args)


class Server(HTTPServer):
    """An HTTPServer that does not look up the name of its address. macOS takes that lookup for use of the local network and
    asks every new account to allow "Python" to find devices there (#458)."""
    def server_bind(self):
        socketserver.TCPServer.server_bind(self)
        self.server_name, self.server_port = self.server_address[:2]


def main():
    args = parse_args()
    token = load_token() if args.require_token else None
    # Bind first, so a busy port fails right away instead of after loading the model.
    server = Server((args.host, args.port), None)
    print(f"Loading {args.model} (temp={args.temperature}, seed={args.seed}) ...", flush=True)
    synthesize = Synthesizer(args.voice, args.speed, model_path=args.model,
                             temperature=args.temperature, seed=args.seed)
    for _ in synthesize("Hello there.", "Neutral, even tone."):   # warm-up
        pass
    server.RequestHandlerClass = make_handler(synthesize, token)
    print(f"TTS server on http://{args.host}:{args.port}/tts (model: {args.model}, voice: {args.voice}, speed: {args.speed}, temp: {args.temperature}, seed: {args.seed}; token {'required' if token else 'not required'})", flush=True)
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(0))
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
